namespace Guardian.Core;

public enum DiagnosticState { Unchecked, Available, Active, Disabled, PermissionDenied, Partial, Unavailable, Error }

public sealed record SensorHealth(DiagnosticState State, string Detail)
{
    public static SensorHealth FromResult<T>(SensorResult<T> sample, bool active) =>
        new(sample.State switch
        {
            SensorState.Available => active ? DiagnosticState.Active : DiagnosticState.Available,
            SensorState.Partial => DiagnosticState.Partial,
            SensorState.PermissionDenied => DiagnosticState.PermissionDenied,
            SensorState.Error => DiagnosticState.Error,
            _ => DiagnosticState.Unavailable
        }, sample.Detail ?? sample.Source);
}

public sealed record SensorDiagnostic(string Name, SensorHealth Health, string Purpose)
{
    public string Status => Health.State switch
    {
        DiagnosticState.Available => "Disponible",
        DiagnosticState.Active => "Activo",
        DiagnosticState.Disabled => "Desactivado",
        DiagnosticState.PermissionDenied => "Permisos insuficientes",
        DiagnosticState.Partial => "Cobertura parcial",
        DiagnosticState.Unavailable => "No disponible",
        DiagnosticState.Error => "Error de funcionamiento",
        _ => "Sin comprobar"
    };
}
