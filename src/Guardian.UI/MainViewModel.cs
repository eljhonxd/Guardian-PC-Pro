using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Guardian.Core;
using Guardian.FileMonitor;
using Guardian.Infrastructure;
using Guardian.Privacy;
using Guardian.Processes;
using Guardian.RemoteAccess;
using Guardian.Storage;
using Guardian.ThreatDetection;
using Guardian.Windows;
using Microsoft.Win32;

namespace Guardian.UI;

public sealed partial class MainViewModel(LocalStore store, MonitoringSession monitor, FolderMonitor folders,
    WindowsEventSources eventSources, SystemInventory inventory, FileChangeRule fileRule,
    FolderAudit folderAudit, RemoteSessions remoteSessions, ApplicationFirewall applicationFirewall,
    KernelActivity kernelActivity, AdvancedEventSources advancedEventSources, SelfPerformance selfPerformance,
    BackgroundInventory backgroundInventory) : ObservableObject, IDisposable
{
    private readonly FolderAudit audit = folderAudit;
    private readonly RemoteSessions sessions = remoteSessions;
    private readonly ApplicationFirewall appFirewall = applicationFirewall;
    private bool presentationActive = true;
    private string? activeSection = "Panel principal";
    private bool WatchingView => activeSection == "Aplicaciones vigiladas";
    private bool HistoryVisible => activeSection is "Panel principal" or "Historial";
    private bool historyDirty;
    private readonly Queue<double?> networkSamples = new();
    private const int PageSize = 75;
    private GuardianSettings settings = new();
    private CancellationTokenSource? sampling;
    private Task? loop;
    private Task? stopping;
    private bool closing;
    private int selectionRevision;
    private readonly CancellationTokenSource lifetime = new();
    private Snapshot? latest;
    private readonly Queue<double?> cpuSamples = new();
    private readonly Queue<double?> memorySamples = new();
    private DateTimeOffset nextNotification;
    private int historyOffset;
    private int historyRequest;
    private bool disposed;
    private bool initialized;

    public event Action<bool>? ThemeChanged;
    public event Action<SecurityEvent>? ShowAlert;
    public event Action? ViewHistory;

    [ObservableProperty] private bool compactMenu;
    [ObservableProperty] private bool isMonitoring;
    [ObservableProperty] private bool lightTheme;
    [ObservableProperty] private bool reduceMotion;
    [ObservableProperty] private bool alertsMuted;
    [ObservableProperty] private string interval = "5";
    [ObservableProperty] private string retention = "14";
    [ObservableProperty] private string eventLimit = "10000";
    [ObservableProperty] private string fileThreshold = "40";
    [ObservableProperty] private string status = "Iniciando…";
    [ObservableProperty] private string feedback = "";
    [ObservableProperty] private string lastSample = "—";
    [ObservableProperty] private string sensorSummary = "Esperando la primera muestra.";
    [ObservableProperty] private string alertSummary = "Esperando la primera muestra.";
    [ObservableProperty] private string firewallSummary = "Pendiente de consulta.";
    [ObservableProperty] private string antivirusSummary = "Pendiente de consulta.";
    [ObservableProperty] private string processCount = "—";
    [ObservableProperty] private string connectionCount = "—";
    [ObservableProperty] private string cpu = "—";
    [ObservableProperty] private string memory = "—";
    [ObservableProperty] private string network = "—";
    [ObservableProperty] private string processFilter = "";
    [ObservableProperty] private string networkFilter = "";
    [ObservableProperty] private string historyFilter = "";
    [ObservableProperty] private string historyPage = "";
    [ObservableProperty] private DateTime? historyFrom;
    [ObservableProperty] private string severityFilter = "Todas";
    [ObservableProperty] private IReadOnlyList<double?> cpuTrend = [];
    [ObservableProperty] private IReadOnlyList<double?> memoryTrend = [];
    [ObservableProperty] private IReadOnlyList<double?> networkTrend = [];
    [ObservableProperty] private double networkTrendMax = 1;
    [ObservableProperty] private IReadOnlyList<ProcessObservation> processRows = [];
    [ObservableProperty] private IReadOnlyList<ConnectionObservation> connectionRows = [];
    [ObservableProperty] private IReadOnlyList<ApplicationActivity> watched = [];
    [ObservableProperty] private IReadOnlyList<SecurityEvent> history = [];
    [ObservableProperty] private IReadOnlyList<SecurityEvent> recentHistory = [];
    [ObservableProperty] private IReadOnlyList<SecurityEvent> remoteEvents = [];
    [ObservableProperty] private IReadOnlyList<SecurityEvent> defenderEvents = [];
    [ObservableProperty] private IReadOnlyList<StartupItem> startupItems = [];
    [ObservableProperty] private IReadOnlyList<FirewallProfile> firewallProfiles = [];
    [ObservableProperty] private IReadOnlyList<string> monitoredFolders = [];
    [ObservableProperty] private ProcessObservation? selectedProcess;
    [ObservableProperty] private ApplicationActivity? selectedWatched;
    [ObservableProperty] private SecurityEvent? selectedEvent;
    [ObservableProperty] private string? selectedFolder;
    [ObservableProperty] private string cpuThreshold = "35";
    [ObservableProperty] private string processDetails = "";
    [ObservableProperty] private string folderStatus = "Selecciona carpetas propias para empezar.";
    [ObservableProperty] private string remoteStatus = "Consulta el registro de seguridad de Windows.";
    [ObservableProperty] private string defenderStatus = "Consulta las detecciones registradas por Microsoft Defender.";
    [ObservableProperty] private string startupStatus = "Consulta las entradas del registro y las carpetas de inicio.";

    public IReadOnlyList<string> Severities { get; } = ["Todas", "Informativa", "Riesgo bajo", "Requiere revisión", "Riesgo alto", "Confirmada"];
    public string MonitorAction => IsMonitoring ? "Pausar" : "Reanudar";

    public async Task InitializeAsync()
    {
        await RunAsync(async () =>
        {
            settings = await Task.Run(() =>
            {
                store.Initialize();
                return store.LoadSettings();
            }, lifetime.Token);
            LightTheme = settings.LightTheme;
            ReduceMotion = settings.ReduceMotion;
            Interval = settings.IntervalSeconds.ToString(CultureInfo.CurrentCulture);
            Retention = settings.RetentionDays.ToString(CultureInfo.CurrentCulture);
            EventLimit = settings.EventLimit.ToString(CultureInfo.CurrentCulture);
            FileThreshold = settings.FileChangeThreshold.ToString(CultureInfo.CurrentCulture);
            KeepFileNames = settings.KeepFileNames;
            LoadAdvancedPreferences();
            WindowBackdropIndex = settings.WindowBackdrop switch { 2 => 0, 3 => 1, _ => 2 };
            MonitoredFolders = await Task.Run(store.GetFolders, lifetime.Token);
            await kernel.RecoverAsync();
            await LoadAuditScopeAsync();
            await ReloadHistoryAsync();
            await LoadWatchedAsync();
            await LoadFirewallAsync();
            await LoadAntivirusAsync();
            initialized = true;
            Status = NeedsFirstRun ? "Preparar el primer inicio" : "Monitorización en pausa";
            if (!NeedsFirstRun && settings.StartMonitoring) StartSampling();
            UpdateDiagnostics();
        });
        if (Status == "Iniciando…") Status = "Error de inicialización";
    }

    partial void OnLightThemeChanged(bool value) => ThemeChanged?.Invoke(value);
    partial void OnIsMonitoringChanged(bool value) => OnPropertyChanged(nameof(MonitorAction));
    partial void OnProcessFilterChanged(string value) => ApplyProcessFilter();
    partial void OnNetworkFilterChanged(string value) => ApplyNetworkFilter();

    [RelayCommand]
    private void ToggleMenu() => CompactMenu = !CompactMenu;

    [RelayCommand]
    private Task ToggleMonitoringAsync() => RunAsync(async () =>
    {
        if (closing || setupWorking || maintenanceActive || syntheticActive) return;
        if (!initialized)
        {
            Feedback = "La monitorización requiere que Guardian termine de iniciar.";
            return;
        }
        if (IsMonitoring) await StopSamplingAsync();
        else StartSampling();
    });

    private void StartSampling()
    {
        if (disposed || closing || lifetime.IsCancellationRequested || sampling is not null) return;
        sampling = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        IsMonitoring = true;
        Status = "Monitorización activa";
        FolderStatus = folders.Configure(MonitoredFolders);
        liveSources.StartAudit(auditFolders);
        ConfigureLiveSysmon();
        loop = SampleAsync(sampling.Token);
        UpdateDiagnostics();
    }

    private Task StopSamplingAsync() => stopping is { IsCompleted: false } pending
        ? pending : stopping = StopSamplingCoreAsync();

    private async Task StopSamplingCoreAsync()
    {
        if (sampling is not { } current) return;
        current.Cancel();
        try
        {
            if (loop is { } running) await running;
        }
        finally
        {
            try { await StopAdvancedAsync(); }
            finally
            {
                folders.Stop();
                current.Dispose();
                sampling = null;
                loop = null;
                fileRule.Reset();
                monitor.Reset();
                IsMonitoring = false;
                Status = "Monitorización en pausa";
                FolderStatus = "Monitorización de carpetas en pausa.";
                UpdateDiagnostics();
            }
        }
    }

    private async Task SampleAsync(CancellationToken token)
    {
        await ConfigureEtwAsync();
        while (!token.IsCancellationRequested)
        {
            try
            {
                var current = settings;
                int revision = selectionRevision;
                var sample = await Task.Run(async () =>
                {
                    var capture = current.EnableEtw ? kernel.Take() : null;
                    var snapshot = monitor.Collect(current, token);
                    var bytes = capture is null ? null : ReadActivity(snapshot, capture);
                    var own = self.Read();
                    var change = await CheckIntegrityAsync(token);
                    return (snapshot, bytes, own, change);
                }, token);
                var result = sample.snapshot;
                token.ThrowIfCancellationRequested();
                if (revision != selectionRevision) continue;
                var observed = folders.Drain();
                var now = DateTimeOffset.UtcNow;
                var bursts = fileRule.Evaluate(now, current.FileChangeThreshold, MonitoredFolders, observed);
                var changes = observed.DistinctBy(item => (item.Title, item.Evidence));
                var storedChanges = current.KeepFileNames
                    ? changes.Select(item => FileHistoryPrivacy.Minimize(item, true))
                    : changes.GroupBy(item => (item.Title, item.Severity)).Select(group => group.First().Severity == Severity.Information
                        ? group.First() with { Evidence = $"Cambios registrados en carpetas seleccionadas: {group.Count()}." }
                        : group.First());
                var files = storedChanges.Concat(bursts).ToArray();
                if (files.Length > 0) await Task.Run(() => store.Record(files, now), token);
                token.ThrowIfCancellationRequested();
                if (revision != selectionRevision) continue;
                latest = result;
                sampleError = false;
                Append(cpuSamples, result.Resources.Data.CpuPercent);
                Append(memorySamples, result.Resources.Data.MemoryPercent);
                Append(networkSamples, result.Resources.Data.NetworkBytesPerSecond / 1024);
                ProcessAdvancedSample(result, sample.bytes, sample.own);
                if (presentationActive) ApplySnapshot(result);
                var recentAlert = sample.change ?? result.NewAlerts.Concat(files).FirstOrDefault(item => item.Severity >= Severity.Review);
                if (recentAlert is not null)
                {
                    AlertSummary = "Actividad por revisar";
                    if (!AlertsMuted && result.Time >= nextNotification)
                    {
                        ShowAlert?.Invoke(recentAlert);
                        nextNotification = result.Time.AddMinutes(2);
                    }
                }
                if (files.Length > 0 || result.NewAlerts.Count > 0 || sample.change is not null)
                {
                    historyDirty = true;
                    if (presentationActive && HistoryVisible && historyOffset == 0) await ReloadHistoryAsync();
                }
                Status = "Monitorización activa";
                if (presentationActive) UpdateDiagnostics();
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
            catch (Exception error)
            {
                sampleError = true;
                Status = "Monitorización incompleta";
                if (presentationActive) UpdateDiagnostics();
                SensorSummary = $"No se pudo actualizar la muestra. {DescribeError(error)}";
                ReportFault(FaultArea.Sampling, error);
            }

            try { await Task.Delay(TimeSpan.FromSeconds(settings.IntervalSeconds), token); }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
        }
    }

    private void ApplySnapshot(Snapshot snapshot)
    {
        LastSample = snapshot.Time.ToLocalTime().ToString("HH:mm:ss");
        ProcessCount = snapshot.Processes.State is SensorState.Available or SensorState.Partial ? snapshot.Processes.Data.Count.ToString("N0") : "—";
        ConnectionCount = snapshot.Network.State is SensorState.Available or SensorState.Partial ? snapshot.Network.Data.Count.ToString("N0") : "—";
        var counters = snapshot.Resources.Data;
        Cpu = FormatPercent(counters.CpuPercent);
        Memory = FormatPercent(counters.MemoryPercent);
        Network = counters.NetworkBytesPerSecond is double rate ? $"{rate / 1024:N1} KiB/s" : "—";
        if (activeSection is "Panel principal" or "Rendimiento")
        {
            CpuTrend = cpuSamples.ToArray();
            MemoryTrend = memorySamples.ToArray();
            NetworkTrend = networkSamples.ToArray();
            NetworkTrendMax = Math.Max(1, Math.Ceiling(networkSamples.Count == 0 ? 0 : networkSamples.Max() ?? 0));
        }
        SensorSummary = string.Join("  ·  ", Present("Procesos", snapshot.Processes), Present("Red", snapshot.Network),
            Present("Rendimiento", snapshot.Resources));
        if (AlertSummary == "Esperando la primera muestra.") AlertSummary = "Sin alertas detectadas por los sensores activos";
        if (activeSection == "Procesos") ApplyProcessFilter();
        if (activeSection == "Conexiones de red") ApplyNetworkFilter();
        if (WatchingView && !Watched.SequenceEqual(snapshot.Watched))
        {
            string? watchedPath = SelectedWatched?.Executable;
            Watched = snapshot.Watched;
            SelectedWatched = watchedPath is null ? null : Watched.FirstOrDefault(item => item.Executable == watchedPath);
        }
        UpdateAdvancedPresentation();
    }

    public void SetPresentationSection(string? section)
    {
        activeSection = section;
        if (presentationActive) SetPresentationActive(true);
        if (section == "Diagnóstico de sensores") RefreshDiagnosticsOnEntry();
    }

    public void SetPresentationActive(bool active)
    {
        presentationActive = active;
        if (!active || disposed || lifetime.IsCancellationRequested) return;
        if (latest is { } snapshot) ApplySnapshot(snapshot);
        if (activeSection == "Monitor de archivos") LiveFileEvents = auditBuffer.Reverse().ToArray();
        if (WatchingView) UpdateSelectedAppReads();
        UpdateDiagnostics();
        if (HistoryVisible && historyDirty && historyOffset == 0) _ = RunAsync(ReloadHistoryAsync);
    }

    private static void Append(Queue<double?> queue, double? value)
    {
        if (queue.Count >= 45) queue.Dequeue();
        queue.Enqueue(value);
    }

    private static string FormatPercent(double? value) => value is double number ? $"{number:N1} %" : "—";
    private static string Present<T>(string name, SensorResult<T> result) => result.State switch
    {
        SensorState.Available => $"{name}: disponible",
        SensorState.Partial => $"{name}: cobertura parcial. {result.Detail}",
        SensorState.PermissionDenied => $"{name}: permisos insuficientes. {result.Detail}",
        SensorState.Error => $"{name}: error de funcionamiento. {result.Detail}",
        _ => $"{name}: sensor no disponible. {result.Detail}"
    };

    private void ApplyProcessFilter()
    {
        var selection = SelectedProcess;
        ProcessRows = latest?.Processes.Data.Where(item => ObservationFilters.Matches(ProcessFilter, item.Name,
            item.Executable, item.Pid.ToString())).ToArray() ?? [];
        if (selection?.StartedUtc is not null)
            SelectedProcess = ProcessRows.FirstOrDefault(item => item.Pid == selection.Pid && item.StartedUtc == selection.StartedUtc);
    }

    private void ApplyNetworkFilter() => ConnectionRows = latest?.Network.Data.Where(item =>
        ObservationFilters.Matches(NetworkFilter, item.Application, item.Pid.ToString(), item.LocalEndpoint,
            item.RemoteEndpoint, item.Protocol, item.State)).ToArray() ?? [];

    [RelayCommand]
    private Task InspectProcessAsync() => RunAsync(async () =>
    {
        if (SelectedProcess?.Executable is not { } path) { Feedback = "Selecciona un proceso con ruta accesible."; return; }
        ProcessDetails = await Task.Run(async () =>
        {
            EnsureFixedFile(path);
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 64 * 1024, FileOptions.Asynchronous);
            var digest = Convert.ToHexString(await SHA256.HashDataAsync(file, lifetime.Token));
            file.Position = 0;
            string signature = OfflineSignature.Describe(file);
            var info = FileVersionInfo.GetVersionInfo(path);
            return $"{path}\nEmpresa declarada: {info.CompanyName ?? "sin información"}\nSHA-256: {digest}\n{signature}";
        }, lifetime.Token);
    });

    [RelayCommand]
    private void OpenLocation()
    {
        try
        {
            if (SelectedProcess?.Executable is not { } path) { Feedback = "Selecciona un proceso con ruta accesible."; return; }
            EnsureLocalPath(path);
            using var process = Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
        }
        catch (Exception error) { Feedback = DescribeError(error); }
    }

    [RelayCommand]
    private Task AddWatchAsync() => RunAsync(async () =>
    {
        var dialog = new OpenFileDialog { Filter = "Ejecutables (*.exe)|*.exe", CheckFileExists = true, Multiselect = false };
        if (dialog.ShowDialog() == true) await WatchAsync(dialog.FileName);
    });

    [RelayCommand]
    private Task WatchProcessAsync() => RunAsync(async () =>
    {
        if (SelectedProcess?.Executable is { } path) await WatchAsync(path);
        else Feedback = "Selecciona un proceso con ruta accesible.";
    });

    [RelayCommand]
    private Task SetThresholdAsync() => RunAsync(async () =>
    {
        if (SelectedWatched is { } selected) await WatchAsync(selected.Executable);
        else Feedback = "Selecciona una aplicación vigilada.";
    });

    private async Task WatchAsync(string path)
    {
        EnsureLocalPath(path);
        if (!double.TryParse(CpuThreshold, out var threshold) || !double.IsFinite(threshold) || threshold is < 1 or > 100)
        {
            Feedback = "Introduce un umbral de CPU entre 1 y 100.";
            return;
        }
        await Task.Run(() => store.Watch(path, threshold), lifetime.Token);
        await LoadWatchedAsync();
        ConfigureLiveSysmon();
        await ConfigureEtwAsync();
        Feedback = $"Aplicación guardada: {Path.GetFileName(path)}.";
    }

    [RelayCommand]
    private Task RemoveWatchAsync() => RunAsync(async () =>
    {
        if (SelectedWatched is not { } selected) { Feedback = "Selecciona una aplicación vigilada."; return; }
        await Task.Run(() => store.RemoveWatched(selected.Executable), lifetime.Token);
        appHistory.Remove(selected.Executable);
        await LoadWatchedAsync();
        ConfigureLiveSysmon();
        await ConfigureEtwAsync();
    });

    private async Task LoadWatchedAsync()
    {
        var saved = await Task.Run(store.GetWatched, lifetime.Token);
        selectionRevision++;
        var current = Watched.ToDictionary(item => item.Executable, StringComparer.OrdinalIgnoreCase);
        Watched = saved.Select(item => current.TryGetValue(item.Executable, out var existing)
            ? existing with { Threshold = item.CpuThreshold }
            : new ApplicationActivity(Path.GetFileName(item.Executable), item.Executable,
                item.CpuThreshold, null, null, item.PeakMemory / 1048576d, "")).ToArray();
    }

    [RelayCommand]
    private Task AddFolderAsync() => RunAsync(async () =>
    {
        var dialog = new OpenFolderDialog { Title = "Selecciona una carpeta propia para observar cambios" };
        if (dialog.ShowDialog() != true) return;
        var path = Path.TrimEndingDirectorySeparator(dialog.FolderName);
        ValidateFolderScope(path);
        if (MonitoredFolders.Count >= 8) throw new InvalidOperationException("Se alcanzó el límite de ocho carpetas.");
        await Task.Run(() => store.AddFolder(path), lifetime.Token);
        await ReloadFoldersAsync();
    });

    [RelayCommand]
    private Task RemoveFolderAsync() => RunAsync(async () =>
    {
        if (SelectedFolder is not { } path) { Feedback = "Selecciona una carpeta de la lista."; return; }
        await Task.Run(() => store.RemoveFolder(path), lifetime.Token);
        await ReloadFoldersAsync();
    });

    private async Task ReloadFoldersAsync()
    {
        MonitoredFolders = await Task.Run(store.GetFolders, lifetime.Token);
        FileReads = [];
        AuditStatus = "El ámbito cambió. Consulta de nuevo el registro de Windows.";
        await LoadAuditScopeAsync();
        if (IsMonitoring) FolderStatus = folders.Configure(MonitoredFolders);
    }

    private TimelineQuery CurrentQuery(int limit = PageSize) => new(HistoryFilter,
        SeverityFilter == "Todas" ? null : (Severity)(Array.IndexOf(Severities.ToArray(), SeverityFilter) - 1),
        HistoryFrom is DateTime date ? new DateTimeOffset(DateTime.SpecifyKind(date, DateTimeKind.Local)).ToUniversalTime() : null,
        Offset: limit == PageSize ? historyOffset : 0, Limit: limit);

    private async Task ReloadHistoryAsync()
    {
        var request = ++historyRequest;
        var query = CurrentQuery();
        var result = await Task.Run(() => (Page: store.Query(query), Recent: store.Query(new TimelineQuery(Limit: 5)),
            Unreviewed: store.CountUnreviewed()), lifetime.Token);
        if (request != historyRequest || lifetime.IsCancellationRequested) return;
        historyDirty = false;
        History = result.Page;
        RecentHistory = result.Recent;
        AlertSummary = result.Unreviewed == 0 ? "Sin alertas pendientes de revisión" : $"Actividad por revisar · {result.Unreviewed}";
        HistoryPage = $"Página {query.Offset / PageSize + 1} · {History.Count} registros";
    }

    [RelayCommand]
    private Task SearchHistoryAsync() => RunAsync(async () => { historyOffset = 0; await ReloadHistoryAsync(); });

    [RelayCommand]
    private Task PreviousPageAsync() => RunAsync(async () => { historyOffset = Math.Max(0, historyOffset - PageSize); await ReloadHistoryAsync(); });

    [RelayCommand]
    private Task NextPageAsync() => RunAsync(async () =>
    {
        if (History.Count < PageSize) return;
        historyOffset += PageSize;
        await ReloadHistoryAsync();
        if (History.Count == 0) { historyOffset -= PageSize; await ReloadHistoryAsync(); }
    });

    [RelayCommand]
    private Task ReviewAlertAsync() => RunAsync(async () =>
    {
        if (SelectedEvent is not { } entry) { Feedback = "Selecciona un registro."; return; }
        await Task.Run(() => store.MarkReviewed(entry.Id), lifetime.Token);
        await ReloadHistoryAsync();
    });

    [RelayCommand]
    private Task DeleteHistoryAsync() => RunAsync(async () =>
    {
        if (MessageBox.Show("¿Eliminar todos los registros del historial local?", "Eliminar historial",
            MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        await Task.Run(store.ClearHistory, lifetime.Token);
        historyOffset = 0;
        AlertSummary = "Esperando la primera muestra.";
        await ReloadHistoryAsync();
    });

    [RelayCommand]
    private Task ExportHistoryAsync() => RunAsync(async () =>
    {
        var dialog = new SaveFileDialog { Filter = "Archivo JSON (*.json)|*.json|CSV (*.csv)|*.csv", FileName = "Guardian-historial" };
        if (dialog.ShowDialog() != true) return;
        string extension = dialog.FilterIndex == 1 ? ".json" : ".csv";
        string path = dialog.FileName;
        ValidateExportPath(path, extension);
        var query = CurrentQuery(50_000);
        var token = lifetime.Token;
        await Task.Run(async () =>
        {
            var entries = store.Query(query);
            await AtomicExport.WriteAsync(path, async (output, cancellationToken) =>
            {
                if (extension == ".json")
                {
                    await JsonSerializer.SerializeAsync(output, entries, cancellationToken: cancellationToken);
                    return;
                }

                await using var writer = new StreamWriter(output, leaveOpen: true);
                await writer.WriteLineAsync("fecha_utc,fuente,aplicacion,titulo,gravedad,evidencia,revisado");
                foreach (var entry in entries)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    await writer.WriteLineAsync(string.Join(",", Csv(entry.ObservedUtc.ToString("O")), Csv(entry.Source),
                        Csv(entry.Application), Csv(entry.Title), Csv(entry.Severity.ToString()), Csv(entry.Evidence), Csv(entry.Reviewed.ToString())));
                }
            }, token);
        }, token);
        Feedback = "Historial exportado.";
    });

    private static string Csv(string value)
    {
        // Spreadsheet programs can evaluate cell contents as formulas.
        if (value.Length > 0 && (char.IsWhiteSpace(value[0]) || "=+-@".Contains(value[0]))) value = "'" + value;
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }

    [RelayCommand]
    private Task ReadRemoteAsync() => RunAsync(async () =>
    {
        var result = await Task.Run(() => eventSources.ReadRemote(lifetime.Token), lifetime.Token);
        RemoteEvents = result.Data;
        RemoteStatus = Present("Registro de seguridad", result) + (result.State == SensorState.Available ? ". " + result.Detail : "");
    });

    [RelayCommand]
    private Task ReadDefenderAsync() => RunAsync(async () =>
    {
        var result = await Task.Run(() => eventSources.ReadDefender(lifetime.Token), lifetime.Token);
        DefenderEvents = result.Data;
        defenderHealth = SensorHealth.FromResult(result, active: false);
        UpdateDiagnostics();
        DefenderStatus = Present("Registro de Defender", result) + (result.State == SensorState.Available ? ". " + result.Detail : "");
    });

    [RelayCommand]
    private Task ReadStartupAsync() => RunAsync(async () =>
    {
        var result = await Task.Run(inventory.ReadStartup, lifetime.Token);
        StartupItems = result.Data;
        StartupStatus = Present("Inicio automático", result);
    });

    [RelayCommand]
    private Task ReadFirewallAsync() => RunAsync(LoadFirewallAsync);

    private async Task LoadFirewallAsync()
    {
        var result = await Task.Run(inventory.ReadFirewall, lifetime.Token);
        FirewallProfiles = result.Data;
        firewallHealth = SensorHealth.FromResult(result, active: false);
        UpdateDiagnostics();
        FirewallSummary = FirewallProfiles.Count > 0
            ? string.Join(" · ", FirewallProfiles.Select(profile => $"{profile.Name}: {(profile.Enabled ? "activo" : "desactivado")}"))
            : Present("Firewall", result);
    }

    [RelayCommand]
    private Task ReadAntivirusAsync() => RunAsync(LoadAntivirusAsync);

    private async Task LoadAntivirusAsync()
    {
        var result = await Task.Run(AntivirusHealth.Read, lifetime.Token);
        antivirusHealth = SensorHealth.FromResult(result, active: false);
        if (result.State is SensorState.Available or SensorState.Partial)
            antivirusHealth = antivirusHealth with { Detail = result.Data };
        UpdateDiagnostics();
        AntivirusSummary = result.State == SensorState.Unavailable ? $"{result.Data}. {result.Detail}" : result.Data;
    }

    [RelayCommand]
    private void OpenPrivacy(string device)
    {
        try { PrivacySettings.Open(device); }
        catch (Exception error) { Feedback = DescribeError(error); }
    }

    [RelayCommand]
    private void OpenWindowsSecurity()
    {
        try { using var process = Process.Start(new ProcessStartInfo("windowsdefender:") { UseShellExecute = true }); }
        catch (Exception error) { Feedback = DescribeError(error); }
    }

    [RelayCommand]
    private Task SaveSettingsAsync() => RunAsync(async () =>
    {
        if (!int.TryParse(Interval, out int seconds) || seconds is < 2 or > 60 ||
            !int.TryParse(Retention, out int days) || days is < 1 or > 365 ||
            !int.TryParse(EventLimit, out int entries) || entries is < 100 or > 50_000 ||
            !int.TryParse(FileThreshold, out int limit) || limit is < 10 or > 256 ||
            !int.TryParse(HistoryMiB, out int size) || size is < 1 or > 256)
        {
            Feedback = "Usa intervalos de 2–60 s, retención de 1–365 días, límites de 100–50 000 registros, un umbral de 10–256 rutas y una cuota de 1–256 MiB.";
            return;
        }

        if (setupWorking || closing) return;
        var updated = settings with
        {
            LightTheme = LightTheme, ReduceMotion = ReduceMotion, IntervalSeconds = seconds, RetentionDays = days,
            EventLimit = entries, StartMonitoring = IsMonitoring, FileChangeThreshold = limit, KeepFileNames = KeepFileNames,
            WindowBackdrop = SystemBackdrop, EnableEtw = UseEtw, EnableSysmon = UseSysmon, HistoryMiB = size,
            OmitApplicationNames = OmitApplicationNames
        };
        await Task.Run(() => store.SaveSettings(updated), lifetime.Token);
        bool restartSysmon = settings.EnableSysmon != updated.EnableSysmon;
        bool restartEtw = settings.EnableEtw != updated.EnableEtw;
        settings = updated;
        if (restartEtw) await ConfigureEtwAsync();
        if (restartSysmon) ConfigureLiveSysmon();
        Feedback = "Configuración guardada.";
        await ReloadHistoryAsync();
    });

    [RelayCommand]
    private void ApplyProfile(string seconds) => Interval = seconds;

    [RelayCommand]
    private void JumpToHistory() => OpenHistory();

    public void OpenHistory() => ViewHistory?.Invoke();

    private async Task RunAsync(Func<Task> action)
    {
        Feedback = "";
        try { await action(); }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        catch (Exception error) { Feedback = DescribeError(error); ReportFault(FaultArea.Operation, error); }
    }

    private static string DescribeError(Exception error) => error switch
    {
        UnauthorizedAccessException => "Windows denegó el acceso.",
        System.Runtime.InteropServices.COMException { HResult: unchecked((int)0x80070005) }
            => "Windows denegó el cambio. El firewall exige permisos administrativos o está administrado por una política.",
        InvalidDataException => error.Message,
        IOException => "Hubo un error al acceder al archivo o dispositivo.",
        ArgumentException or InvalidOperationException => error.Message,
        Win32Exception win32 => $"Windows devolvió el código {win32.NativeErrorCode}.",
        _ => $"La operación falló ({error.GetType().Name})."
    };

    private static void EnsureLocalPath(string path)
    {
        string? root = Path.GetPathRoot(path);
        if (!Path.IsPathFullyQualified(path) || root is null || root.Length != 3 || root[1] != ':' ||
            new DriveInfo(root).DriveType is not (DriveType.Fixed or DriveType.Removable))
            throw new ArgumentException("Selecciona una ruta de una unidad local.");
    }

    public async Task ShutdownAsync()
    {
        closing = true;
        if (ChangeAppRuleCommand.ExecutionTask is { } firewallChange) await firewallChange;
        lifetime.Cancel();
        try { await StopSamplingAsync(); }
        finally
        {
            await Task.WhenAll(new[] { ScanYaraCommand.ExecutionTask, ExportHistoryCommand.ExecutionTask,
                ExportApplicationReportCommand.ExecutionTask, SaveSettingsCommand.ExecutionTask,
                RunSyntheticTestsCommand.ExecutionTask, ExportDiagnosticsCommand.ExecutionTask,
                BackupDatabaseCommand.ExecutionTask, CompactDatabaseCommand.ExecutionTask }.OfType<Task>());
        }
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        lifetime.Cancel();
        sampling?.Cancel();
        sampling?.Dispose();
        lifetime.Dispose();
    }
}
