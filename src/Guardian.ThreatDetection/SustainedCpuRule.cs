using Guardian.Core;

namespace Guardian.ThreatDetection;

public sealed class SustainedCpuRule
{
    private sealed record Run(DateTimeOffset Start, DateTimeOffset Last, double Threshold, bool Reported);
    private readonly Dictionary<string, Run> runs = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<SecurityEvent> Evaluate(DateTimeOffset now, int intervalSeconds,
        IReadOnlyList<WatchedApplication> watched, IReadOnlyList<ProcessObservation> processes)
    {
        var byPath = processes.Where(p => p.Executable is not null)
            .ToLookup(p => p.Executable!, StringComparer.OrdinalIgnoreCase);
        var events = new List<SecurityEvent>();
        var active = new Dictionary<string, Run>(StringComparer.OrdinalIgnoreCase);

        foreach (var app in watched)
        {
            var values = byPath[app.Executable].Select(p => p.CpuPercent).ToArray();
            if (values.Length == 0 || values.Any(value => value is null)) continue;
            double cpu = values.Sum() ?? 0;
            if (cpu < app.CpuThreshold) continue;

            if (!runs.TryGetValue(app.Executable, out var run) || run.Threshold != app.CpuThreshold ||
                now <= run.Last || now - run.Last > TimeSpan.FromSeconds(intervalSeconds * 2 + 2))
                run = new(now, now, app.CpuThreshold, false);

            if (!run.Reported && now - run.Start >= TimeSpan.FromSeconds(30))
            {
                events.Add(new(now, "Windows · tiempo de CPU", Path.GetFileName(app.Executable),
                    "Consumo sostenido de CPU", Severity.Review,
                    $"Uso observado: {cpu:N1} %. Umbral configurado: {app.CpuThreshold:N1} % durante al menos 30 s. Revisa si la aplicación estaba realizando una tarea intensiva."));
                run = run with { Reported = true };
            }
            active.Add(app.Executable, run with { Last = now });
        }

        runs.Clear();
        foreach (var (path, run) in active) runs.Add(path, run);
        return events;
    }

    public void Reset() => runs.Clear();
}
