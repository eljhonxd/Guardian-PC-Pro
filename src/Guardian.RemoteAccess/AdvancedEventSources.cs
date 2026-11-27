using System.Globalization;
using Guardian.Core;

namespace Guardian.RemoteAccess;

public sealed record SysmonObservation(DateTimeOffset Time, string Image, int? Pid, Guid? ProcessGuid,
    string Operation, string Evidence);

public sealed class AdvancedEventSources : IDisposable
{
    private readonly EventSubscription<FileReadObservation> audit = new();
    private readonly EventSubscription<SysmonObservation> sysmon = new();

    public void StartAudit(IReadOnlyList<string> folders)
    {
        if (folders.Count == 0)
        {
            audit.Dispose();
            return;
        }

        audit.Start("Security", "*[System[EventID=4663] and EventData[Data[@Name='ObjectType']='File']]", entry =>
            entry.TimeCreated is DateTime date
                ? FileReadObservation.FromAudit(date.ToUniversalTime(), WindowsEventSources.EventData(entry), folders, onlyRead: false)
                : null);
    }

    public void StartSysmon(bool enabled, IReadOnlyList<string> executables)
    {
        if (!enabled || executables.Count == 0)
        {
            sysmon.Dispose();
            return;
        }

        var selected = executables.ToHashSet(StringComparer.OrdinalIgnoreCase);
        sysmon.Start("Microsoft-Windows-Sysmon/Operational", "*[System[EventID=3]]", entry =>
        {
            if (entry.TimeCreated is not DateTime date) return null;
            var fields = WindowsEventSources.EventData(entry);
            string? image = fields.GetValueOrDefault("Image");
            if (image is null || !selected.Contains(image)) return null;

            int? pid = int.TryParse(fields.GetValueOrDefault("ProcessId"), NumberStyles.None, CultureInfo.InvariantCulture,
                out int number) && number > 0 ? number : null;
            Guid? identity = Guid.TryParse(fields.GetValueOrDefault("ProcessGuid"), out var guid) && guid != Guid.Empty ? guid : null;
            return new SysmonObservation(date.ToUniversalTime(), image, pid, identity, "Conexión registrada",
                $"Extremo documentado por Sysmon: {fields.GetValueOrDefault("DestinationIp")}:{fields.GetValueOrDefault("DestinationPort")}.");
        });
    }

    public (IReadOnlyList<FileReadObservation> Items, string Status) DrainAudit() => audit.Drain();
    public (IReadOnlyList<SysmonObservation> Items, string Status) DrainSysmon() => sysmon.Drain();

    public SensorHealth AuditHealth => audit.Health;
    public SensorHealth SysmonHealth => sysmon.Health;

    public void Dispose()
    {
        audit.Dispose();
        sysmon.Dispose();
    }
}
