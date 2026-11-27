using System.Text.Json;
using System.Text.Json.Serialization;

namespace Guardian.Core;

public enum FaultArea { Sampling, Operation, Shutdown }
public enum FaultKind { Permission, Io, InvalidInput, InvalidState, Timeout, Other }

public sealed record DiagnosticFault(FaultArea Area, FaultKind Kind)
{
    public string Description => $"{Area switch
    {
        FaultArea.Sampling => "Muestreo",
        FaultArea.Shutdown => "Cierre",
        _ => "Operación"
    }} · {Kind switch
    {
        FaultKind.Permission => "Acceso restringido",
        FaultKind.Io => "Entrada o salida",
        FaultKind.InvalidInput => "Entrada inválida",
        FaultKind.InvalidState => "Estado inválido",
        FaultKind.Timeout => "Tiempo agotado",
        _ => "Otro error"
    }}";
}

public sealed class RecentFaults
{
    private const int Limit = 32;
    private readonly Queue<DiagnosticFault> entries = new();

    public void Record(FaultArea area, Exception error)
    {
        var kind = error switch
        {
            UnauthorizedAccessException or System.Security.SecurityException => FaultKind.Permission,
            IOException => FaultKind.Io,
            ArgumentException => FaultKind.InvalidInput,
            InvalidOperationException => FaultKind.InvalidState,
            TimeoutException => FaultKind.Timeout,
            _ => FaultKind.Other
        };
        if (entries.Count == Limit) entries.Dequeue();
        entries.Enqueue(new(area, kind));
    }

    public IReadOnlyList<DiagnosticFault> Snapshot() => entries.Reverse().ToArray();
}

public sealed record DiagnosticMetrics(double? CpuPercent, long? WorkingSetBytes, long? PrivateBytes, int? Threads,
    int? Handles, int? DatabaseSchema, long? DatabaseBytes, long? ReusableBytes);

public static class DiagnosticReport
{
    private static readonly string[] KnownSensors =
    [
        "Procesos", "Conexiones · IP Helper", "Recursos del equipo", "Cambios de carpetas",
        "Auditoría · Security 4663", "ETW · disco y red", "ETW · recuperación propia", "Sysmon · evento 3",
        "Antivirus · Centro de seguridad", "Defender · detecciones", "Firewall", "Sesiones · WTS",
        "Servicios y tareas", "Registro Security · acceso", "Canal de Sysmon · acceso", "SQLite · integridad"
    ];

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static string Format(Version version, IReadOnlyList<SensorDiagnostic> diagnostics,
        DiagnosticMetrics measurements, IReadOnlyList<DiagnosticFault> faults) =>
        JsonSerializer.Serialize(new
        {
            Formato = 1,
            Producto = "Guardian PC Pro",
            Version = version.ToString(),
            Sensores = KnownSensors.Select(name => new
            {
                Sensor = name,
                Estado = diagnostics.FirstOrDefault(sensor => string.Equals(sensor.Name, name, StringComparison.Ordinal))?.Health.State
                    ?? DiagnosticState.Unchecked
            }),
            Mediciones = measurements,
            ErroresRecientes = faults.GroupBy(fault => (fault.Area, fault.Kind))
                .Select(group => new { Area = group.Key.Area, Categoria = group.Key.Kind, Cantidad = group.Count() })
        }, Options);
}
