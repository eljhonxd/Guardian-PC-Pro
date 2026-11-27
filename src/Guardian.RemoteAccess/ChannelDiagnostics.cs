using System.Diagnostics.Eventing.Reader;
using System.Security;
using Guardian.Core;

namespace Guardian.RemoteAccess;

public static class ChannelDiagnostics
{
    public static SensorHealth Security() => Open("Security");
    public static SensorHealth Sysmon() => Open("Microsoft-Windows-Sysmon/Operational");

    private static SensorHealth Open(string channel)
    {
        try
        {
            using var reader = new EventLogReader(new EventLogQuery(channel, PathType.LogName));
            return new(DiagnosticState.Available, "Windows permitió abrir el canal local. La prueba no recupera entradas.");
        }
        catch (Exception error) when (error is EventLogException or UnauthorizedAccessException or SecurityException)
        {
            return EventLogHealth.FromException(error);
        }
    }
}
