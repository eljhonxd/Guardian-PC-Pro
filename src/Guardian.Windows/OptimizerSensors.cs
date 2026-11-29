using System.Runtime.InteropServices;
using System.Diagnostics;
using Guardian.Core;

namespace Guardian.Windows;

public sealed record OptimizerCoreReading(string Name, double? Usage, double? Frequency);
public sealed record OptimizerReading(OptimizerSample Sample, IReadOnlyList<OptimizerCoreReading> LogicalProcessors, ulong? VramCapacity);

public sealed class OptimizerSensors : IDisposable
{
    private readonly OptimizerCounters counters = new();
    private readonly ResourceSensor resources = new();
    private (ulong? Used, ulong? Capacity) pageFiles;
    private long pageFileSample;
    private readonly Dictionary<string, ulong> videoCapacity = OptimizerGraphics.DedicatedCapacity();

    public OptimizerSensors()
    {
        foreach (var (key, path) in new (string, string)[]
        {
            ("cpu", @"\Processor Information(_Total)\% Processor Time"),
            ("core", @"\Processor Information(*)\% Processor Time"),
            ("freq", @"\Processor Information(*)\Processor Frequency"),
            ("pageReads", @"\Memory\Page Reads/sec"),
            ("pageWrites", @"\Memory\Page Writes/sec"),
            ("diskRead", @"\PhysicalDisk(_Total)\Disk Read Bytes/sec"),
            ("diskWrite", @"\PhysicalDisk(_Total)\Disk Write Bytes/sec"),
            ("diskLatency", @"\PhysicalDisk(_Total)\Avg. Disk sec/Transfer"),
            ("idleDisk", @"\PhysicalDisk(_Total)\% Idle Time"),
            ("physicalIdle", @"\PhysicalDisk(*)\% Idle Time"),
            ("physicalLatency", @"\PhysicalDisk(*)\Avg. Disk sec/Transfer"),
            ("gpu", @"\GPU Engine(*)\Utilization Percentage"),
            ("vram", @"\GPU Adapter Memory(*)\Dedicated Usage")
        }) counters.Add(key, path);
    }

    public OptimizerReading Read(CancellationToken token, bool detail = true)
    {
        token.ThrowIfCancellationRequested();
        var fallback = resources.Read(token).Data;
        counters.Collect();
        var memory = new PerformanceInfo();
        uint size = (uint)Marshal.SizeOf<PerformanceInfo>();
        bool hasMemory = GetPerformanceInfo(ref memory, size);
        ulong? Bytes(nuint pages) => hasMemory && memory.PageSize != 0 && pages <= ulong.MaxValue / memory.PageSize
            ? (ulong)(pages * memory.PageSize) : null;
        var cores = detail ? counters.ReadInstances("core") : null;
        var frequencies = detail ? counters.ReadInstances("freq") : null;
        var processors = cores is not null && frequencies is not null ? cores.Keys.Union(frequencies.Keys)
            .Where(key => !key.EndsWith("_Total", StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.OrdinalIgnoreCase)
            .Select(key => new OptimizerCoreReading(key, cores.TryGetValue(key, out double cpu) ? cpu : null,
                frequencies.TryGetValue(key, out double freq) && freq > 0 ? freq : null)).ToArray() : [];
        var gpu = counters.ReadInstances("gpu")
            .GroupBy(pair => pair.Key.Contains("_luid_", StringComparison.OrdinalIgnoreCase)
                ? pair.Key[pair.Key.IndexOf("_luid_", StringComparison.OrdinalIgnoreCase)..] : pair.Key)
            .Select(g => Math.Clamp(g.Sum(p => p.Value), 0, 100)).ToArray();
        var gpuMemory = counters.ReadInstances("vram");
        var matched = gpuMemory.GroupBy(p => AdapterKey(p.Key), StringComparer.OrdinalIgnoreCase)
            .Where(group => videoCapacity.TryGetValue(group.Key, out ulong capacity) && capacity > 0)
            .Select(group => group.Sum(p => p.Value) / videoCapacity[group.Key]).ToArray();
        ulong? vramCapacity = videoCapacity.Count == 0 ? null : videoCapacity.Values.Aggregate(0UL, (sum, bytes) => sum + bytes);
        double? idle = counters.Read("idleDisk");
        // GetPerformanceInfo commit limit is not a measure of pagefile capacity.
        if (pageFileSample == 0 || Stopwatch.GetElapsedTime(pageFileSample).TotalSeconds >= 15)
        {
            pageFiles = ReadPageFiles();
            pageFileSample = Stopwatch.GetTimestamp();
        }
        var diskIdle = counters.ReadInstances("physicalIdle");
        var diskLatency = counters.ReadInstances("physicalLatency");
        var disks = diskIdle.Keys.Union(diskLatency.Keys, StringComparer.OrdinalIgnoreCase)
            .Where(key => !key.Equals("_Total", StringComparison.OrdinalIgnoreCase)).Take(32)
            .Select(key => new OptimizerDisk(key,
                diskIdle.TryGetValue(key, out double idleTime) ? 100 - Math.Clamp(idleTime, 0, 100) : null,
                diskLatency.TryGetValue(key, out double seconds) ? seconds * 1000 : null)).ToArray();
        var sample = new OptimizerSample(DateTimeOffset.UtcNow, counters.Read("cpu") ?? fallback.CpuPercent,
            Bytes(memory.PhysicalTotal), Bytes(memory.PhysicalAvailable), Bytes(memory.CommitTotal),
            Bytes(memory.CommitLimit), Bytes(memory.SystemCache), pageFiles.Used, pageFiles.Capacity,
            counters.Read("pageReads"), counters.Read("pageWrites"), counters.Read("diskRead"), counters.Read("diskWrite"),
            counters.Read("diskLatency") * 1000, idle.HasValue ? 100 - Math.Clamp(idle.Value, 0, 100) : null,
            fallback.NetworkBytesPerSecond, gpu.Length > 0 ? gpu.Max() : null,
            gpuMemory.Count > 0 ? (ulong)gpuMemory.Values.Sum() : null, TimeSpan.FromMilliseconds(Environment.TickCount64))
        {
            VramCapacity = vramCapacity,
            MaximumVramFraction = matched.Length > 0 ? matched.Max() : null,
            Disks = disks
        };
        return new(sample, processors, vramCapacity);
    }

    private static string AdapterKey(string value)
    {
        int start = value.IndexOf("luid_", StringComparison.OrdinalIgnoreCase);
        const int luidLength = 26; // luid_0xHHHHHHHH_0xLLLLLLLL
        return start >= 0 && value.Length - start >= luidLength ? value.Substring(start, luidLength) : "";
    }

    public static IReadOnlyList<OptimizerDrive> ReadDrives() => DriveInfo.GetDrives()
        .Where(d => d.DriveType is DriveType.Fixed or DriveType.Removable)
        .Select(ReadDrive).OfType<OptimizerDrive>().ToArray();

    private static OptimizerDrive? ReadDrive(DriveInfo drive)
    {
        try { return drive.IsReady ? new(drive.Name, drive.DriveType == DriveType.Fixed ? "Fija" : "Extraíble",
            drive.TotalSize, drive.AvailableFreeSpace) : null; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }
    }

    private static (ulong? Used, ulong? Capacity) ReadPageFiles()
    {
        ulong total = 0, used = 0;
        uint count = 0;
        uint pageSize = (uint)Environment.SystemPageSize;
        PageFileCallback callback = (nint _, ref PageFileInformation info, nint _) =>
        {
            count++;
            total += info.TotalSize * (ulong)pageSize;
            used += info.TotalInUse * (ulong)pageSize;
            return true;
        };
        return EnumPageFiles(callback, 0) && count > 0 ? (used, total) : (null, null);
    }

    public void Dispose() => counters.Dispose();

    [StructLayout(LayoutKind.Sequential)]
    private struct PerformanceInfo
    {
        public uint Size;
        public nuint CommitTotal, CommitLimit, CommitPeak, PhysicalTotal, PhysicalAvailable, SystemCache;
        public nuint KernelTotal, KernelPaged, KernelNonpaged, PageSize;
        public uint Handles, Processes, Threads;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PageFileInformation
    {
        public uint Size, Reserved;
        public nuint TotalSize, TotalInUse, PeakUsage;
    }

    [return: MarshalAs(UnmanagedType.Bool)]
    private delegate bool PageFileCallback(nint context, ref PageFileInformation info, nint path);

    [DllImport("psapi.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetPerformanceInfo(ref PerformanceInfo information, uint size);

    [DllImport("psapi.dll", EntryPoint = "EnumPageFilesW", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumPageFiles(PageFileCallback callback, nint context);
}
