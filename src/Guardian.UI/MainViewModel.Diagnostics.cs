using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Guardian.Core;

namespace Guardian.UI;

public sealed partial class MainViewModel
{
    private static readonly SensorHealth NotChecked = new(DiagnosticState.Unchecked, "Aún no se ha comprobado.");
    private SensorHealth antivirusHealth = NotChecked, firewallHealth = NotChecked, defenderHealth = NotChecked,
        remoteHealth = NotChecked, inventoryHealth = NotChecked;
    private bool sampleError;

    [ObservableProperty] private IReadOnlyList<SensorDiagnostic> sensorDiagnostics = [];

    private void UpdateDiagnostics()
    {
        var snapshot = latest;
        SensorHealth Unmeasured() => sampleError ? new(DiagnosticState.Error, "La última muestra falló. La vista conserva los datos anteriores.") : NotChecked;
        var etw = kernel.Health;
        var sysmon = liveSources.SysmonHealth;
        if (settings.EnableEtw && Watched.Count == 0 && etw.State == DiagnosticState.Disabled)
            etw = new(DiagnosticState.Disabled, "Requiere seleccionar una aplicación.");
        if (settings.EnableSysmon && Watched.Count == 0 && sysmon.State == DiagnosticState.Disabled)
            sysmon = new(DiagnosticState.Disabled, "Requiere seleccionar una aplicación.");

        SensorDiagnostic[] next =
        [
            new("Procesos", sampleError || snapshot is null ? Unmeasured() : SensorHealth.FromResult(snapshot.Processes, IsMonitoring),
                "Identidad y uso de las aplicaciones visibles. Windows puede ocultar procesos protegidos."),
            new("Conexiones · IP Helper", sampleError || snapshot is null ? Unmeasured() : SensorHealth.FromResult(snapshot.Network, IsMonitoring),
                "Extremos de red en una muestra. Las conexiones no revelan lo que se envió."),
            new("Recursos del equipo", sampleError || snapshot is null ? Unmeasured() : SensorHealth.FromResult(snapshot.Resources, IsMonitoring),
                "CPU, RAM y red del equipo. Las tasas requieren más de una muestra."),
            new("Cambios de carpetas", folders.Health, "Creación, cambios y eliminaciones observados en carpetas elegidas."),
            new("Auditoría · Security 4663", liveSources.AuditHealth, "Requiere autorización por carpeta, SACL de Windows y acceso al registro Security."),
            new("ETW · disco y red", etw, "Opcional. Windows puede exigir permisos de trazado. Los recuentos dependen de la atribución de Windows."),
            new("Sysmon · evento 3", sysmon, "Opcional. Requiere Sysmon instalado, evento 3 configurado y permiso de lectura."),
            new("Antivirus · Centro de seguridad", antivirusHealth, "Última consulta de protección registrada por Windows."),
            new("Defender · detecciones", defenderHealth, "Consultar Detección de amenazas para leer detecciones registradas por Microsoft Defender."),
            new("Firewall", firewallHealth, "Consulta de los perfiles activos. Los cambios requieren confirmación en su propia sección."),
            new("Sesiones · WTS", remoteHealth, "Consultar Accesos remotos para comprobar sesiones RDP activas visibles."),
            new("Servicios y tareas", inventoryHealth, "Inventario bajo demanda en Inicio automático.")
        ];
        if (!SensorDiagnostics.SequenceEqual(next)) SensorDiagnostics = next;
    }

    [RelayCommand]
    private Task RefreshDiagnosticsAsync() => RunAsync(async () =>
    {
        await LoadFirewallAsync();
        await LoadAntivirusAsync();
        UpdateDiagnostics();
    });
}
