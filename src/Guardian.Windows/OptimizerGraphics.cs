using System.Runtime.InteropServices;

namespace Guardian.Windows;

internal static class OptimizerGraphics
{
    private const int NotFound = unchecked((int)0x887A0002);
    private static readonly Guid Factory1 = new("770AAE78-F26F-4DBA-A829-253C83D1B387");

    public static Dictionary<string, ulong> DedicatedCapacity()
    {
        var id = Factory1;
        if (CreateDXGIFactory1(ref id, out nint factory) < 0 || factory == 0) return [];
        try
        {
            var capacity = new Dictionary<string, ulong>(StringComparer.OrdinalIgnoreCase);
            var enumerate = Method<EnumerateAdapter>(factory, 12); // IDXGIFactory1::EnumAdapters1
            for (uint index = 0; index < 32; index++)
            {
                int result = enumerate(factory, index, out nint adapter);
                if (result == NotFound) break;
                if (result < 0 || adapter == 0) return [];
                try
                {
                    var describe = Method<DescribeAdapter>(adapter, 10); // IDXGIAdapter1::GetDesc1
                    if (describe(adapter, out var details) >= 0 && (details.Flags & 3) == 0)
                        capacity[$"luid_0x{unchecked((uint)details.AdapterLuidHigh):x8}_0x{details.AdapterLuidLow:x8}"] =
                            details.DedicatedVideoMemory;
                }
                finally { Marshal.Release(adapter); }
            }
            return capacity;
        }
        finally { Marshal.Release(factory); }
    }

    private static T Method<T>(nint obj, int index) where T : Delegate =>
        Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(obj), index * IntPtr.Size));

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int EnumerateAdapter(nint factory, uint index, out nint adapter);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int DescribeAdapter(nint adapter, out AdapterDetails details);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct AdapterDetails
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
        public uint Vendor, Device, SubSystem, Revision;
        public nuint DedicatedVideoMemory, DedicatedSystemMemory, SharedSystemMemory;
        public uint AdapterLuidLow;
        public int AdapterLuidHigh;
        public uint Flags;
    }

    [DllImport("dxgi.dll", ExactSpelling = true)]
    private static extern int CreateDXGIFactory1(ref Guid interfaceId, out nint factory);
}
