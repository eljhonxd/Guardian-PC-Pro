using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Guardian.Windows;

internal sealed class OptimizerCounters : IDisposable
{
    private const uint FormatDouble = 0x200;
    private const uint MoreData = 0x800007D2;
    private const uint Present = 0;
    private const uint NewData = 1;
    private readonly CounterQuery query;
    private readonly Dictionary<string, nint> counters = [];

    public OptimizerCounters() => PdhOpenQuery(null, 0, out query);

    public void Add(string key, string path)
    {
        if (!query.IsInvalid && PdhAddEnglishCounter(query, path, 0, out nint counter) == 0)
            counters.Add(key, counter);
    }

    public void Collect()
    {
        if (!query.IsInvalid) PdhCollectQueryData(query);
    }

    public double? Read(string key) => counters.TryGetValue(key, out nint counter) &&
        PdhGetFormattedCounterValue(counter, FormatDouble, 0, out var value) == 0 ? Validate(value) : null;

    public Dictionary<string, double> ReadInstances(string key)
    {
        Dictionary<string, double> values = new(StringComparer.OrdinalIgnoreCase);
        if (!counters.TryGetValue(key, out nint counter)) return values;
        uint size = 0;
        if (PdhGetFormattedCounterArray(counter, FormatDouble, ref size, out _, 0) != MoreData ||
            size == 0 || size > 8 * 1024 * 1024) return values;

        nint buffer = Marshal.AllocHGlobal((int)size);
        try
        {
            if (PdhGetFormattedCounterArray(counter, FormatDouble, ref size, out uint count, buffer) != 0)
                return values;
            int itemSize = Marshal.SizeOf<CounterItem>();
            if (count > size / itemSize) return values;
            for (int index = 0; index < count; index++)
            {
                var item = Marshal.PtrToStructure<CounterItem>(buffer + index * itemSize);
                if (Marshal.PtrToStringUni(item.Name) is { } name && Validate(item.Value) is double value)
                    values[name] = value;
            }
            return values;
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    private static double? Validate(CounterValue value) =>
        value.Status is Present or NewData && double.IsFinite(value.Value) && value.Value >= 0 ? value.Value : null;

    public void Dispose() => query.Dispose();

    private sealed class CounterQuery : SafeHandleZeroOrMinusOneIsInvalid
    {
        public CounterQuery() : base(ownsHandle: true) { }
        protected override bool ReleaseHandle() => PdhCloseQuery(handle) == 0;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CounterValue
    {
        public uint Status;
        public double Value;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CounterItem
    {
        public nint Name;
        public CounterValue Value;
    }

    [DllImport("pdh.dll", EntryPoint = "PdhOpenQueryW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint PdhOpenQuery(string? source, nint userData, out CounterQuery query);
    [DllImport("pdh.dll", EntryPoint = "PdhAddEnglishCounterW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint PdhAddEnglishCounter(CounterQuery query, string path, nint userData, out nint counter);
    [DllImport("pdh.dll", ExactSpelling = true)]
    private static extern uint PdhCollectQueryData(CounterQuery query);
    [DllImport("pdh.dll", ExactSpelling = true)]
    private static extern uint PdhGetFormattedCounterValue(nint counter, uint format, nint type, out CounterValue value);
    [DllImport("pdh.dll", EntryPoint = "PdhGetFormattedCounterArrayW", ExactSpelling = true)]
    private static extern uint PdhGetFormattedCounterArray(nint counter, uint format, ref uint size, out uint count, nint buffer);
    [DllImport("pdh.dll", ExactSpelling = true)]
    private static extern uint PdhCloseQuery(nint query);
}
