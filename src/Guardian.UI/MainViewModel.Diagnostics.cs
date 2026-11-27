using System.Text;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Guardian.Core;
using Guardian.RemoteAccess;
using Guardian.Storage;
using Guardian.Windows;
using Microsoft.Win32;

namespace Guardian.UI;

public sealed partial class MainViewModel
{
    private static readonly SensorHealth NotChecked = new(DiagnosticState.Unchecked, "Aún no se ha comprobado.");
    private SensorHealth antivirusHealth = NotChecked, firewallHealth = NotChecked, defenderHealth = NotChecked,
        remoteHealth = NotChecked, inventoryHealth = NotChecked;
    private bool sampleError;
    private readonly RecentFaults faults = new();
    private DateTimeOffset lastDiagnostic;
    private SensorHealth securityAccess = NotChecked, sysmonAccess = NotChecked;
    private DatabaseInspection? database;
    private SelfSample? diagnosticSelf;
    private bool maintenanceActive;
    private bool syntheticActive;

    [ObservableProperty] private IReadOnlyList<DiagnosticFault> diagnosticFaults = [];
    [ObservableProperty] private string diagnosticsStatus = "Abre esta sección para comprobar las fuentes locales.";
    [ObservableProperty] private string databaseStatus = "SQLite todavía sin comprobar.";
    [ObservableProperty] private string diagnosticResources = "Consumo propio sin comprobar.";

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
            new("Servicios y tareas", inventoryHealth, "Inventario bajo demanda en Inicio automático."),
            new("ETW · recuperación propia", kernel.RecoveryHealth, "Comprueba solo la sesión identificada en el perfil local."),
            new("Registro Security · acceso", securityAccess, "Apertura del canal con los permisos actuales, sin recuperar eventos."),
            new("Canal de Sysmon · acceso", sysmonAccess, "Apertura del canal local, si existe. No instala ni inicia Sysmon."),
            new("SQLite · integridad", database?.Health ?? NotChecked, "Comprobación rápida de SQLite en modo de solo lectura.")
        ];
        if (!SensorDiagnostics.SequenceEqual(next)) SensorDiagnostics = next;
    }

    private void ReportFault(FaultArea area, Exception error)
    {
        faults.Record(area, error);
        if (activeSection == "Diagnóstico de sensores") DiagnosticFaults = faults.Snapshot();
    }

    private void RefreshDiagnosticsOnEntry()
    {
        DiagnosticFaults = faults.Snapshot();
        if (DateTimeOffset.UtcNow - lastDiagnostic < TimeSpan.FromSeconds(30)) return;
        if (RefreshDiagnosticsCommand.CanExecute(null)) RefreshDiagnosticsCommand.Execute(null);
    }

    [RelayCommand]
    private Task RefreshDiagnosticsAsync() => RunAsync(async () =>
    {
        if (closing || syntheticActive || maintenanceActive) return;
        DiagnosticsStatus = "Comprobando fuentes y base local…";
        try
        {
            var token = lifetime.Token;
            var report = await Task.Run(() =>
            {
                var security = ChannelDiagnostics.Security();
                var sysmon = ChannelDiagnostics.Sysmon();
                var inspection = store.Inspect(token);
                return (security, sysmon, inspection, own: new SelfPerformance().Read());
            }, token);
            securityAccess = report.security;
            sysmonAccess = report.sysmon;
            database = report.inspection;
            diagnosticSelf = report.own;
            DatabaseStatus = $"{database.Health.Detail} Tamaño físico (BD, WAL y SHM): {Bytes(database.PhysicalBytes)}. " +
                $"Páginas reutilizables: {Bytes(database.ReusableBytes)}.";
            DiagnosticResources = $"CPU {FormatPercent(IsMonitoring ? ownLatest?.CpuPercent : null)} · RAM {Bytes(report.own.WorkingSetBytes)} " +
                $"· Memoria privada {Bytes(report.own.PrivateBytes)} · {report.own.Threads} hilos · {report.own.Handles} identificadores";
            await LoadFirewallAsync();
            await LoadAntivirusAsync();
            UpdateDiagnostics();
            lastDiagnostic = DateTimeOffset.UtcNow;
            DiagnosticsStatus = $"Última comprobación local: {lastDiagnostic.ToLocalTime():T}.";
        }
        catch
        {
            DiagnosticsStatus = "La comprobación no terminó. Consulta los errores recientes.";
            throw;
        }
    });

    [RelayCommand]
    private Task ExportDiagnosticsAsync() => RunAsync(async () =>
    {
        var dialog = new SaveFileDialog { Filter = "Diagnóstico (*.json)|*.json", DefaultExt = ".json",
            FileName = "Guardian-diagnostico-sin-datos-personales" };
        if (dialog.ShowDialog() != true) return;
        ValidateExportPath(dialog.FileName, ".json");
        var metrics = new DiagnosticMetrics(IsMonitoring ? ownLatest?.CpuPercent : null, diagnosticSelf?.WorkingSetBytes,
            diagnosticSelf?.PrivateBytes, diagnosticSelf?.Threads, diagnosticSelf?.Handles,
            database?.Schema, database?.PhysicalBytes, database?.ReusableBytes);
        var text = DiagnosticReport.Format(typeof(MainViewModel).Assembly.GetName().Version!, SensorDiagnostics, metrics, faults.Snapshot());
        await AtomicExport.WriteAsync(dialog.FileName,
            (output, token) => output.WriteAsync(Encoding.UTF8.GetBytes(text), token).AsTask(), lifetime.Token);
        Feedback = "Diagnóstico guardado sin rutas, registros de Windows ni mensajes de error sin filtrar.";
    });

    [RelayCommand]
    private Task BackupDatabaseAsync() => RunAsync(async () =>
    {
        if (maintenanceActive || syntheticActive || closing) return;
        var dialog = new SaveFileDialog { Filter = "Respaldo de Guardian (*.guardian-backup)|*.guardian-backup",
            FileName = $"Guardian-respaldo-{DateTime.Now:yyyyMMdd-HHmmss}", DefaultExt = ".guardian-backup", OverwritePrompt = false };
        if (dialog.ShowDialog() != true) return;
        ValidateExportPath(dialog.FileName, ".guardian-backup");
        maintenanceActive = true;
        try
        {
            var token = lifetime.Token;
            await Task.Run(() => store.BackupTo(dialog.FileName, token), token);
            Feedback = "Respaldo creado. Guárdalo en una carpeta privada del mismo perfil.";
        }
        finally { maintenanceActive = false; }
    });

    [RelayCommand]
    private Task CompactDatabaseAsync() => RunAsync(async () =>
    {
        if (IsMonitoring || maintenanceActive || syntheticActive || closing) { Feedback = "Pausa la monitorización antes de compactar SQLite."; return; }
        if (MessageBox.Show("SQLite recuperará páginas libres. Se requiere espacio temporal y se conservarán los registros activos.",
            "Compactar base local", MessageBoxButton.OKCancel, MessageBoxImage.Information, MessageBoxResult.Cancel) != MessageBoxResult.OK) return;
        maintenanceActive = true;
        try
        {
            var token = lifetime.Token;
            await Task.Run(() => store.Compact(token), token);
            Feedback = "Compactación terminada. Actualiza el diagnóstico para comprobar el tamaño.";
        }
        finally { maintenanceActive = false; }
    });

    private static string Bytes(long? value) => value is long size ? $"{size / 1048576d:N2} MiB" : "—";
}
