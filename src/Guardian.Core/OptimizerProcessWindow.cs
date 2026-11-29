namespace Guardian.Core;

public sealed class OptimizerProcessWindow(int logicalProcessors)
{
    private readonly Queue<(double Time, double Cpu, long Bytes)> samples = new();

    public (double? Cpu, double? Sustained, double? GrowthMiB) Add(double time, double cpu, long bytes)
    {
        double? usage = null;
        if (samples.Count > 0)
        {
            var last = samples.Last();
            double elapsed = time - last.Time;
            if (elapsed is < 1 or > 35 || cpu < last.Cpu) samples.Clear();
            else usage = Math.Clamp(100 * (cpu - last.Cpu) / (elapsed * logicalProcessors), 0, 100);
        }
        while (samples.TryPeek(out var oldest) && (time - oldest.Time > 150 || samples.Count >= 12))
            samples.Dequeue();
        samples.Enqueue((time, cpu, bytes));
        var first = samples.Peek();
        double span = time - first.Time;
        if (samples.Count < 4 || span < 20) return (usage, null, null);

        double average = Math.Clamp(100 * (cpu - first.Cpu) / (span * logicalProcessors), 0, 100);
        long growth = bytes - first.Bytes;
        const long tolerance = 16 * 1024 * 1024;
        bool consistent = true;
        long previous = first.Bytes;
        int rises = 0;
        foreach (var sample in samples)
        {
            if (sample.Bytes < previous - tolerance) consistent = false;
            if (sample.Bytes > previous) rises++;
            previous = sample.Bytes;
        }
        return (usage, average, consistent && rises >= 3 && growth >= 64L * 1024 * 1024
            ? growth / (1024d * 1024) : null);
    }
}
