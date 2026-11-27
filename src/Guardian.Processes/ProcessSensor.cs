using System.ComponentModel;
using System.Diagnostics;
using System.Security;
using Guardian.Core;

namespace Guardian.Processes;

public sealed class ProcessSensor : IProcessSensor
{
    private Dictionary<(int, long), TimeSpan> previous = new();
    private long? previousTimestamp;

    public SensorResult<IReadOnlyList<ProcessObservation>> Read(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var parents = ProcessMetadata.ReadParents(cancellationToken);
        var processes = Process.GetProcesses();
        var result = new List<ProcessObservation>(processes.Length);
        var current = new Dictionary<(int, long), TimeSpan>();
        var timestamp = Stopwatch.GetTimestamp();
        var elapsed = previousTimestamp is long start ? Stopwatch.GetElapsedTime(start, timestamp).TotalSeconds : 0;
        bool partial = false;
        try
        {
            foreach (var process in processes)
            {
                cancellationToken.ThrowIfCancellationRequested();
                int pid = process.Id;
                var name = TryRead(() => process.ProcessName);
                if (string.IsNullOrEmpty(name))
                {
                    partial = true;
                    continue;
                }

                var started = TryRead(() => (DateTimeOffset?)process.StartTime.ToUniversalTime());
                var totalCpu = TryRead(() => (TimeSpan?)process.TotalProcessorTime);
                var memory = TryRead(() => (long?)process.WorkingSet64);
                var path = ProcessMetadata.ReadExecutable(pid);
                double? cpu = null;
                if (started is DateTimeOffset identity && totalCpu is TimeSpan total)
                {
                    var key = (pid, identity.UtcTicks);
                    if (elapsed > 0 && previous.TryGetValue(key, out var old) && total >= old)
                        cpu = Math.Clamp(100 * (total - old).TotalSeconds / elapsed / Environment.ProcessorCount, 0, 100);
                    current[key] = total;
                }

                partial |= started is null || memory is null || path is null;
                result.Add(new(pid, name, started, path, cpu, memory, parents.TryGetValue(pid, out int parent) ? parent : null));
            }
        }
        finally
        {
            foreach (var process in processes) process.Dispose();
        }

        previous = current;
        previousTimestamp = timestamp;
        return new(result, partial ? SensorState.Partial : SensorState.Available, "Windows · Process",
            partial ? "Algunos procesos terminaron o tienen campos protegidos." : null);
    }

    public void Reset()
    {
        previous.Clear();
        previousTimestamp = null;
    }

    private static T? TryRead<T>(Func<T> read)
    {
        try { return read(); }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException or SecurityException or UnauthorizedAccessException)
        {
            return default;
        }
    }
}
