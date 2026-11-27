using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Guardian.Windows;

// The kernel provider in TraceEvent adds process events to its defaults. Start the
// session with Windows directly so its enabled event classes are explicit.
internal sealed class OwnedKernelSession : IDisposable
{
    private const uint RealTimeMode = 0x00000100;
    private const uint SystemLoggerMode = 0x02000000;
    private const uint TracedGuid = 0x00020000;
    private const uint Thread = 0x00000002;
    private const uint DiskIo = 0x00000100;
    private const uint NetworkTcpIp = 0x00010000;
    private const uint StopCode = 1;
    private const uint QueryCode = 0;
    private const uint InstanceNotFound = 4201;
    private const int SystemTraceFlags = 4;
    private readonly ulong handle;
    private readonly object gate = new();
    private bool stopped;

    public OwnedKernelSession(string name, Guid identity = default)
    {
        ulong started = 0;
        uint code = WithProperties(name, data => StartTrace(out started, name, data), identity);
        if (code != 0) throw new Win32Exception((int)code);
        handle = started;
        ulong flags = Thread | DiskIo | NetworkTcpIp;
        code = TraceSetInformation(handle, SystemTraceFlags, ref flags, sizeof(ulong));
        if (code != 0)
        {
            Dispose();
            throw new Win32Exception((int)code);
        }
    }

    public void Dispose()
    {
        lock (gate)
        {
            if (stopped) return;
            uint code = WithProperties("", data => ControlTrace(handle, null, data, StopCode));
            if (code is not (0 or InstanceNotFound)) throw new Win32Exception((int)code); // ERROR_WMI_INSTANCE_NOT_FOUND
            stopped = true;
        }
    }

    internal static bool IsPresent(string name, Guid identity)
    {
        Guid found = Guid.Empty;
        uint code = WithProperties(name, data =>
        {
            uint result = ControlTrace(0, name, data, QueryCode);
            if (result == 0) found = Marshal.PtrToStructure<Properties>(data).Header.Guid;
            return result;
        });
        if (code == InstanceNotFound) return false;
        if (code != 0) throw new Win32Exception((int)code);
        if (found != identity) throw new InvalidDataException("La identidad ETW no coincide.");
        return true;
    }

    internal static void Recover(string name, Guid identity)
    {
        if (!IsPresent(name, identity)) return;
        uint code = WithProperties(name, data => ControlTrace(0, name, data, StopCode));
        if (code is not (0 or InstanceNotFound)) throw new Win32Exception((int)code);
    }

    private static uint WithProperties(string name, Func<IntPtr, uint> operation, Guid identity = default)
    {
        int header = Marshal.SizeOf<Properties>();
        int bytes = header + 1024;
        var memory = Marshal.AllocHGlobal(bytes);
        try
        {
            Marshal.Copy(new byte[bytes], 0, memory, bytes);
            var props = new Properties
            {
                Header = new() { BufferSize = (uint)bytes, ClientContext = 1, Flags = TracedGuid, Guid = identity },
                BufferSize = 64,
                MinimumBuffers = 4,
                MaximumBuffers = 128,
                LogFileMode = RealTimeMode | SystemLoggerMode,
                FlushTimer = 1,
                LoggerNameOffset = (uint)header
            };
            Marshal.StructureToPtr(props, memory, false);
            if (name.Length > 0) Marshal.Copy(name.ToCharArray(), 0, IntPtr.Add(memory, header), name.Length);
            return operation(memory);
        }
        finally { Marshal.FreeHGlobal(memory); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Wnode
    {
        public uint BufferSize, ProviderId;
        public ulong HistoricalContext;
        public long TimeStamp;
        public Guid Guid;
        public uint ClientContext, Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Properties
    {
        public Wnode Header;
        public uint BufferSize, MinimumBuffers, MaximumBuffers, MaximumFileSize, LogFileMode, FlushTimer, EnableFlags;
        public int AgeLimit;
        public uint NumberOfBuffers, FreeBuffers, EventsLost, BuffersWritten, LogBuffersLost, RealTimeBuffersLost;
        public IntPtr LoggerThreadId;
        public uint LogFileNameOffset, LoggerNameOffset;
    }

    [DllImport("advapi32.dll", EntryPoint = "StartTraceW", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern uint StartTrace(out ulong handle, string name, IntPtr properties);

    [DllImport("advapi32.dll", ExactSpelling = true)]
    private static extern uint TraceSetInformation(ulong handle, int infoClass, ref ulong info, int length);

    [DllImport("advapi32.dll", EntryPoint = "ControlTraceW", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern uint ControlTrace(ulong handle, string? name, IntPtr properties, uint controlCode);
}
