using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Guardian.Core;
using Guardian.Infrastructure;
using Guardian.RemoteAccess;
using Guardian.Windows;

namespace Guardian.UI;

public sealed partial class MainViewModel
{
    private readonly KernelActivity kernel = kernelActivity;
    private readonly AdvancedEventSources liveSources = advancedEventSources;
    private readonly SelfPerformance self = selfPerformance;
    private readonly BackgroundInventory background = backgroundInventory;
    private readonly IntegrityConfirmation integrity = new();
    private long lastIntegrityCheck;
    private int nextIntegrity;
    private IReadOnlyList<string> auditFolders = [];
    private readonly Queue<FileReadObservation> auditBuffer = new();
    private readonly Queue<SysmonObservation> sysmonBuffer = new();
    private readonly Dictionary<string, Queue<ApplicationPerformance>> appHistory = new(StringComparer.OrdinalIgnoreCase);
    private SelfSample? ownLatest;

    [ObservableProperty] private bool appDetailsExpanded;
    [ObservableProperty] private bool useEtw;
    [ObservableProperty] private bool useSysmon;
    [ObservableProperty] private bool omitApplicationNames;
    [ObservableProperty] private string historyMiB = "32";
    [ObservableProperty] private string etwStatus = "ETW desactivado.";
    [ObservableProperty] private string sysmonStatus = "Sysmon desactivado.";
    [ObservableProperty] private string liveAuditStatus = "Auditoría en directo desactivada.";
    [ObservableProperty] private IReadOnlyList<FileReadObservation> liveFileEvents = [];
    [ObservableProperty] private IReadOnlyList<ProcessObservation> appProcesses = [];
    [ObservableProperty] private IReadOnlyList<ConnectionObservation> appConnections = [];
    [ObservableProperty] private IReadOnlyList<ApplicationPerformance> appPerformance = [];
    [ObservableProperty] private IReadOnlyList<SysmonObservation> appSysmonEvents = [];
    [ObservableProperty] private IReadOnlyList<BackgroundComponent> backgroundComponents = [];
    [ObservableProperty] private string backgroundStatus = "Inventario bajo demanda.";
    [ObservableProperty] private string integrityStatus = "Selecciona una aplicación para registrar una referencia SHA-256.";
    [ObservableProperty] private string selfStatus = "Esperando una muestra de Guardian PC Pro.";

    partial void OnAppDetailsExpandedChanged(bool value)
    {
        if (!value) return;
        UpdateAdvancedPresentation();
        UpdateSelectedAppReads();
    }

    private Task ConfigureEtwAsync() => kernel.SetEnabledAsync(
        sampling is { IsCancellationRequested: false } && settings.EnableEtw && Watched.Count > 0);

    private void LoadAdvancedPreferences()
    {
        UseEtw = settings.EnableEtw;
        UseSysmon = settings.EnableSysmon;
        OmitApplicationNames = settings.OmitApplicationNames;
        HistoryMiB = settings.HistoryMiB.ToString(System.Globalization.CultureInfo.CurrentCulture);
    }

    private async Task LoadAuditScopeAsync()
    {
        auditFolders = await Task.Run(store.GetAuditFolders, lifetime.Token);
        auditBuffer.Clear();
        LiveFileEvents = [];
        LiveAuditStatus = $"Carpetas autorizadas: {auditFolders.Count}.";
        if (sampling is { IsCancellationRequested: false }) liveSources.StartAudit(auditFolders);
        UpdateSelectedAppReads();
        UpdateDiagnostics();
    }

    private void ConfigureLiveSysmon()
    {
        sysmonBuffer.Clear();
        AppSysmonEvents = [];
        if (sampling is { IsCancellationRequested: false })
            liveSources.StartSysmon(settings.EnableSysmon, Watched.Select(item => item.Executable).ToArray());
    }

    private async Task StopAdvancedAsync()
    {
        liveSources.Dispose();
        await kernel.SetEnabledAsync(false);
        self.Reset();
        integrity.Reset();
        EtwStatus = kernel.Status;
        LiveAuditStatus = "Auditoría en directo en pausa.";
        SysmonStatus = "Sysmon en pausa.";
    }

    private IReadOnlyDictionary<ProcessIdentity, ActivityBytes> ReadActivity(Snapshot snapshot,
        IReadOnlyDictionary<ProcessIdentity, ProcessActivityWindow.Pending> captured)
    {
        var paths = snapshot.Watched.Select(item => item.Executable).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var identities = snapshot.Processes.Data.Where(item => item.StartedUtc.HasValue &&
            item.Executable is { } executable && paths.Contains(executable))
            .Select(item => new ProcessIdentity(item.Pid, item.StartedUtc!.Value)).ToArray();
        return kernel.Advance(captured, identities, snapshot.Time);
    }

    private void ProcessAdvancedSample(Snapshot snapshot, IReadOnlyDictionary<ProcessIdentity, ActivityBytes>? bytes, SelfSample sample)
    {
        ownLatest = sample;
        var enabledPaths = snapshot.Watched.Select(item => item.Executable).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var old in appHistory.Keys.Where(path => !enabledPaths.Contains(path)).ToArray()) appHistory.Remove(old);
        var processes = snapshot.Processes.Data.ToLookup(item => item.Executable, StringComparer.OrdinalIgnoreCase);
        var audited = liveSources.DrainAudit();
        var auditedCounts = audited.Items.Where(item => item.ImagePath is not null)
            .ToLookup(item => item.ImagePath!, StringComparer.OrdinalIgnoreCase);
        bool auditActive = liveSources.AuditHealth.State == DiagnosticState.Active;

        foreach (var app in snapshot.Watched)
        {
            int? fileEvents = auditActive ? auditedCounts[app.Executable].Count() : null;
            if (app.CpuPercent is null && app.MemoryMiB is null && fileEvents is not > 0) continue;
            var sampleBytes = default(ActivityBytes);
            bool hasBytes = false;
            foreach (var process in processes[app.Executable])
            {
                if (bytes is null || process.StartedUtc is not { } started || !bytes.TryGetValue(new(process.Pid, started), out var observed)) continue;
                hasBytes = true;
                sampleBytes = new(sampleBytes.DiskRead + observed.DiskRead, sampleBytes.DiskWritten + observed.DiskWritten,
                    sampleBytes.Sent + observed.Sent, sampleBytes.Received + observed.Received);
            }

            if (!appHistory.TryGetValue(app.Executable, out var history)) appHistory[app.Executable] = history = new();
            AddBounded(history, new(snapshot.Time, app.CpuPercent, app.MemoryMiB, hasBytes ? sampleBytes.DiskRead : null,
                hasBytes ? sampleBytes.DiskWritten : null, hasBytes ? sampleBytes.Sent : null, hasBytes ? sampleBytes.Received : null, fileEvents), 45);
        }

        foreach (var entry in audited.Items)
            AddBounded(auditBuffer, ObservationCorrelation.Match(entry, snapshot.Time, snapshot.Processes.Data, snapshot.Network.Data), 240);
        var sysmon = liveSources.DrainSysmon();
        foreach (var entry in sysmon.Items) AddBounded(sysmonBuffer, entry, 240);
        if (presentationActive)
        {
            EtwStatus = kernel.Status;
            LiveAuditStatus = $"Carpetas autorizadas: {auditFolders.Count}. {audited.Status}";
            SysmonStatus = $"Sysmon · {sysmon.Status}";
            if (audited.Items.Count > 0)
            {
                if (activeSection == "Monitor de archivos") LiveFileEvents = auditBuffer.Reverse().ToArray();
                if (WatchingView) UpdateSelectedAppReads();
            }
        }
    }

    private static void AddBounded<T>(Queue<T> buffer, T entry, int limit)
    {
        if (buffer.Count == limit) buffer.Dequeue();
        buffer.Enqueue(entry);
    }

    private void UpdateAdvancedPresentation()
    {
        if (!presentationActive) return;
        if (ownLatest is { } current)
            SelfStatus = $"CPU {FormatPercent(current.CpuPercent)} · RAM {current.WorkingSetBytes / 1048576d:N1} MiB · " +
                $"Privada {current.PrivateBytes / 1048576d:N1} MiB · {current.Handles} identificadores · {current.Threads} hilos";

        if (!AppDetailsExpanded || !WatchingView) return;
        var path = SelectedWatched?.Executable;
        if (path is null || latest is not { } snapshot)
        {
            AppProcesses = [];
            AppConnections = [];
            AppPerformance = [];
            UpdateApplicationTrends([]);
            AppSysmonEvents = [];
            return;
        }

        AppProcesses = snapshot.Processes.Data.Where(item => path.Equals(item.Executable, StringComparison.OrdinalIgnoreCase)).ToArray();
        var identities = AppProcesses.Where(item => item.StartedUtc.HasValue)
            .Select(item => new ProcessIdentity(item.Pid, item.StartedUtc!.Value)).ToHashSet();
        AppConnections = snapshot.Network.Data.Where(item => item.OwnerStartedUtc is { } started &&
            identities.Contains(new(item.Pid, started))).Take(256).ToArray();
        AppPerformance = appHistory.TryGetValue(path, out var history) ? history.Reverse().ToArray() : [];
        UpdateApplicationTrends(AppPerformance);
        AppSysmonEvents = sysmonBuffer.Reverse().Where(item => path.Equals(item.Image, StringComparison.OrdinalIgnoreCase)).ToArray();
    }

    [RelayCommand]
    private void OpenFolderAuditGuide()
    {
        if (SelectedFolder is not { } path) { Feedback = "Selecciona una carpeta propia de la lista."; return; }
        var decision = MessageBox.Show(
            "En las propiedades de la carpeta, ve a Seguridad → Opciones avanzadas → Auditoría. " +
            "Si tu equipo ya audita el sistema de archivos, añade una entrada de éxito para tu cuenta y solo para esta carpeta y sus archivos. " +
            "Elige únicamente los derechos que quieres observar. Para deshacerlo, elimina la entrada que añadiste. " +
            "Pulsa Aceptar para abrir Propiedades.",
            "Asistente de auditoría", MessageBoxButton.OKCancel, MessageBoxImage.Information, MessageBoxResult.Cancel);
        if (decision != MessageBoxResult.OK) return;
        try
        {
            EnsureLocalPath(path);
            if (!SHObjectProperties(IntPtr.Zero, 2, path, "Security"))
                Feedback = "Windows no abrió las propiedades. Abre Seguridad desde el Explorador.";
        }
        catch (ArgumentException error) { Feedback = error.Message; }
    }

    [DllImport("shell32.dll", EntryPoint = "SHObjectProperties", ExactSpelling = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SHObjectProperties(IntPtr owner, uint kind, string name, string page);

    [RelayCommand]
    private Task SetFolderAuditAsync(string action) => RunAsync(async () =>
    {
        if (SelectedFolder is not { } path) { Feedback = "Selecciona una carpeta propia de la lista."; return; }
        bool enable = action == "enable";
        string message = enable
            ? "Permitir a Guardian consultar nuevos eventos de auditoría 4663 para esta carpeta mientras la monitorización esté activa."
            : "Revocar la autorización de Guardian y limpiar los eventos de la sesión. Los registros y la auditoría de Windows conservan su propia configuración.";
        if (MessageBox.Show($"{message}\n\n{path}", "Confirmar ámbito de auditoría",
            MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        await Task.Run(() => store.SetFolderAudit(path, enable), lifetime.Token);
        await LoadAuditScopeAsync();
    });

    [RelayCommand]
    private Task ReadBackgroundAsync() => RunAsync(async () =>
    {
        var result = await Task.Run(() => background.Read(lifetime.Token), lifetime.Token);
        BackgroundComponents = result.Data;
        inventoryHealth = SensorHealth.FromResult(result, active: false);
        UpdateDiagnostics();
        BackgroundStatus = Present("Servicios y tareas programadas", result);
    });

    [RelayCommand]
    private Task DeleteBeforeAsync() => RunAsync(async () =>
    {
        if (HistoryFrom is not { } date) { Feedback = "Selecciona la fecha de corte en Fecha inicial."; return; }
        if (MessageBox.Show($"¿Eliminar los registros anteriores a {date:d}?", "Eliminar historial por fecha",
            MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        var cutoff = new DateTimeOffset(DateTime.SpecifyKind(date.Date, DateTimeKind.Local)).ToUniversalTime();
        var deleted = await Task.Run(() => store.ClearBefore(cutoff), lifetime.Token);
        historyOffset = 0;
        await ReloadHistoryAsync();
        Feedback = $"Registros eliminados: {deleted}.";
    });

    [RelayCommand]
    private Task SetIntegrityBaselineAsync() => RunAsync(async () =>
    {
        if (SelectedWatched is not { } selected) { Feedback = "Selecciona una aplicación vigilada."; return; }
        if (MessageBox.Show("Registrar el SHA-256 actual como referencia y comprobar periódicamente solo este ejecutable.",
            "Confirmar referencia de integridad", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        await Task.Run(async () => store.SetIntegrityBaseline(selected.Executable,
            await HashExecutableAsync(selected.Executable, lifetime.Token)), lifetime.Token);
        IntegrityStatus = $"Referencia registrada para {selected.Name}.";
    });

    [RelayCommand]
    private Task DropIntegrityBaselineAsync() => RunAsync(async () =>
    {
        if (SelectedWatched is not { } selected) { Feedback = "Selecciona una aplicación vigilada."; return; }
        await Task.Run(() => store.RemoveIntegrityBaseline(selected.Executable), lifetime.Token);
        IntegrityStatus = $"Comprobación periódica desactivada para {selected.Name}.";
    });

    private async Task<SecurityEvent?> CheckIntegrityAsync(CancellationToken token)
    {
        long time = Stopwatch.GetTimestamp();
        if (lastIntegrityCheck != 0 && Stopwatch.GetElapsedTime(lastIntegrityCheck, time) < TimeSpan.FromSeconds(30)) return null;
        lastIntegrityCheck = time;
        var baselines = store.GetIntegrityBaselines();
        integrity.Retain(baselines);
        if (baselines.Count == 0) return null;
        var baseline = baselines[nextIntegrity++ % baselines.Count];
        string digest;
        try { digest = await HashExecutableAsync(baseline.Path, token); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            integrity.Observe(baseline, baseline.Digest);
            return null;
        }
        if (!integrity.Observe(baseline, digest)) return null;
        var entry = new SecurityEvent(DateTimeOffset.UtcNow, "Guardian · SHA-256", Path.GetFileName(baseline.Path),
            "Cambio de integridad · revisar", Severity.Review,
            $"Dos lecturas devolvieron el mismo cambio de SHA-256. Referencia {baseline.Digest}. Actual {digest}. Puede corresponder a una actualización autorizada.");
        return store.RecordIntegrityChange(baseline, digest, entry) ? entry : null;
    }

    private static async Task<string> HashExecutableAsync(string path, CancellationToken token)
    {
        EnsureFixedFile(path);
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.Asynchronous);
        if (stream.Length > 64 * 1024 * 1024) throw new IOException("El ejecutable supera 64 MiB.");
        return Convert.ToHexString(await SHA256.HashDataAsync(stream, token));
    }
}
