using System.Diagnostics.Eventing.Reader;
using System.Security;
using System.Xml;

namespace Guardian.RemoteAccess;

internal sealed class EventSubscription<T> : IDisposable where T : class
{
    private readonly object gate = new();
    private readonly Queue<T> queue = new();
    private EventLogWatcher? watcher;
    private string status = "Desactivado.";
    private int generation;
    private int lost;

    public void Start(string channel, string query, Func<EventRecord, T?> convert)
    {
        Dispose();
        int source;
        lock (gate)
        {
            source = generation;
            status = "Suscripción activa.";
        }
        try
        {
            watcher = new EventLogWatcher(new EventLogQuery(channel, PathType.LogName, query));
            watcher.EventRecordWritten += (_, args) => Receive(source, args, convert);
            watcher.Enabled = true;
        }
        catch (Exception error) when (error is EventLogException or UnauthorizedAccessException or SecurityException)
        {
            watcher?.Dispose();
            watcher = null;
            lock (gate) status = $"Registro no disponible ({error.GetType().Name}).";
        }
    }

    private void Receive(int source, EventRecordWrittenEventArgs args, Func<EventRecord, T?> convert)
    {
        using var record = args.EventRecord;
        if (record is null)
        {
            lock (gate)
                if (source == generation) status = $"Cobertura interrumpida ({args.EventException?.GetType().Name ?? "registro"}).";
            return;
        }

        try
        {
            var item = convert(record);
            if (item is null) return;
            lock (gate)
            {
                if (source != generation) return;
                if (queue.Count == 256)
                {
                    queue.Dequeue();
                    lost++;
                }
                queue.Enqueue(item);
            }
        }
        catch (Exception error) when (error is EventLogException or XmlException or InvalidOperationException or UnauthorizedAccessException)
        {
            lock (gate)
                if (source == generation) lost++;
        }
    }

    public (IReadOnlyList<T> Items, string Status) Drain()
    {
        lock (gate)
        {
            var result = queue.ToArray();
            queue.Clear();
            return (result, lost > 0 ? $"{status} Eventos omitidos en esta sesión: {lost}." : status);
        }
    }

    public void Dispose()
    {
        lock (gate)
        {
            generation++;
            queue.Clear();
            lost = 0;
            status = "Desactivado.";
        }
        watcher?.Dispose();
        watcher = null;
    }
}
