using System.Diagnostics.Eventing.Reader;
using System.Security;
using System.Xml;
using Guardian.Core;

namespace Guardian.RemoteAccess;

internal sealed class EventSubscription<T> : IDisposable where T : class
{
    private readonly object gate = new();
    private readonly Queue<T> queue = new();
    private EventLogWatcher? watcher;
    private SensorHealth health = new(DiagnosticState.Disabled, "Suscripción desactivada.");
    private int generation;
    private int lost;

    public void Start(string channel, string query, Func<EventRecord, T?> convert)
    {
        Dispose();
        int source;
        lock (gate)
        {
            source = generation;
            health = new(DiagnosticState.Active, "Suscripción activa. La configuración de Windows determina qué eventos se generan.");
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
            lock (gate) health = EventLogHealth.FromException(error);
        }
    }

    private void Receive(int source, EventRecordWrittenEventArgs args, Func<EventRecord, T?> convert)
    {
        using var record = args.EventRecord;
        if (record is null)
        {
            lock (gate)
                if (source == generation) health = args.EventException is { } error
                    ? EventLogHealth.FromException(error) : new(DiagnosticState.Error, "El registro interrumpió la suscripción.");
            return;
        }

        lock (gate)
            if (source != generation) return;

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

    public SensorHealth Health
    {
        get
        {
            lock (gate)
                return lost > 0 && health.State == DiagnosticState.Active
                    ? new(DiagnosticState.Partial, $"Eventos omitidos en esta sesión: {lost}.")
                    : health;
        }
    }

    public (IReadOnlyList<T> Items, string Status) Drain()
    {
        lock (gate)
        {
            var result = queue.ToArray();
            queue.Clear();
            return (result, Health.Detail);
        }
    }

    public void Dispose()
    {
        lock (gate)
        {
            generation++;
            queue.Clear();
            lost = 0;
            health = new(DiagnosticState.Disabled, "Suscripción desactivada.");
        }
        var previous = watcher;
        watcher = null;
        try { previous?.Dispose(); }
        catch (Exception error) when (error is EventLogException or UnauthorizedAccessException or SecurityException)
        {
            lock (gate) health = EventLogHealth.FromException(error);
        }
    }
}
