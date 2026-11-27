using System.Diagnostics.Eventing.Reader;
using System.Security;
using Guardian.Core;

namespace Guardian.RemoteAccess;

public sealed class FolderAudit
{
    private const string Channel = "Security · 4663";

    public SensorResult<IReadOnlyList<FileReadObservation>> Read(IReadOnlyList<string> folders, CancellationToken token)
    {
        if (folders.Count == 0) return new([], SensorState.Unavailable, Channel, "Selecciona una carpeta propia.");
        const string query = "*[System[EventID=4663 and TimeCreated[timediff(@SystemTime) <= 3600000]]]";
        var events = new List<FileReadObservation>();
        try
        {
            using var reader = new EventLogReader(new EventLogQuery("Security", PathType.LogName, query) { ReverseDirection = true });
            for (int scanned = 0; scanned < 5000 && events.Count < 100; scanned++)
            {
                token.ThrowIfCancellationRequested();
                using var entry = reader.ReadEvent();
                if (entry is null)
                    return new(events, SensorState.Partial, Channel,
                        "Última hora. Los resultados dependen de la política y de la SACL de cada carpeta.");
                if (entry.TimeCreated is not DateTime time) continue;
                var observed = FileReadObservation.FromAudit(time.ToUniversalTime(), WindowsEventSources.EventData(entry), folders);
                if (observed is not null) events.Add(observed);
            }
            return new(events, SensorState.Partial, Channel, "Se alcanzó el límite de consulta. Se muestran hasta 100 coincidencias.");
        }
        catch (Exception error) when (error is EventLogException or UnauthorizedAccessException or SecurityException)
        {
            return new(events, events.Count == 0 ? EventLogHealth.Classify(error) : SensorState.Partial, Channel,
                $"Registro inaccesible con los permisos actuales ({error.GetType().Name}).");
        }
    }
}
