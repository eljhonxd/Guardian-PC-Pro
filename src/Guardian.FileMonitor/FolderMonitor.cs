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

    public string Configure(IReadOnlyList<string> folders)
    {
        Stop();
        if (folders.Count == 0) return "Selecciona carpetas propias para empezar.";
        int currentGeneration = generation;
        int unavailable = 0;
        foreach (var path in folders)
        {
            FileSystemWatcher? watcher = null;
            try
            {
                watcher = new FileSystemWatcher(path)
                {
                    IncludeSubdirectories = true,
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite
                };
                watcher.Created += (_, e) => Capture(currentGeneration, e.FullPath, "Creación");
                watcher.Changed += (_, e) => Capture(currentGeneration, e.FullPath, "Modificación");
                watcher.Deleted += (_, e) => Capture(currentGeneration, e.FullPath, "Eliminación");
                watcher.Renamed += (_, e) => Capture(currentGeneration, e.FullPath, "Renombrado");
                watcher.Error += (_, _) => NoteLoss(currentGeneration);
                watcher.EnableRaisingEvents = true;
                watchers.Add(watcher);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
            {
                watcher?.Dispose();
                unavailable++;
            }
        }
        return unavailable == 0 ? $"Carpetas activas: {watchers.Count}."
            : $"Carpetas activas: {watchers.Count}. Inaccesibles: {unavailable}.";
    }

    private void Capture(int sourceGeneration, string path, string title)
    {
        lock (gate)
        {
            if (sourceGeneration != generation) return;
            if (queue.Count >= Capacity) { lost = true; return; }
            queue.Enqueue(new(DateTimeOffset.UtcNow, "Windows · FileSystemWatcher", "", title,
                Severity.Information, path));
        }
    }

    private void NoteLoss(int sourceGeneration)
    {
        lock (gate)
        {
            if (sourceGeneration == generation) lost = true;
        }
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
            queue.Clear();
            lost = false;
        }
        foreach (var watcher in watchers) watcher.Dispose();
        watchers.Clear();
    }

    public void Dispose() => Stop();
}
