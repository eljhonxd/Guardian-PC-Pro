using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Guardian.Core;
using Guardian.Privacy;
using Guardian.RemoteAccess;
using Guardian.ThreatDetection;
using Microsoft.Win32;

namespace Guardian.UI;

public sealed partial class MainViewModel
{
    [ObservableProperty] private IReadOnlyList<FileReadObservation> fileReads = [];
    [ObservableProperty] private IReadOnlyList<FileReadObservation> selectedApplicationReads = [];
    [ObservableProperty] private string auditStatus = "Consulta manual de la auditoría existente de Windows.";
    [ObservableProperty] private IReadOnlyList<ActiveRemoteSession> activeRemoteSessions = [];
    [ObservableProperty] private string sessionStatus = "Consulta las sesiones activas de Escritorio remoto.";
    [ObservableProperty] private IReadOnlyList<DevicePrivacyPolicy> privacyPolicies = [];
    [ObservableProperty] private string firewallExecutable = "";
    [ObservableProperty] private string appRuleStatus = "Selecciona un ejecutable para consultar su bloqueo saliente.";
    [ObservableProperty] private string yaraEngine = "";
    [ObservableProperty] private string yaraHash = "";
    [ObservableProperty] private string yaraRules = "";
    [ObservableProperty] private string yaraResult = "Motor YARA opcional. Usa una copia local de procedencia verificada.";
    [ObservableProperty] private bool keepFileNames;
    [ObservableProperty] private int windowBackdropIndex = 0;

    public IReadOnlyList<string> BackdropModes { get; } = ["Mica", "Acrylic", "Sólido"];
    public event Action? BackdropChanged;
    partial void OnWindowBackdropIndexChanged(int value) => BackdropChanged?.Invoke();

    public int SystemBackdrop => WindowBackdropIndex switch { 0 => 2, 1 => 3, _ => 1 };

    partial void OnSelectedWatchedChanged(Guardian.Infrastructure.ApplicationActivity? value)
    {
        UpdateSelectedAppReads();
        UpdateAdvancedPresentation();
    }
    partial void OnFileReadsChanged(IReadOnlyList<FileReadObservation> value) => UpdateSelectedAppReads();

    private void UpdateSelectedAppReads()
    {
        if (!AppDetailsExpanded) return;
        var path = SelectedWatched?.Executable;
        SelectedApplicationReads = path is null
            ? [] : FileReads.Concat(LiveFileEvents).Where(item => path.Equals(item.ImagePath, StringComparison.OrdinalIgnoreCase))
                .Distinct().OrderByDescending(item => item.ObservedUtc).Take(100).ToArray();
    }

    [RelayCommand]
    private Task ReadAuditAsync() => RunAsync(async () =>
    {
        var scope = MonitoredFolders;
        var result = await Task.Run(() => audit.Read(scope, lifetime.Token), lifetime.Token);
        if (!ReferenceEquals(scope, MonitoredFolders)) return;
        FileReads = latest is { } snapshot
            ? result.Data.Select(item => ObservationCorrelation.Match(item, snapshot.Time, snapshot.Processes.Data, snapshot.Network.Data)).ToArray()
            : result.Data;
        AuditStatus = $"{result.Source} · {FileReads.Count} coincidencias. {result.Detail}";
    });

    [RelayCommand]
    private Task ReadSessionsAsync() => RunAsync(async () =>
    {
        var result = await Task.Run(() => sessions.Read(lifetime.Token), lifetime.Token);
        ActiveRemoteSessions = result.Data;
        SessionStatus = $"{Present("Sesiones RDP activas", result)} · {ActiveRemoteSessions.Count} visibles";
    });

    [RelayCommand]
    private Task ReadPrivacyAsync() => RunAsync(async () =>
    {
        PrivacyPolicies = await Task.Run(PrivacyPolicy.Read, lifetime.Token);
    });

    [RelayCommand]
    private void ChooseFirewallExecutable()
    {
        if (ChooseFile("Ejecutables (*.exe)|*.exe") is { } chosen) FirewallExecutable = chosen;
    }

    [RelayCommand]
    private Task ReadAppRuleAsync() => RunAsync(async () =>
    {
        var path = FirewallExecutable;
        EnsureLocalPath(path);
        bool blocked = await Task.Run(() => appFirewall.Read(path), lifetime.Token);
        AppRuleStatus = blocked ? "Existe un bloqueo saliente creado por Guardian." : "No hay un bloqueo saliente creado por Guardian.";
    });

    [RelayCommand]
    private Task ChangeAppRuleAsync(string operation) => RunAsync(async () =>
    {
        bool block = operation switch { "add" => true, "remove" => false, _ => throw new ArgumentException("Acción desconocida.") };
        var path = FirewallExecutable;
        EnsureLocalPath(path);
        if (block) ValidateFirewallTarget(path);
        var effect = block
            ? "Crear una regla de bloqueo saliente para este ejecutable en todos los perfiles. Puedes quitar la regla desde Guardian o el Firewall de Windows."
            : "Quitar la regla de bloqueo saliente de Guardian para este ejecutable. El resto de reglas se mantiene.";
        if (MessageBox.Show($"{effect}\n\n{path}", "Confirmar cambio de firewall",
            MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;

        await Task.Run(() => appFirewall.SetBlocked(path, block), lifetime.Token);
        AppRuleStatus = block ? "Bloqueo saliente registrado en el firewall." : "La aplicación ya no tiene un bloqueo de Guardian.";
        string title = block ? "Bloqueo saliente solicitado" : "Reversión de bloqueo saliente solicitada";
        await Task.Run(() => store.Record([new(DateTimeOffset.UtcNow, "Windows · Firewall", Path.GetFileName(path),
            title, Severity.Information, "Acción confirmada por el usuario sobre una regla propia de Guardian.")], DateTimeOffset.UtcNow), lifetime.Token);
        await ReloadHistoryAsync();
    });

    private static void ValidateFirewallTarget(string path)
    {
        EnsureFixedFile(path);
        string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (path.StartsWith(windows, StringComparison.OrdinalIgnoreCase) ||
            path.Contains("Windows Defender", StringComparison.OrdinalIgnoreCase) ||
            path.Contains("Kaspersky", StringComparison.OrdinalIgnoreCase) ||
            Path.GetFileName(path).ToUpperInvariant() is "MSMPENG.EXE" or "MPSENSE.EXE" or "MPCMDRUN.EXE" or "AVP.EXE" or "AVPUI.EXE" or "GUARDIANPCPRO.EXE")
            throw new ArgumentException("Elige una aplicación que no sea un componente identificado de Windows o de seguridad.");
    }

    [RelayCommand]
    private void ChooseYaraEngine()
    {
        if (ChooseFile("Motor YARA (*.exe)|*.exe") is { } chosen) YaraEngine = chosen;
    }

    [RelayCommand]
    private void ChooseYaraRules()
    {
        if (ChooseFile("Reglas YARA (*.yar;*.yara)|*.yar;*.yara") is { } chosen) YaraRules = chosen;
    }

    [RelayCommand(IncludeCancelCommand = true)]
    private Task ScanYaraAsync(CancellationToken cancellationToken) => RunAsync(async () =>
    {
        const string prompt = "Guardian ejecutará el motor local seleccionado. Confirma que el binario, su carpeta y sus dependencias provienen de una fuente confiable.";
        string engine = YaraEngine;
        string rules = YaraRules;
        string hash = YaraHash.Trim();
        EnsureFixedFile(engine);
        EnsureFixedFile(rules);
        if (!Path.GetExtension(engine).Equals(".exe", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("Selecciona yara.exe o yara64.exe.");
        if (ChooseFile("Archivo seleccionado (*.*)|*.*") is not { } target) return;
        EnsureFixedFile(target);
        if (MessageBox.Show(prompt, "Confirmar análisis YARA", MessageBoxButton.YesNo,
            MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;

        YaraResult = "Analizando el archivo seleccionado…";
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token, cancellationToken);
        try { YaraResult = await LocalYaraScanner.ScanAsync(engine, hash, rules, target, linked.Token); }
        catch (OperationCanceledException) when (linked.IsCancellationRequested) { YaraResult = "Análisis YARA cancelado."; }
        catch { YaraResult = "El análisis local no terminó."; throw; }
    });

    private static string? ChooseFile(string filter)
    {
        var dialog = new OpenFileDialog { Filter = filter, CheckFileExists = true, Multiselect = false };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    private static void EnsureFixedFile(string path)
    {
        EnsureLocalPath(path);
        var root = Path.GetPathRoot(path)!;
        string full = Path.GetFullPath(path);
        if (!string.Equals(full, path, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Selecciona una ruta canónica de una unidad local.");
        string examined = root;
        foreach (string segment in full[root.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            if (segment.Contains(':')) throw new ArgumentException("Selecciona un archivo del sistema de archivos local.");
            examined = Path.Combine(examined, segment);
            if ((File.GetAttributes(examined) & FileAttributes.ReparsePoint) != 0)
                throw new ArgumentException("Selecciona una ruta sin redirecciones o enlaces.");
        }
        if (!File.Exists(full)) throw new FileNotFoundException("El archivo no está disponible.");
    }
}
