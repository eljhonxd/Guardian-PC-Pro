namespace Guardian.Core;

public sealed record IntegrityBaseline(string Path, string Digest, string? Notified = null);

public sealed class IntegrityConfirmation
{
    private readonly Dictionary<IntegrityBaseline, string> previous = new();

    public bool Observe(IntegrityBaseline baseline, string digest)
    {
        if (digest == baseline.Digest || digest == baseline.Notified)
        {
            previous.Remove(baseline);
            return false;
        }

        if (previous.TryGetValue(baseline, out var first) && digest == first)
        {
            previous.Remove(baseline);
            return true;
        }

        previous[baseline] = digest;
        return false;
    }

    public void Retain(IReadOnlyList<IntegrityBaseline> configured)
    {
        var active = configured.ToHashSet();
        foreach (var item in previous.Keys.Where(item => !active.Contains(item)).ToArray()) previous.Remove(item);
    }

    public void Reset() => previous.Clear();
}
