using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Security;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Guardian.Core;
using Guardian.Windows;
using Microsoft.Win32;

namespace Guardian.UI;

public sealed record OptimizerMetric(string Label, string Value, string Source);
public sealed record DuplicateRow(string Path, long Bytes, string Sha256);

public sealed partial class OptimizerViewModel(string dataPath) : ObservableObject
{
    private readonly OptimizerFiles cleanup = new(dataPath);
    private readonly OptimizerJournal journal = new(Path.Combine(dataPath, "optimizer"));
    private readonly OptimizerApplications applications = new();
    private readonly Queue<OptimizerSample> samples = new();
    private readonly List<OptimizerProcess> closePlan = [];
    private readonly CancellationTokenSource lifetime = new();
    private readonly System.Windows.Threading.DispatcherTimer timer = new();
    private readonly System.Windows.Threading.DispatcherTimer idleRelease = new() { Interval = TimeSpan.FromSeconds(8) };
    private OptimizerSensors? sensors;
    private Task sampling = Task.CompletedTask;
    private Task operation = Task.CompletedTask;
    private bool active, stopping, opened;
    private int generation, sampleCount;
    private string section = "OptimizerOverview";
    private long lastHardwareRead;
    private StorageScan? scan;
    private StartupChange? pendingStartup;
    private CleanupCandidate? pendingFile;
    private CancellationTokenSource? work;
    private long lastProcessRead;
    private long lastDriveRead;

    [ObservableProperty] private bool busy;
    [ObservableProperty] private string status = "Las mediciones se cargan al abrir Optimización.";
    [ObservableProperty] private IReadOnlyList<OptimizerMetric> metrics = [];
    [ObservableProperty] private IReadOnlyList<OptimizerCoreReading> processors = [];
    private IReadOnlyList<OptimizerProcess> allProcesses = [];
    [ObservableProperty] private string processFilter = "";
    [ObservableProperty] private IReadOnlyList<OptimizerProcess> processRows = [];
    [ObservableProperty] private IReadOnlyList<OptimizerProcess> workloadRows = [];
    [ObservableProperty] private OptimizerProcess? selectedProcess;
    [ObservableProperty] private IReadOnlyList<OptimizerDrive> drives = [];
    [ObservableProperty] private IReadOnlyList<OptimizationFinding> findings = [];
    [ObservableProperty] private double? cpuUsage;
    [ObservableProperty] private double? ramUsage;
    [ObservableProperty] private string profileSummary = "Esperando las mediciones locales.";
    [ObservableProperty] private IReadOnlyList<double?> cpuTrend = [];
    [ObservableProperty] private IReadOnlyList<double?> ramTrend = [];
    [ObservableProperty] private IReadOnlyList<double?> gpuTrend = [];
    [ObservableProperty] private IReadOnlyList<double?> diskTrend = [];
    [ObservableProperty] private bool verifyDuplicates;
    [ObservableProperty] private string storageRoot = "";
    [ObservableProperty] private string storageInput = "";
    [ObservableProperty] private string storageFilter = "";
    [ObservableProperty] private IReadOnlyList<StorageItem> largeFiles = [];
    [ObservableProperty] private IReadOnlyList<StorageGroup> folderRows = [];
    [ObservableProperty] private IReadOnlyList<StorageGroup> categoryRows = [];
    [ObservableProperty] private IReadOnlyList<DuplicateRow> duplicateRows = [];
    [ObservableProperty] private StorageItem? selectedFile;
    [ObservableProperty] private DuplicateRow? selectedDuplicate;
    [ObservableProperty] private IReadOnlyList<CleanupCandidate> cleanupRows = [];
    [ObservableProperty] private IReadOnlyList<CleanupRecommendation> cleanupRecommendations = [];
    [ObservableProperty] private CleanupRecommendation? selectedRecommendation;
    [ObservableProperty] private IReadOnlyList<OptimizerDisk> diskRows = [];
    [ObservableProperty] private CleanupCandidate? selectedCleanup;
    [ObservableProperty] private IReadOnlyList<OptimizerStartup> startupRows = [];
    [ObservableProperty] private OptimizerStartup? selectedStartup;
    [ObservableProperty] private string startupSignature = "";
    [ObservableProperty] private IReadOnlyList<InstalledOptimizerApp> installedRows = [];
    [ObservableProperty] private IReadOnlyList<OptimizerHardwareReading> hardwareRows = [];
    [ObservableProperty] private IReadOnlyList<OptimizationRecord> history = [];
    [ObservableProperty] private OptimizationRecord? selectedRecord;
    [ObservableProperty] private string report = "";
    [ObservableProperty] private string planned = "Ninguna acción seleccionada.";
    [ObservableProperty] private string profile = "Normal";
    [ObservableProperty] private string? gamingTarget;
    [ObservableProperty] private string? productivityTarget;

    public bool ClosingApplication { get; private set; }
    public Func<bool>? VaultOperationActive { private get; set; }

    public bool QuietPresentation => Profile != "Normal";

    public void SetPresentation(bool value)
    {
        if (stopping || value == active) return;
        active = value;
        generation++;
        if (!active)
        {
            timer.Stop();
            idleRelease.Start();
            return;
        }

        if (!opened)
        {
            opened = true;
            timer.Tick += Tick;
            idleRelease.Tick += ReleaseOnIdle;
            RefreshHistoryCommand.Execute(null);
        }
        idleRelease.Stop();
        timer.Interval = Interval;
        timer.Start();
        StartSample();
    }

    public void SetSection(string value)
    {
        if (section == value) return;
        section = value;
        timer.Interval = Interval;
    }

    private TimeSpan Interval => TimeSpan.FromSeconds(QuietPresentation ? 10 :
        section is "OptimizerOverview" or "OptimizerMemory" or "OptimizerHardware" ? 3 : 6);

    private void Tick(object? sender, EventArgs e) => StartSample();

    private void StartSample()
    {
        if (active && !Busy && sampling.IsCompleted) sampling = SampleAsync(generation);
    }

    private async Task SampleAsync(int version)
    {
        try
        {
            bool processDue = lastProcessRead == 0 ||
                Stopwatch.GetElapsedTime(lastProcessRead).TotalSeconds >= (QuietPresentation ? 20 : 8);
            bool driveDue = lastDriveRead == 0 || Stopwatch.GetElapsedTime(lastDriveRead).TotalSeconds >= 45;
            var token = lifetime.Token;
            bool hardwareVisible = section == "OptimizerHardware";
            var result = await Task.Run(() =>
            {
                var reading = (sensors ??= new OptimizerSensors()).Read(token, hardwareVisible);
                return (reading, processes: processDue ? applications.ReadProcesses(token) : null,
                    drives: driveDue ? OptimizerSensors.ReadDrives() : null);
            }, token);
            if (stopping || generation != version) return;
            if (result.drives is not null)
            {
                Drives = result.drives;
                lastDriveRead = Stopwatch.GetTimestamp();
            }
            if (result.processes is not null)
            {
                allProcesses = result.processes;
                FilterProcesses();
                UpdateWorkloads();
                lastProcessRead = Stopwatch.GetTimestamp();
            }
            sampleCount++;
            if (sampleCount == 1 && Status.StartsWith("Las mediciones", StringComparison.Ordinal))
                Status = "Medición local. Los contadores de tasa necesitan dos muestras.";
            Apply(result.reading, hardwareVisible);
        }
        catch (OperationCanceledException) { }
        catch (Exception error) when (Expected(error)) { Status = $"No se pudo leer la muestra ({error.GetType().Name})."; }
    }

    private async void ReleaseOnIdle(object? sender, EventArgs e)
    {
        idleRelease.Stop();
        int version = generation;
        await sampling;
        await operation;
        if (version != generation || active) return;
        sensors?.Dispose();
        sensors = null;
    }

    public async Task ShutdownAsync()
    {
        stopping = true;
        SetPresentation(false);
        timer.Stop();
        timer.Tick -= Tick;
        idleRelease.Stop();
        idleRelease.Tick -= ReleaseOnIdle;
        await lifetime.CancelAsync();
        await sampling;
        await operation;
        sensors?.Dispose();
        lifetime.Dispose();
    }

    private void Apply(OptimizerReading reading, bool hardwareDetail = true)
    {
        var m = reading.Sample;
        samples.Enqueue(m);
        if (samples.Count > 120) samples.Dequeue();
        CpuUsage = m.Cpu;
        RamUsage = m.RamPercent;
        ProfileSummary = $"CPU {Percent(m.Cpu)} · RAM disponible {Bytes(m.RamAvailable)} · GPU {Percent(m.Gpu)} · " +
            $"VRAM dedicada {Bytes(m.DedicatedGpuMemory)} · Disco {Rate(m.DiskRead)} lectura / {Rate(m.DiskWrite)} escritura";
        if (section == "OptimizerOverview")
        {
            CpuTrend = samples.Select(x => x.Cpu).ToArray();
            RamTrend = samples.Select(x => x.RamPercent).ToArray();
        }
        if (hardwareDetail)
        {
            GpuTrend = samples.Select(x => x.Gpu).ToArray();
            DiskTrend = samples.Select(x => x.DiskActive).ToArray();
            Processors = reading.LogicalProcessors;
            DiskRows = m.Disks;
        }
        Metrics =
        [
            new("CPU total", Percent(m.Cpu), "PDH · Processor Information / GetSystemTimes"),
            new("RAM usada / disponible", m.RamTotal >= m.RamAvailable && m.RamAvailable is not null
                ? $"{Bytes(m.RamTotal - m.RamAvailable)} / {Bytes(m.RamAvailable)}" : "No disponible", "GetPerformanceInfo"),
            new("Memoria comprometida / límite", $"{Bytes(m.Committed)} / {Bytes(m.CommitLimit)}", "GetPerformanceInfo"),
            new("Caché del sistema", Bytes(m.SystemCache), "GetPerformanceInfo · caché residente, distinta del compromiso"),
            new("Archivo de paginación usado / capacidad", $"{Bytes(m.PageFileUsed)} / {Bytes(m.PageFileCapacity)}", "EnumPageFiles"),
            new("Operaciones de paginación", $"{Number(m.PageReads, " lect/s")} / {Number(m.PageWrites, " escrit/s")}", "PDH · Memory"),
            new("Discos · lectura / escritura", $"{Rate(m.DiskRead)} / {Rate(m.DiskWrite)}", "PDH · PhysicalDisk, agregado"),
            new("Discos · actividad / latencia media", $"{Percent(m.DiskActive)} / {Number(m.DiskLatencyMs, " ms")}", "PDH · PhysicalDisk, agregado"),
            new("Red local · tráfico total", Rate(m.Network), "Contadores IP, sin bucle local"),
            new("GPU · motor de mayor actividad", Percent(m.Gpu), "PDH · GPU Engine; puede faltar sin WDDM"),
            new("VRAM dedicada usada / capacidad", $"{Bytes(m.DedicatedGpuMemory)} / {Bytes(reading.VramCapacity)}", "PDH y DXGI · adaptadores locales"),
            new("Tiempo de actividad de Windows", m.Uptime.ToString(@"d\.hh\:mm\:ss", CultureInfo.CurrentCulture),
                "GetTickCount64"),
            new("Procesos visibles", allProcesses.Count.ToString(CultureInfo.CurrentCulture), "Windows · inventario local"),
            new("Procesadores lógicos", Processors.Count == 0 ? "No disponible" : Processors.Count.ToString(CultureInfo.CurrentCulture), "PDH · Processor Information")
        ];
        UpdateDiagnosis();
    }

    private void UpdateDiagnosis()
    {
        var loads = allProcesses.Select(p => new OptimizerProcessLoad(p.Name, p.Pid, p.SustainedCpu,
            p.PrivateBytes, p.GrowthMiB, p.HasWindow)).ToArray();
        var temps = lastHardwareRead != 0 && Stopwatch.GetElapsedTime(lastHardwareRead).TotalSeconds < 60
            ? HardwareRows.Select(row => row.Temperature).OfType<OptimizerTemperature>().ToArray() : [];
        Findings = OptimizationDiagnosis.Analyze(samples.ToArray(), Drives, loads, temps);
    }

    private static string Number(double? value, string unit) => value.HasValue ? $"{value.Value:N1}{unit}" : "No disponible";
    private static string Percent(double? value) => Number(value, " %");
    private static string Rate(double? value) => Number(value / (1024 * 1024), " MiB/s");
    private static string Bytes(ulong? value) => Number(value / (1024d * 1024), " MiB");
    private static string Bytes(long value) => value >= 0 ? Bytes((ulong)value) : "No disponible";

    private async Task RunAsync(Func<CancellationToken, Task> action)
    {
        if (Busy || stopping) return;
        Busy = true;
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        work = linked;
        operation = ExecuteAsync(action, linked.Token);
        try { await operation; }
        finally
        {
            work = null;
            Busy = false;
        }
    }

    private async Task ExecuteAsync(Func<CancellationToken, Task> action, CancellationToken token)
    {
        try
        {
            await sampling;
            token.ThrowIfCancellationRequested();
            await action(token);
        }
        catch (OperationCanceledException) { Status = "Operación cancelada."; }
        catch (Exception error) when (Expected(error))
        {
            Status = error is UnauthorizedAccessException or SecurityException
                ? "Windows no concedió el acceso con los permisos actuales."
                : $"Operación incompleta ({error.GetType().Name}). {error.Message}";
        }
    }

    private static bool Expected(Exception error) => error is IOException or UnauthorizedAccessException or
        SecurityException or Win32Exception or InvalidOperationException or ArgumentException or JsonException or
        CryptographicException;

    [RelayCommand] private void Cancel() => work?.Cancel();

    [RelayCommand]
    private async Task ScanStorageAsync()
    {
        if (Busy) return;
        var dialog = new OpenFolderDialog { Title = "Selecciona una carpeta propia para analizar" };
        if (dialog.ShowDialog() != true) return;
        await ScanFolderAsync(dialog.FolderName);
    }

    [RelayCommand]
    private Task ScanEnteredFolderAsync()
    {
        string path = StorageInput.Trim().Trim('"');
        if (path.Length == 0 || !Path.IsPathFullyQualified(path))
        {
            Status = "Escribe la ruta local y completa de una carpeta propia.";
            return Task.CompletedTask;
        }
        return ScanFolderAsync(path);
    }

    private Task ScanFolderAsync(string path) => RunAsync(async token =>
    {
        string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        bool verify = VerifyDuplicates;
        if (Path.GetPathRoot(root) == root)
            throw new ArgumentException("Selecciona una carpeta propia en lugar de la unidad completa.");
        Status = "Analizando la carpeta seleccionada.";
        scan = await Task.Run(() => StorageExplorer.ScanAsync(root, verify, OptimizerFiles.HashAsync, token,
            openDirectory: OptimizerFiles.OpenDirectory), token);
        StorageRoot = root;
        StorageInput = root;
        FolderRows = scan.Folders;
        CategoryRows = scan.Categories;
        FilterStorage();
        Status = $"Examinadas {scan.Examined:N0} entradas. Omitidas {scan.Skipped:N0}." +
            $" Actualizado a las {DateTime.Now:T}." +
            (scan.Limited ? " Se alcanzó un límite de exploración o cálculo." : "");
    });

    partial void OnStorageFilterChanged(string value) => FilterStorage();
    partial void OnSelectedFileChanged(StorageItem? value)
    {
        if (value is not null) SelectedDuplicate = null;
    }
    partial void OnSelectedDuplicateChanged(DuplicateRow? value)
    {
        if (value is not null) SelectedFile = null;
    }

    private void FilterStorage()
    {
        if (scan is null) return;
        LargeFiles = scan.LargeFiles.Where(x => x.Path.Contains(StorageFilter, StringComparison.OrdinalIgnoreCase)).ToArray();
        DuplicateRows = scan.Duplicates.SelectMany(g => g.Paths.Select(path => new DuplicateRow(path, g.Bytes, g.Sha256)))
            .Where(x => x.Path.Contains(StorageFilter, StringComparison.OrdinalIgnoreCase)).Take(1_000).ToArray();
    }

    [RelayCommand]
    private void OpenStorageLocation()
    {
        string? path = SelectedDuplicate?.Path ?? SelectedFile?.Path;
        if (path is null) return;
        try
        {
            string directory = Path.GetDirectoryName(path)!;
            LocalPathGuard.ValidateExisting(directory);
            Process.Start(new ProcessStartInfo(directory) { UseShellExecute = true })?.Dispose();
        }
        catch (Exception error) when (Expected(error)) { Status = "No se pudo abrir la ubicación."; }
    }

    [RelayCommand]
    private Task RefreshCleanupAsync() => RunAsync(async token =>
    {
        CleanupRows = await Task.Run(() => cleanup.Inspect(token), token);
        Status = $"{CleanupRows.Count} temporales propios incluidos en la vista previa.";
    });

    [RelayCommand]
    private Task PreviewWindowsCleanupAsync() => RunAsync(async token =>
    {
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        CleanupRecommendations = await Task.Run(() => OptimizerCleanupPreview.Read(local, DateTime.UtcNow, token), token);
        SelectedRecommendation = CleanupRecommendations.FirstOrDefault();
        Status = "Vista previa de Windows actualizada. Los tamaños son estimaciones de los candidatos visibles.";
    });

    [RelayCommand]
    private void ReviewWindowsCleanup()
    {
        if (Busy || SelectedRecommendation is not { Bytes: > 0 } row) return;
        if (!Confirm($"{row.Category} · {Bytes(row.Bytes.Value)} visibles{Environment.NewLine}{row.Location}" +
            $"{Environment.NewLine}{Environment.NewLine}{row.Risk}{Environment.NewLine}" +
            "Abre Windows para revisar sus propias categorías y confirmar allí solo lo que quieras eliminar.",
            "Revisar limpieza de Windows")) return;
        OpenSettings("Cleanup");
    }

    [RelayCommand]
    private Task RefreshStartupAsync() => RunAsync(async token =>
    {
        StartupRows = await Task.Run(applications.ReadStartup, token);
        StartupSignature = "";
        Status = $"{StartupRows.Count} entradas de inicio visibles.";
    });

    [RelayCommand]
    private Task VerifyStartupSignatureAsync() => RunAsync(async token =>
    {
        var row = SelectedStartup;
        StartupSignature = row is null ? "Selecciona una entrada."
            : await Task.Run(() =>
            {
                if (OptimizerApplications.StartupExecutable(row.Command) is not { } path)
                    return "La entrada carece de una ruta de ejecutable comprobable.";
                using var scope = OptimizerFiles.OpenDirectory(Path.GetDirectoryName(path)!);
                LocalPathGuard.ValidateExisting(path);
                using var file = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                return Guardian.Processes.OfflineSignature.Describe(file);
            }, token);
    });

    [RelayCommand]
    private Task RefreshInstalledAsync() => RunAsync(async token =>
    {
        InstalledRows = await Task.Run(() => OptimizerApplications.ReadInstalled(token), token);
        Status = $"{InstalledRows.Count} aplicaciones informadas por el registro de desinstalación.";
    });

    [RelayCommand]
    private Task RefreshHardwareAsync() => RunAsync(async token =>
    {
        if (lastHardwareRead != 0 && Stopwatch.GetElapsedTime(lastHardwareRead).TotalSeconds < 20)
        {
            Status = "Consulta local de hardware reciente. Vuelve a consultar después de 20 segundos.";
            return;
        }
        HardwareRows = await OptimizerHardware.ReadAsync(token);
        lastHardwareRead = Stopwatch.GetTimestamp();
        UpdateDiagnosis();
        Status = HardwareRows.Count > 0 ? "Consulta local de hardware completada."
            : "Windows no expuso datos de hardware o agotó el tiempo de consulta.";
    });

    [RelayCommand]
    private Task RefreshHistoryAsync() => RunAsync(RefreshHistoryCoreAsync);

    private async Task RefreshHistoryCoreAsync(CancellationToken token)
    {
        var old = SelectedRecord?.Id;
        var (records, skipped) = await journal.ReadAsync(token);
        History = records;
        SelectedRecord = records.FirstOrDefault(r => r.Id == old);
        if (skipped > 0) Status = $"Windows no pudo leer {skipped} entradas del historial local.";
    }

    [RelayCommand]
    private void SelectProfile(string value)
    {
        if (value is not ("Normal" or "Gaming" or "IA y productividad")) return;
        Profile = value;
        timer.Interval = Interval;
        UpdateWorkloads();
    }

    [RelayCommand]
    private void ChooseTarget(string value)
    {
        var picker = new OpenFileDialog { Title = "Selecciona el ejecutable de una aplicación propia",
            Filter = "Ejecutables (*.exe)|*.exe" };
        if (picker.ShowDialog() != true) return;
        try { LocalPathGuard.ValidateExisting(picker.FileName); }
        catch (Exception error) when (Expected(error))
        {
            Status = "Selecciona un ejecutable en una ruta local sin redirecciones.";
            return;
        }
        if (value == "Gaming") GamingTarget = picker.FileName;
        else ProductivityTarget = picker.FileName;
        UpdateWorkloads();
        lastProcessRead = 0;
        StartSample();
    }

    partial void OnProcessFilterChanged(string value) => FilterProcesses();

    private void FilterProcesses()
    {
        var identity = SelectedProcess;
        ProcessRows = allProcesses.Where(p => p.Name.Contains(ProcessFilter, StringComparison.OrdinalIgnoreCase) ||
            p.Pid.ToString(CultureInfo.InvariantCulture).Contains(ProcessFilter, StringComparison.OrdinalIgnoreCase)).ToArray();
        SelectedProcess = identity is not null ? ProcessRows.FirstOrDefault(p =>
            p.Pid == identity.Pid && p.Started == identity.Started) : null;
    }

    private void UpdateWorkloads()
    {
        string? target = Profile == "Gaming" ? GamingTarget : ProductivityTarget;
        WorkloadRows = allProcesses.Where(p => (target is not null &&
            string.Equals(p.Path, target, StringComparison.OrdinalIgnoreCase)) ||
            (Profile != "Gaming" && p.Name.StartsWith("python", StringComparison.OrdinalIgnoreCase))).ToArray();
    }

    [RelayCommand]
    private void OpenSettings(string category)
    {
        string? uri = category switch
        {
            "Storage" => "ms-settings:storagesense",
            "Cleanup" => "ms-settings:storagerecommendations",
            "Startup" => "ms-settings:startupapps",
            "Apps" => "ms-settings:appsfeatures",
            "Game" => "ms-settings:gaming-gamemode",
            _ => null
        };
        if (uri is null) return;
        try { Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true })?.Dispose(); }
        catch (Exception error) when (Expected(error)) { Status = "Este entorno no abrió la página de Configuración."; }
    }
}
