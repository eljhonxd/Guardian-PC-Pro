using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Security;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using Guardian.Windows;

namespace Guardian.UI;

public sealed partial class VaultViewModel(VaultStore store) : ObservableObject
{
    private readonly DispatcherTimer idleTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly Stopwatch idle = new();
    private CancellationTokenSource? operation;
    private Task? work;
    private byte[]? key;
    private bool closing;
    private bool refreshing;
    private int lockVersion;
    private VaultLocation? openLocation;
    private VaultContents? contents;
    private string[] importPaths = [];

    [ObservableProperty] private bool busy;
    [ObservableProperty] private bool unlocked;
    [ObservableProperty] private int progress;
    [ObservableProperty] private string status = "Selecciona una bóveda o crea una nueva.";
    [ObservableProperty] private string heading = "Bóveda bloqueada";
    [ObservableProperty] private IReadOnlyList<VaultLocation> vaults = [];
    [ObservableProperty] private VaultLocation? selectedVault;
    [ObservableProperty] private IReadOnlyList<VaultFile> files = [];
    [ObservableProperty] private VaultFile? selectedFile;
    [ObservableProperty] private string search = "";
    [ObservableProperty] private string selection = "Selecciona los archivos o carpetas que quieres copiar.";
    [ObservableProperty] private bool lockOnLeave = true;
    [ObservableProperty] private int idleMinutes = 5;
    [ObservableProperty] private string exportFolder = "";
    [ObservableProperty] private string folderPath = "";
    [ObservableProperty] private bool hasRecovery;

    public Func<bool>? OptimizerClosingApplication { private get; set; }

    public bool Available => store.Available;

    public void Touch()
    {
        if (Unlocked) idle.Restart();
    }

    public void Leave()
    {
        if (LockOnLeave) RequestLock("Bóveda bloqueada al salir de Guardian Vault.");
    }

    public void RequestLock(string message = "Bóveda bloqueada.")
    {
        lockVersion++;
        operation?.Cancel();
        if (work is null) EraseKey();
        openLocation = null;
        contents = null;
        importPaths = [];
        FolderPath = "";
        ExportFolder = "";
        Selection = "Selecciona los archivos o carpetas que quieres copiar.";
        Unlocked = false;
        Progress = 0;
        HasRecovery = false;
        InterruptedExports = [];
        Heading = "Bóveda bloqueada";
        Files = [];
        SelectedFile = null;
        Search = "";
        idleTimer.Stop();
        idleTimer.Tick -= CheckIdle;
        idle.Stop();
        Status = message;
    }

    public async Task FinishAsync()
    {
        closing = true;
        RequestLock();
        if (work is { } pending) await pending;
        EraseKey();
    }

    [ObservableProperty] private IReadOnlyList<VaultInterruptedExport> interruptedExports = [];

    public Task RefreshInterruptedExportsAsync() => RunAsync(async token =>
    {
        var references = await Task.Run(() => store.FindInterruptedExports(token), token);
        token.ThrowIfCancellationRequested();
        InterruptedExports = references;
        Status = InterruptedExports.Count == 0 ? "No hay exportaciones interrumpidas registradas." :
            $"Referencias para revisar: {InterruptedExports.Count}.";
    });

    public Task RefreshAsync() => RunAsync(async token =>
    {
        await RefreshCoreAsync(token);
        Status = Available ? $"Bóvedas visibles: {Vaults.Count}." : "El motor local de cifrado no está instalado.";
    });

    public async Task<byte[]?> CreateAsync(string name, byte[] password, byte[]? recovery)
    {
        byte[]? confirmedRecovery = null;
        await RunAsync(async token =>
        {
            var created = await store.CreateAsync(name, password, recovery, token);
            await RefreshCoreAsync(token, created.Path);
            token.ThrowIfCancellationRequested();
            confirmedRecovery = recovery?.ToArray();
            Status = "Bóveda creada y verificada. Desbloquéala para importar copias.";
        });
        return confirmedRecovery;
    }

    public Task UnlockAsync(byte[] secret, bool useRecovery) => RunAsync(async token =>
    {
        VaultLocation location = SelectedVault ?? throw new ArgumentException("Selecciona una bóveda.");
        byte[] session = await store.UnlockAsync(location, secret, useRecovery, token);
        try
        {
            var result = await store.ReadAsync(location, session, token);
            token.ThrowIfCancellationRequested();
            EraseKey();
            key = session;
            session = [];
            openLocation = location;
            SetContents(result);
            Unlocked = true;
            idle.Restart();
            idleTimer.Tick -= CheckIdle;
            idleTimer.Tick += CheckIdle;
            idleTimer.Start();
            Status = useRecovery ? "Bóveda desbloqueada con la clave de recuperación. Puedes cambiar la contraseña." :
                "Bóveda desbloqueada.";
        }
        finally { VaultStore.Erase(session); }
    });

    public void SelectImports(IEnumerable<string> paths)
    {
        if (!Unlocked || Busy) return;
        importPaths = paths.Distinct(StringComparer.OrdinalIgnoreCase).Take(5_001).ToArray();
        Selection = importPaths.Length == 0 ? "Selecciona archivos o carpetas propias." :
            $"{importPaths.Length:N0} elementos por copiar: " + string.Join(", ",
                importPaths.Take(4).Select(p => Path.GetFileName(Path.TrimEndingDirectorySeparator(p)))) +
            (importPaths.Length > 4 ? "…" : "");
        Touch();
    }

    public Task ImportAsync() => RunUnlockedAsync(async (vault, identity, token) =>
    {
        var paths = importPaths;
        if (paths.Length == 0) throw new ArgumentException("Selecciona al menos un archivo o carpeta propia.");
        var meter = NewProgress();
        await store.ImportAsync(vault, identity, paths, meter, token);
        var result = await store.ReadAsync(vault, identity, token);
        await RefreshCoreAsync(token, vault.Path);
        token.ThrowIfCancellationRequested();
        SetContents(result);
        importPaths = [];
        Selection = "Selecciona los archivos o carpetas que quieres copiar.";
        Status = "Copias cifradas verificadas. Se conservaron los originales.";
    });

    public Task ExportAsync(string path) => RunUnlockedAsync(async (vault, identity, token) =>
    {
        var file = SelectedFile ?? throw new ArgumentException("Selecciona un archivo o carpeta para exportar.");
        var destination = await store.ExportAsync(vault, identity, file, path, NewProgress(), token);
        token.ThrowIfCancellationRequested();
        Status = $"Copia descifrada verificada en {destination}. Esa copia queda accesible fuera de la bóveda.";
    });

    public Task BackupAsync(string path, byte[] password) => RunUnlockedAsync(async (vault, identity, token) =>
    {
        var backup = await store.BackupAsync(vault, identity, path, password, recovery: false, NewProgress(), token);
        token.ThrowIfCancellationRequested();
        Status = $"Respaldo cifrado verificado en {backup}.";
    });

    public Task RestoreAsync(string path, byte[] secret, bool recovery) => RunAsync(async token =>
    {
        var restored = await store.RestoreAsync(path, secret, recovery, NewProgress(), token);
        await RefreshCoreAsync(token, restored.Path);
        Status = "Respaldo verificado y restaurado como una bóveda nueva.";
    });

    public Task ChangePasswordAsync(byte[] password) => RunUnlockedAsync(async (vault, identity, token) =>
    {
        await store.ChangePasswordAsync(vault, identity, password, token);
        token.ThrowIfCancellationRequested();
        Status = "Contraseña cambiada y verificada. Los respaldos anteriores conservan su contraseña original.";
    });

    public void Cancel() => operation?.Cancel();

    partial void OnSearchChanged(string value) => Filter();

    partial void OnSelectedVaultChanged(VaultLocation? value)
    {
        if (!refreshing && Unlocked && value?.Path != openLocation?.Path) RequestLock("Se bloqueó la bóveda anterior.");
    }

    private void CheckIdle(object? sender, EventArgs e)
    {
        if (!Busy && idle.Elapsed >= TimeSpan.FromMinutes(Math.Clamp(IdleMinutes, 1, 30)))
            RequestLock("Bóveda bloqueada por inactividad.");
    }

    private void SetContents(VaultContents data)
    {
        contents = data;
        Heading = data.Name;
        HasRecovery = data.Recovery;
        Filter();
    }

    private void Filter()
    {
        var records = contents?.Files ?? [];
        Files = records.Where(f => f.Name.Contains(Search, StringComparison.OrdinalIgnoreCase))
            .OrderBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
    }

    private async Task RefreshCoreAsync(CancellationToken token, string? select = null)
    {
        string? old = select ?? SelectedVault?.Path;
        var listed = await Task.Run(() => store.List(token), token);
        token.ThrowIfCancellationRequested();
        refreshing = true;
        try
        {
            Vaults = listed;
            SelectedVault = Vaults.FirstOrDefault(v => v.Path == old) ?? Vaults.FirstOrDefault();
        }
        finally { refreshing = false; }
        if (Unlocked && SelectedVault?.Path != openLocation?.Path) RequestLock();
    }

    private Progress<int> NewProgress()
    {
        int version = lockVersion;
        return new(value =>
        {
            if (version == lockVersion) Progress = Math.Max(Progress, value);
        });
    }

    private Task RunUnlockedAsync(Func<VaultLocation, byte[], CancellationToken, Task> action) =>
        RunAsync(token =>
        {
            Touch();
            if (!Unlocked || openLocation is not { } vault || key is not { } identity)
                throw new ArgumentException("Desbloquea una bóveda para continuar.");
            return action(vault, identity, token);
        });

    private async Task RunAsync(Func<CancellationToken, Task> action)
    {
        if (Busy || closing) return;
        if (OptimizerClosingApplication?.Invoke() == true)
        {
            Status = "Espera a que termine la solicitud de cierre de Optimizer.";
            return;
        }
        Busy = true;
        Progress = 0;
        int version = lockVersion;
        using var source = new CancellationTokenSource();
        operation = source;
        work = ExecuteAsync(action, source.Token, version);
        try { await work; }
        finally
        {
            operation = null;
            work = null;
            if (version != lockVersion) EraseKey();
            Busy = false;
            Touch();
        }
    }

    private async Task ExecuteAsync(Func<CancellationToken, Task> action, CancellationToken token, int version)
    {
        try { await action(token); }
        catch (OperationCanceledException) { if (version == lockVersion) Status = "Operación cancelada. Si estabas exportando, revisa las ubicaciones en Recuperación."; }
        catch (Exception error) when (error is IOException or ArgumentException or CryptographicException or
            UnauthorizedAccessException or SecurityException or Win32Exception or JsonException or OverflowException)
        {
            if (version == lockVersion)
                Status = error switch
                {
                    UnauthorizedAccessException or SecurityException => "Windows denegó el acceso a la ubicación.",
                    InvalidDataException or JsonException => "La clave no coincide o los archivos cifrados están dañados.",
                    ArgumentException => error.Message,
                    _ when error.Message.StartsWith("No hay espacio", StringComparison.Ordinal) => error.Message,
                    _ => "No se completó la operación. Revisa la ruta, los permisos y, si estabas exportando, las ubicaciones en Recuperación."
                };
        }
    }

    private void EraseKey()
    {
        VaultStore.Erase(key);
        key = null;
    }
}
