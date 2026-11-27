using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using Guardian.Core;

namespace Guardian.Windows;

public sealed class ResourceSensor : IResourceSensor
{
    private (ulong Idle, ulong Kernel, ulong User)? previousCpu;
    private Dictionary<string, long> previousNetwork = new();
    private long? previousNetworkTimestamp;

    public SensorResult<ResourceObservation> Read(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        double? cpu = null;
        bool cpuAvailable = GetSystemTimes(out var idle, out var kernel, out var user);
        if (cpuAvailable)
        {
            var current = (Idle: idle.Value, Kernel: kernel.Value, User: user.Value);
            if (previousCpu is { } old && current.Idle >= old.Idle && current.Kernel >= old.Kernel && current.User >= old.User)
            {
                ulong total = current.Kernel - old.Kernel + current.User - old.User;
                ulong idleDelta = current.Idle - old.Idle;
                if (total != 0 && idleDelta <= total) cpu = 100d * (total - idleDelta) / total;
            }
            previousCpu = current;
        }
        else previousCpu = null;

        var memory = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
        double? memoryPercent = GlobalMemoryStatusEx(ref memory) ? memory.Load : null;
        var (network, networkAvailable) = ReadNetwork(cancellationToken);
        return new(new(cpu, memoryPercent, network),
            cpuAvailable && memoryPercent.HasValue && networkAvailable ? SensorState.Available : SensorState.Partial,
            "Windows · GetSystemTimes, GlobalMemoryStatusEx, IP Helper",
            networkAvailable && cpuAvailable && memoryPercent.HasValue ? null : "Algún contador no está disponible.");
    }

    public void Reset()
    {
        previousCpu = null;
        previousNetwork.Clear();
        previousNetworkTimestamp = null;
    }

    private (double? Rate, bool Available) ReadNetwork(CancellationToken cancellationToken)
    {
        try
        {
            var current = new Dictionary<string, long>();
            var timestamp = Stopwatch.GetTimestamp();
            bool complete = true;
            long delta = 0;
            foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (adapter.OperationalStatus != OperationalStatus.Up ||
                    adapter.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
                try
                {
                    var statistics = adapter.GetIPStatistics();
                    long bytes = statistics.BytesReceived + statistics.BytesSent;
                    current[adapter.Id] = bytes;
                    if (previousNetwork.TryGetValue(adapter.Id, out var old) && bytes >= old) delta += bytes - old;
                    else if (previousNetworkTimestamp.HasValue) complete = false;
                }
                catch (NetworkInformationException) { complete = false; }
            }
            var elapsed = previousNetworkTimestamp is long start ? Stopwatch.GetElapsedTime(start, timestamp).TotalSeconds : 0;
            if (current.Count != previousNetwork.Count && previousNetworkTimestamp.HasValue) complete = false;
            previousNetwork = current;
            previousNetworkTimestamp = timestamp;
            return (complete && elapsed > 0 ? delta / elapsed : null, complete);
        }
        catch (NetworkInformationException)
        {
            previousNetwork.Clear();
            previousNetworkTimestamp = null;
            return (null, false);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FileTime
    {
        public uint Low;
        public uint High;
        public readonly ulong Value => ((ulong)High << 32) | Low;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus
    {
        public uint Length;
        public uint Load;
        public ulong TotalPhysical, AvailablePhysical, TotalPage, AvailablePage, TotalVirtual, AvailableVirtual, ExtendedVirtual;
    }

    [DllImport("kernel32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSystemTimes(out FileTime idle, out FileTime kernel, out FileTime user);

    [DllImport("kernel32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
}
