using System.Net;
using Guardian.Core;

namespace Guardian.ThreatDetection;

public sealed class UnexpectedConnectionRule
{
    private const int CapacityPerApplication = 100;
    private readonly Dictionary<string, State> applications = new(StringComparer.OrdinalIgnoreCase);

    private readonly record struct Observation(ProcessIdentity Owner, string Local, string Remote);
    private sealed record State(string Reference, DateTimeOffset At, HashSet<Observation> Seen, HashSet<string> Reported, DateTimeOffset Next);

    public IReadOnlyList<SecurityEvent> Evaluate(DateTimeOffset now, int intervalSeconds,
        IReadOnlyList<ConnectionReference> references, IReadOnlyList<ProcessObservation> processes,
        SensorResult<IReadOnlyList<ConnectionObservation>> network)
    {
        if (references.Count == 0 || network.State != SensorState.Available)
        {
            Reset();
            return [];
        }

        var owners = processes.Where(p => p.StartedUtc.HasValue && p.Executable is not null)
            .ToDictionary(p => new ProcessIdentity(p.Pid, p.StartedUtc!.Value), p => p.Executable!);
        var observed = network.Data.Where(item => item.State == "Establecida" && (item.Protocol is "TCPv4" or "TCPv6") && item.OwnerStartedUtc.HasValue)
            .Select(item => (Row: item, Owner: new ProcessIdentity(item.Pid, item.OwnerStartedUtc!.Value)))
            .Where(item => owners.ContainsKey(item.Owner))
            .ToLookup(item => owners[item.Owner], StringComparer.OrdinalIgnoreCase);

        var alerts = new List<SecurityEvent>();
        var configured = references.Select(item => item.Executable).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (string unused in applications.Keys.Where(path => !configured.Contains(path)).ToArray()) applications.Remove(unused);
        foreach (var reference in references)
        {
            var allowed = reference.Endpoints.ToHashSet(StringComparer.Ordinal);
            if (allowed.Count == 0) continue;
            string fingerprint = string.Join('\n', allowed.Order(StringComparer.Ordinal));
            var previous = applications.GetValueOrDefault(reference.Executable);
            if (previous is null || previous.Reference != fingerprint || now <= previous.At ||
                now - previous.At > TimeSpan.FromSeconds(Math.Clamp(intervalSeconds, 2, 60) * 2 + 2))
                previous = new(fingerprint, now, [], new(StringComparer.Ordinal), DateTimeOffset.MinValue);

            var seen = new HashSet<Observation>();
            foreach (var entry in observed[reference.Executable])
            {
                if (seen.Count == CapacityPerApplication) break;
                if (!ConnectionReference.TryEndpoint(entry.Row.RemoteEndpoint, out var endpoint) ||
                    IPAddress.IsLoopback(endpoint.Address) || allowed.Contains(endpoint.ToString())) continue;
                seen.Add(new(entry.Owner, entry.Row.LocalEndpoint, endpoint.ToString()));
            }

            var currentDestinations = seen.Select(connection => connection.Remote).ToHashSet(StringComparer.Ordinal);
            var reported = previous.Reported.Where(currentDestinations.Contains).ToHashSet(StringComparer.Ordinal);
            var next = previous.Next;
            string[] candidates = seen.Where(previous.Seen.Contains).Select(item => item.Remote)
                .Distinct(StringComparer.Ordinal).Where(remote => !reported.Contains(remote)).Take(3).ToArray();
            if (candidates.Length > 0 && now >= next)
            {
                foreach (var remote in candidates) reported.Add(remote);
                alerts.Add(new(now, "Windows · IP Helper", Path.GetFileName(reference.Executable),
                    "Conexión fuera de la referencia", Severity.Review,
                    $"TCP establecido hacia {string.Join(", ", candidates)} en dos muestras consecutivas de la misma instancia. " +
                    "Estos destinos no estaban en la referencia configurada. No se inspeccionó el contenido."));
                next = now.AddMinutes(5);
            }

            applications[reference.Executable] = new(fingerprint, now, seen, reported, next);
        }
        return alerts;
    }

    public void Reset() => applications.Clear();
}
