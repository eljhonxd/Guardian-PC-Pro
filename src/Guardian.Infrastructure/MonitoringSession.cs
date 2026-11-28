using Guardian.Core;
using Guardian.Storage;
using Guardian.ThreatDetection;

namespace Guardian.Infrastructure;

public sealed record Snapshot(DateTimeOffset Time, SensorResult<IReadOnlyList<ProcessObservation>> Processes,
    SensorResult<IReadOnlyList<ConnectionObservation>> Network, SensorResult<ResourceObservation> Resources,
    IReadOnlyList<ApplicationActivity> Watched, IReadOnlyList<SecurityEvent> NewAlerts);

public sealed record ApplicationActivity(string Name, string Executable, double Threshold,
    double? CpuPercent, double? MemoryMiB, double PeakMiB, string RemoteEndpoints,
    string ProcessIds = "", string ChildProcessIds = "");

public sealed class MonitoringSession(IProcessSensor processes, INetworkSensor network, IResourceSensor resources,
    LocalStore store, SustainedCpuRule detector)
{
    private DateTimeOffset? lastMaintenance;
    private readonly ConnectionObservations connectionHistory = new();
    private readonly UnexpectedConnectionRule connectionRule = new();
    private readonly FileChangeRule fileRule = new();

    public Snapshot Collect(GuardianSettings settings, CancellationToken token)
    {
        var time = DateTimeOffset.UtcNow;
        var process = processes.Read(token);
        var connections = network.Read(token);
        var resource = resources.Read(token);
        var names = process.Data.Where(item => item.StartedUtc.HasValue).ToDictionary(item => (item.Pid, item.StartedUtc), item => item.Name);
        connections = connections with
        {
            Data = connectionHistory.Read(time, connections.Data.Select(item => item with
            { Application = names.GetValueOrDefault((item.Pid, item.OwnerStartedUtc)) }).ToArray(),
                connections.State == SensorState.Available)
        };

        var watched = store.GetWatched();
        var alerts = detector.Evaluate(time, settings.IntervalSeconds, watched, process.Data)
            .Concat(connectionRule.Evaluate(time, settings.IntervalSeconds, store.GetConnectionReferences(), process.Data, connections))
            .ToArray();
        var byPath = process.Data.ToLookup(item => item.Executable, StringComparer.OrdinalIgnoreCase);
        var byOwner = connections.Data.Where(item => item.OwnerStartedUtc.HasValue)
            .ToLookup(item => (item.Pid, item.OwnerStartedUtc));
        var activities = new List<ApplicationActivity>(watched.Count);
        var children = process.Data.ToLookup(item => item.ParentPid);
        var newPeaks = new List<(string Path, long Peak)>();
        foreach (var app in watched)
        {
            token.ThrowIfCancellationRequested();
            var instances = byPath[app.Executable].ToArray();
            long? memory = instances.Length > 0 && instances.All(item => item.MemoryBytes.HasValue)
                ? instances.Sum(item => item.MemoryBytes) : null;
            double? cpu = instances.Length > 0 && instances.All(item => item.CpuPercent.HasValue)
                ? instances.Sum(item => item.CpuPercent) : null;
            long peak = Math.Max(app.PeakMemory, memory ?? 0);
            if (peak > app.PeakMemory) newPeaks.Add((app.Executable, peak));
            var endpoints = instances.SelectMany(instance => byOwner[(instance.Pid, instance.StartedUtc)])
                .Select(item => item.RemoteEndpoint).OfType<string>().Distinct().Take(20);
            activities.Add(new(Path.GetFileName(app.Executable), app.Executable, app.CpuThreshold, cpu,
                memory / 1048576d, peak / 1048576d, string.Join(", ", endpoints),
                string.Join(", ", instances.Select(item => item.Pid)),
                string.Join(", ", instances.Where(item => item.StartedUtc.HasValue).SelectMany(parent =>
                    children[parent.Pid].Where(child => child.StartedUtc >= parent.StartedUtc)).Select(child => child.Pid).Take(20))));
        }

        token.ThrowIfCancellationRequested();
        if (newPeaks.Count > 0) store.UpdatePeaks(newPeaks);
        if (alerts.Length > 0 || lastMaintenance is null || time - lastMaintenance >= TimeSpan.FromHours(1))
        {
            store.Record(alerts, time);
            lastMaintenance = time;
        }
        return new(time, process, connections, resource, activities, alerts);
    }

    public SecurityEvent[] SummarizeFolderActivity(DateTimeOffset now, GuardianSettings settings,
        IReadOnlyList<string> scopes, IReadOnlyList<SecurityEvent> observed, BurstExclusions exclusions)
    {
        var bursts = fileRule.Evaluate(now, settings.FileChangeThreshold, scopes, observed, exclusions);
        var changes = observed.DistinctBy(item => (item.Title, item.Evidence));
        var stored = settings.KeepFileNames
            ? changes.Select(item => FileHistoryPrivacy.Minimize(item, true))
            : changes.GroupBy(item => (item.Title, item.Severity)).Select(group => group.First().Severity == Severity.Information
                ? group.First() with { Evidence = $"Cambios registrados en carpetas seleccionadas: {group.Count()}." }
                : group.First());
        return stored.Concat(bursts).Select(item => item with { PreviousPath = null }).ToArray();
    }

    public void ResetFileAlerts() => fileRule.Reset();

    public void Reset()
    {
        connectionHistory.Clear();
        connectionRule.Reset();
        ResetFileAlerts();
        processes.Reset();
        resources.Reset();
        detector.Reset();
    }
}
