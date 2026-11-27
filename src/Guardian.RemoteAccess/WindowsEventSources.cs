using System.Diagnostics.Eventing.Reader;
using System.Security;
using System.Xml.Linq;
using Guardian.Core;

namespace Guardian.RemoteAccess;

public sealed class WindowsEventSources
{
    public SensorResult<IReadOnlyList<SecurityEvent>> ReadRemote(CancellationToken token) => Read(
        "Security", "*[System[(EventID=4624 or EventID=4625) and TimeCreated[timediff(@SystemTime) <= 604800000]] and EventData[Data[@Name='LogonType']='10']]",
        (id, data) => (id == 4624 ? "Inicio de sesión remoto registrado" : "Autenticación remota fallida",
            data.GetValueOrDefault("TargetUserName") ?? "", $"Origen: {data.GetValueOrDefault("IpAddress") ?? "sin dirección registrada"} · Evento {id} · Tipo 10."),
        Severity.Information, token);

    public SensorResult<IReadOnlyList<SecurityEvent>> ReadDefender(CancellationToken token) => Read(
        "Microsoft-Windows-Windows Defender/Operational", "*[System[EventID=1116 and TimeCreated[timediff(@SystemTime) <= 604800000]]]",
        (id, data) => ("Detección registrada por Microsoft Defender", "Microsoft Defender",
            $"{data.GetValueOrDefault("Threat Name") ?? "Nombre sin registrar"} · Evento {id}. Consulta Seguridad de Windows para ver el estado de la acción."),
        Severity.Confirmed, token);

    private static SensorResult<IReadOnlyList<SecurityEvent>> Read(string channel, string query,
        Func<int, Dictionary<string, string>, (string Title, string App, string Evidence)> describe,
        Severity severity, CancellationToken token)
    {
        var events = new List<SecurityEvent>();
        try
        {
            using var reader = new EventLogReader(new EventLogQuery(channel, PathType.LogName, query) { ReverseDirection = true });
            while (events.Count < 100)
            {
                token.ThrowIfCancellationRequested();
                using var entry = reader.ReadEvent();
                if (entry is null) break;
                if (entry.TimeCreated is not DateTime observed) continue;
                var info = describe(entry.Id, EventData(entry));
                events.Add(new(observed.ToUniversalTime(), channel, info.App, info.Title, severity, info.Evidence));
            }
            return new(events, SensorState.Available, channel, "Hasta 100 eventos de los últimos siete días.");
        }
        catch (Exception error) when (error is EventLogException or UnauthorizedAccessException or SecurityException)
        {
            return new(events, events.Count == 0 ? EventLogHealth.Classify(error) : SensorState.Partial, channel,
                $"Windows no permitió consultar todo el registro ({error.GetType().Name}).");
        }
    }
    internal static Dictionary<string, string> EventData(EventRecord entry)
    {
        var xml = XElement.Parse(entry.ToXml());
        var ns = xml.Name.Namespace;
        var data = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var node in xml.Element(ns + "EventData")?.Elements(ns + "Data") ?? [])
            if ((string?)node.Attribute("Name") is { } name) data.TryAdd(name, node.Value);
        return data;
    }
}
