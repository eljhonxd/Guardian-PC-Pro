using Guardian.Core;

namespace Guardian.ThreatDetection;

public sealed class FileChangeRule
{
    private readonly record struct PathChange(DateTimeOffset Time, DateTimeOffset? ExtensionChangedAt);

    private sealed class Window
    {
        public readonly Dictionary<string, PathChange> Paths = new(StringComparer.OrdinalIgnoreCase);
        public DateTimeOffset NextAlert;
    }

    private readonly Dictionary<string, Window> observations = new(StringComparer.OrdinalIgnoreCase);
    private static readonly TimeSpan Period = TimeSpan.FromSeconds(60);

    public IReadOnlyList<SecurityEvent> Evaluate(DateTimeOffset now, int threshold, IReadOnlyList<string> roots,
        IReadOnlyList<SecurityEvent> changes, BurstExclusions? exclusions = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(threshold, 10);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(threshold, 256);
        var alerts = new List<SecurityEvent>();
        var cutoff = now - Period;
        for (int folderIndex = 0; folderIndex < roots.Count; folderIndex++)
        {
            var root = roots[folderIndex];
            if (!observations.TryGetValue(root, out var window)) observations[root] = window = new Window();
            foreach (var path in window.Paths.Where(entry => entry.Value.Time < cutoff).Select(entry => entry.Key).ToArray())
                window.Paths.Remove(path);

            string prefix = Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar;
            foreach (var change in changes)
            {
                if (change.ObservedUtc < cutoff || change.Title is not ("Modificación" or "Renombrado" or "Eliminación") ||
                    !change.Evidence.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ||
                    exclusions?.Matches(change.Evidence) == true || exclusions?.Matches(change.PreviousPath) == true) continue;
                bool changedExtension = change.Title == "Renombrado" && change.PreviousPath is not null &&
                    !string.Equals(Path.GetExtension(change.PreviousPath), Path.GetExtension(change.Evidence), StringComparison.OrdinalIgnoreCase);
                if (window.Paths.TryGetValue(change.Evidence, out var earlier) && earlier.Time > change.ObservedUtc) continue;
                if (window.Paths.Count < 512 || window.Paths.ContainsKey(change.Evidence))
                    window.Paths[change.Evidence] = new(change.ObservedUtc, changedExtension ? change.ObservedUtc : earlier.ExtensionChangedAt);
            }

            int extensionChanges = window.Paths.Values.Count(item => item.ExtensionChangedAt >= cutoff);
            if ((window.Paths.Count < threshold && extensionChanges < Math.Max(5, threshold / 2)) || now < window.NextAlert) continue;
            alerts.Add(new(now, "Windows · FileSystemWatcher", "", "Ráfaga de cambios en carpeta", Severity.Review,
                $"Carpeta seleccionada {folderIndex + 1}. Rutas distintas con modificaciones, renombrados o eliminaciones: {window.Paths.Count} o más en 60 s. Renombrados con cambio de extensión observados: {extensionChanges}. " +
                "Si coincide con una copia de seguridad, sincronización u otra actividad prevista, marca la alerta como revisada."));
            window.NextAlert = now.AddMinutes(5);
        }

        var current = roots.ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var removed in observations.Keys.Where(root => !current.Contains(root)).ToArray())
            observations.Remove(removed);
        return alerts;
    }

    public void Reset() => observations.Clear();
}
