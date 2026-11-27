using System.Diagnostics;

namespace Guardian.Windows;

public sealed record SelfSample(double? CpuPercent, long WorkingSetBytes, long PrivateBytes, int Handles, int Threads);

public sealed class SelfPerformance
{
    private long timestamp;
    private TimeSpan processorTime;

    public SelfSample Read()
    {
        using var process = Process.GetCurrentProcess();
        var now = Stopwatch.GetTimestamp();
        TimeSpan cpu = process.TotalProcessorTime;
        double seconds = timestamp == 0 ? 0 : Stopwatch.GetElapsedTime(timestamp, now).TotalSeconds;
        double? usage = seconds > 0 ? Math.Clamp((cpu - processorTime).TotalSeconds / seconds * 100 / Environment.ProcessorCount, 0, 100) : null;
        timestamp = now;
        processorTime = cpu;
        return new(usage, process.WorkingSet64, process.PrivateMemorySize64, process.HandleCount, process.Threads.Count);
    }

    public void Reset()
    {
        timestamp = 0;
        processorTime = TimeSpan.Zero;
    }
}
