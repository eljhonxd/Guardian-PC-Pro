using System.Diagnostics.Eventing.Reader;
using System.Security;
using Guardian.Core;

namespace Guardian.RemoteAccess;

internal static class EventLogHealth
{
    public static SensorState Classify(Exception error) => error switch
    {
        UnauthorizedAccessException or SecurityException or { HResult: unchecked((int)0x80070005) }
            => SensorState.PermissionDenied,
        EventLogNotFoundException => SensorState.Unavailable,
        _ => SensorState.Error
    };

    public static SensorHealth FromException(Exception error) => SensorHealth.FromResult(
        new SensorResult<bool>(false, Classify(error), "Windows Event Log",
            $"Windows interrumpió o rechazó la consulta ({error.GetType().Name})."), active: false);
}
