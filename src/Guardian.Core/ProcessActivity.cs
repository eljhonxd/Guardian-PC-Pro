namespace Guardian.Core;

public readonly record struct ProcessIdentity(int Pid, DateTimeOffset StartedUtc);

public enum ActivityKind { DiskRead, DiskWrite, NetworkSend, NetworkReceive }

public readonly record struct ActivityBytes(long DiskRead = 0, long DiskWritten = 0, long Sent = 0, long Received = 0)
{
    public ActivityBytes Add(ActivityKind kind, long size) => kind switch
    {
        ActivityKind.DiskRead => this with { DiskRead = DiskRead + size },
        ActivityKind.DiskWrite => this with { DiskWritten = DiskWritten + size },
        ActivityKind.NetworkSend => this with { Sent = Sent + size },
        ActivityKind.NetworkReceive => this with { Received = Received + size },
        _ => this
    };
}

public sealed class ProcessActivityWindow
{
    public readonly record struct Pending(DateTimeOffset LastSeen, ActivityBytes Bytes);
    private readonly object gate = new();
    private Dictionary<int, ProcessIdentity> owners = [];
    private Dictionary<ProcessIdentity, Pending> pending = [];

    public void Observe(int pid, DateTimeOffset time, ActivityKind kind, int size)
    {
        if (size <= 0) return;
        lock (gate)
        {
            if (!owners.TryGetValue(pid, out var identity) || identity.StartedUtc > time) return;
            var prior = pending.GetValueOrDefault(identity);
            var last = prior.LastSeen > time ? prior.LastSeen : time;
            pending[identity] = new(last, prior.Bytes.Add(kind, size));
        }
    }

    public IReadOnlyDictionary<ProcessIdentity, Pending> Take()
    {
        lock (gate)
        {
            var result = pending;
            pending = [];
            return result;
        }
    }

    public IReadOnlyDictionary<ProcessIdentity, ActivityBytes> Advance(IReadOnlyDictionary<ProcessIdentity, Pending> captured,
        IReadOnlyList<ProcessIdentity> selected, DateTimeOffset sampleStart)
    {
        lock (gate)
        {
            owners = selected.Take(256).ToDictionary(item => item.Pid);
            return captured.Where(item => item.Value.LastSeen <= sampleStart &&
                owners.TryGetValue(item.Key.Pid, out var identity) && identity == item.Key)
                .ToDictionary(item => item.Key, item => item.Value.Bytes);
        }
    }

    public void Clear()
    {
        lock (gate)
        {
            owners.Clear();
            pending.Clear();
        }
    }
}

public sealed class ConnectionObservations
{
    private Dictionary<(ProcessIdentity, string, string, string?), DateTimeOffset> previous = [];
    private DateTimeOffset last;

    public IReadOnlyList<ConnectionObservation> Read(DateTimeOffset time, IReadOnlyList<ConnectionObservation> current, bool complete)
    {
        if (!complete || time <= last || time - last > TimeSpan.FromSeconds(90)) previous.Clear();
        last = time;
        var next = new Dictionary<(ProcessIdentity, string, string, string?), DateTimeOffset>();
        var observed = new ConnectionObservation[current.Count];
        for (int i = 0; i < current.Count; i++)
        {
            var item = current[i];
            if (complete && item.OwnerStartedUtc is { } started && item.State == "Establecida" && item.RemoteEndpoint is not null)
            {
                var key = (new ProcessIdentity(item.Pid, started), item.Protocol, item.LocalEndpoint, item.RemoteEndpoint);
                var first = previous.GetValueOrDefault(key, time);
                item = item with { ObservedDuration = time - first };
                next[key] = first;
            }
            observed[i] = item;
        }
        previous = next;
        return observed;
    }

    public void Clear() => previous.Clear();
}
