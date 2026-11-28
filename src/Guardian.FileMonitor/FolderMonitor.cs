using Guardian.Core;

namespace Guardian.FileMonitor;

public sealed class FolderMonitor : IDisposable
{
    private const int Capacity = 512;
    private readonly List<FileSystemWatcher> watchers = [];
    private readonly Queue<SecurityEvent> queue = new();
    private readonly object gate = new();
    private int generation;
    private bool lost;
    private SensorHealth health = new(DiagnosticState.Disabled, "Monitor de cambios en pausa.");

    public SensorHealth Health
    {
        get { lock (gate) return health; }
    }

    public string Configure(IReadOnlyList<string> folders)
    {
        Stop();
        if (folders.Count == 0) return "Selecciona carpetas propias para empezar.";
        int currentGeneration = generation;
        int unavailable = 0, denied = 0;
        foreach (var path in folders)
        {
            FileSystemWatcher? watcher = null;
            try
            {
                LocalPathGuard.ValidateExisting(path);
                watcher = new FileSystemWatcher(path)
                {
                    IncludeSubdirectories = true,
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite
                };
                watcher.Created += (_, e) => Capture(currentGeneration, e.FullPath, "Creación");
                watcher.Changed += (_, e) => Capture(currentGeneration, e.FullPath, "Modificación");
                watcher.Deleted += (_, e) => Capture(currentGeneration, e.FullPath, "Eliminación");
                watcher.Renamed += (_, e) => Capture(currentGeneration, e.FullPath, "Renombrado", e.OldFullPath);
                watcher.Error += (_, _) => NoteLoss(currentGeneration);
                watcher.EnableRaisingEvents = true;
                watchers.Add(watcher);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
            {
                watcher?.Dispose();
                unavailable++;
                if (error is UnauthorizedAccessException) denied++;
            }
        }
        lock (gate)
            if (health.State != DiagnosticState.Partial)
                health = unavailable == 0 ? new(DiagnosticState.Active, $"Carpetas activas: {watchers.Count}.")
                    : new(watchers.Count > 0 ? DiagnosticState.Partial :
                        denied == unavailable ? DiagnosticState.PermissionDenied : DiagnosticState.Error,
                        $"Carpetas activas: {watchers.Count}. Inaccesibles: {unavailable}.");

        return unavailable == 0 ? $"Carpetas activas: {watchers.Count}."
            : $"Carpetas activas: {watchers.Count}. Inaccesibles: {unavailable}.";
    }

    private void Capture(int sourceGeneration, string path, string title, string? previousPath = null)
    {
        lock (gate)
        {
            if (sourceGeneration != generation) return;
            if (queue.Count >= Capacity) { FlagLoss(); return; }
            queue.Enqueue(new(DateTimeOffset.UtcNow, "Windows · FileSystemWatcher", "", title,
                Severity.Information, path, PreviousPath: previousPath));
        }
    }

    private void NoteLoss(int sourceGeneration)
    {
        lock (gate)
        {
            if (sourceGeneration == generation) FlagLoss();
        }
    }

    private void FlagLoss()
    {
        lost = true;
        health = new(DiagnosticState.Partial, "Se perdieron eventos o una carpeta dejó de estar disponible.");
    }

    public IReadOnlyList<SecurityEvent> Drain()
    {
        lock (gate)
        {
            var items = new List<SecurityEvent>(queue);
            queue.Clear();
            if (lost)
                items.Add(new(DateTimeOffset.UtcNow, "Windows · FileSystemWatcher", "", "Cobertura incompleta",
                    Severity.Review, "El sensor perdió eventos o una carpeta dejó de estar disponible."));
            lost = false;
            return items;
        }
    }

    public void Stop()
    {
        lock (gate)
        {
            generation++;
            health = new(DiagnosticState.Disabled, "Monitor de cambios en pausa o sin carpetas.");
            queue.Clear();
            lost = false;
        }
        foreach (var watcher in watchers) watcher.Dispose();
        watchers.Clear();
    }

    public void Dispose() => Stop();
}
