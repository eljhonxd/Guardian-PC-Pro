using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security;
using System.Security.Principal;
using System.Text;
using Guardian.Core;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace Guardian.Windows;

public sealed record OptimizerProcess(int Pid, string Name, DateTime? Started, string? Path, long? PrivateBytes,
    double? CpuPercent, double? GrowthMiB, bool CanClose)
{
    public bool HasWindow { get; init; }
    public double? SustainedCpu { get; init; }
}
public sealed record InstalledOptimizerApp(string Name, string? Publisher, string? Version, string? Installed,
    string? Location, long? Size);
public sealed record StartupChange(string Name, string Command, RegistryValueKind Kind);
public sealed record OptimizerStartup(string Name, string Source, string Command, string? Publisher, StartupChange? Change);

public sealed class OptimizerApplications
{
    private const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private readonly string programs = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs");
    private static readonly int Session = ReadSession();
    private readonly Dictionary<(int, DateTime), OptimizerProcessWindow> previous = [];
    private readonly Dictionary<string, (long Time, bool Ordinary)> executableChecks = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<OptimizerProcess> ReadProcesses(CancellationToken token)
    {
        var found = new List<OptimizerProcess>();
        var seen = new HashSet<(int, DateTime)>();
        double timestamp = Stopwatch.GetElapsedTime(0).TotalSeconds;
        var processes = Process.GetProcesses();
        using var identity = WindowsIdentity.GetCurrent();
        try
        {
            foreach (var process in processes)
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    DateTime started = process.StartTime.ToUniversalTime();
                    var key = (process.Id, started);
                    long bytes = process.PrivateMemorySize64;
                    double total = process.TotalProcessorTime.TotalSeconds;
                    if (!previous.TryGetValue(key, out var history))
                        previous[key] = history = new(Environment.ProcessorCount);
                    var (cpu, sustained, growth) = history.Add(timestamp, total, bytes);
                    seen.Add(key);
                    using var handle = OpenProcess(0x1000, false, process.Id);
                    string? path = ReadImage(handle);
                    bool window = process.SessionId == Session && process.MainWindowHandle != 0;
                    bool canClose = window && process.Id != Environment.ProcessId && Session > 0 && path is not null &&
                        IsCurrentUser(handle, identity.User) && IsOrdinaryForPreview(path);
                    found.Add(new(process.Id, process.ProcessName, started, path, bytes, cpu, growth, canClose)
                    {
                        HasWindow = window,
                        SustainedCpu = sustained
                    });
                }
                catch (Exception error) when (error is Win32Exception or InvalidOperationException or UnauthorizedAccessException)
                {
                    // Exited or protected. Windows may still expose the name and PID.
                    try { found.Add(new(process.Id, process.ProcessName, null, null, null, null, null, false)); }
                    catch (Exception inner) when (inner is Win32Exception or InvalidOperationException) { }
                }
            }
        }
        finally
        {
            foreach (var process in processes) process.Dispose();
        }
        foreach (var key in previous.Keys.Where(k => !seen.Contains(k)).ToArray()) previous.Remove(key);
        return found.OrderByDescending(p => p.PrivateBytes).ToArray();
    }

    private bool IsOrdinaryForPreview(string path)
    {
        if (executableChecks.TryGetValue(path, out var cached) && Stopwatch.GetElapsedTime(cached.Time).TotalSeconds < 60)
            return cached.Ordinary;
        if (executableChecks.Count >= 512) executableChecks.Clear();
        bool ordinary = IsOrdinaryExecutable(path);
        executableChecks[path] = (Stopwatch.GetTimestamp(), ordinary);
        return ordinary;
    }

    public static bool IsProfileCandidate(OptimizerProcess process, params string?[] protectedPaths)
    {
        if (!process.CanClose || process.Path is not { } path ||
            protectedPaths.Any(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase))) return false;
        string label = Path.GetFileNameWithoutExtension(path);
        if (new[] { "python", "comfy", "blender", "unreal", "unity", "steam", "epic", "gog", "riot", "battle.net",
            "anticheat", "anti-cheat", "ffmpeg", "obs", "dotnet", "msbuild", "ollama", "llama", "render", "cuda" }
            .Any(name => label.Contains(name, StringComparison.OrdinalIgnoreCase))) return false;
        return true;
    }

    public static bool RequestClose(OptimizerProcess request, bool checkActivity = false)
    {
        if (!request.CanClose || request.Started is null || request.Path is null) return false;
        try
        {
            using var process = Process.GetProcessById(request.Pid);
            using var identity = WindowsIdentity.GetCurrent();
            // Hold the queried process object until Windows receives the close request.
            using var handle = OpenProcess(0x1000, false, request.Pid);
            if (!IsCurrentUser(handle, identity.User) || process.StartTime.ToUniversalTime() != request.Started ||
                !string.Equals(ReadImage(handle), request.Path, StringComparison.OrdinalIgnoreCase) ||
                !CanClose(process, request.Path)) return false;
            if (checkActivity)
            {
                TimeSpan before = process.TotalProcessorTime;
                long start = Stopwatch.GetTimestamp();
                Thread.Sleep(350);
                process.Refresh();
                double used = (process.TotalProcessorTime - before).TotalSeconds / Stopwatch.GetElapsedTime(start).TotalSeconds;
                if (used > 0.25) return false;
            }
            return process.CloseMainWindow();
        }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException or ArgumentException) { return false; }
    }

    private static string? ReadImage(SafeProcessHandle handle)
    {
        if (handle.IsInvalid) return null;
        var path = new StringBuilder(1024);
        int length = path.Capacity;
        if (QueryFullProcessImageName(handle, 0, path, ref length)) return path.ToString();
        if (Marshal.GetLastPInvokeError() != 122) return null; // ERROR_INSUFFICIENT_BUFFER
        path.EnsureCapacity(32768);
        length = path.Capacity;
        return QueryFullProcessImageName(handle, 0, path, ref length) ? path.ToString() : null;
    }

    private static bool IsCurrentUser(SafeProcessHandle process, SecurityIdentifier? expected)
    {
        if (process.IsInvalid || expected is null || !OpenProcessToken(process, 8, out var token)) return false;
        using (token)
        using (var identity = new WindowsIdentity(token.DangerousGetHandle()))
            return identity.User is { } user && expected.Equals(user);
    }

    private static bool CanClose(Process process, string? path) =>
        process.Id != Environment.ProcessId && Session > 0 && process.SessionId == Session && process.MainWindowHandle != 0 &&
        IsOrdinaryExecutable(path);

    private static int ReadSession()
    {
        using var process = Process.GetCurrentProcess();
        return process.SessionId;
    }

    private static bool IsOrdinaryExecutable(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path) ||
            !Path.GetExtension(path).Equals(".exe", StringComparison.OrdinalIgnoreCase)) return false;
        string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        if (path.StartsWith(windows + "\\", StringComparison.OrdinalIgnoreCase)) return false;
        try
        {
            LocalPathGuard.ValidateExisting(path);
            var version = FileVersionInfo.GetVersionInfo(path);
            string description = string.Join(" ", path, version.CompanyName, version.ProductName, version.FileDescription);
            return !new[] { "guardian", "microsoft defender", "msmpeng", "kaspersky", "security", "antivirus",
                "anti-virus", "antimalware", "firewall", "crowdstrike", "sentinelone", "sophos", "eset",
                "bitdefender", "avast", "malwarebytes", "norton", "mcafee", "trend micro", "anticheat", "anti-cheat",
                "battleye", "vgc", "xigncode", "gameguard" }
                .Any(name => description.Contains(name, StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception error) when (error is IOException or ArgumentException or UnauthorizedAccessException) { return false; }
    }

    public IReadOnlyList<OptimizerStartup> ReadStartup()
    {
        var inventory = new SystemInventory().ReadStartup().Data;
        var result = new List<OptimizerStartup>();
        using var hkcu = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64);
        using var key = hkcu.OpenSubKey(Run);
        foreach (var entry in inventory)
        {
            string? path = StartupExecutable(entry.Command);
            StartupChange? change = null;
            string? publisher = null;
            if (path is not null && IsOrdinaryExecutable(path))
            {
                publisher = FileVersionInfo.GetVersionInfo(path).CompanyName;
                if (entry.Source == "CurrentUser · Registry64 · Run" && key is not null &&
                    path.StartsWith(programs + "\\", StringComparison.OrdinalIgnoreCase) &&
                    key.GetValue(entry.Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) is string current &&
                    current == entry.Command)
                {
                    var kind = key.GetValueKind(entry.Name);
                    if (kind is RegistryValueKind.String or RegistryValueKind.ExpandString)
                        change = new(entry.Name, current, kind);
                }
            }
            result.Add(new(entry.Name, entry.Source, entry.Command, publisher, change));
        }
        return result;
    }

    public static string? StartupExecutable(string command)
    {
        string value = command.TrimStart();
        int end = value.StartsWith('"') ? value.IndexOf('"', 1) : value.IndexOf(' ');
        string path = end < 0 ? value : value[..end];
        path = path.TrimStart('"');
        return Path.IsPathFullyQualified(path) && Path.GetExtension(path).Equals(".exe", StringComparison.OrdinalIgnoreCase)
            ? path : null;
    }

    public void ChangeStartup(StartupChange target, bool restore)
    {
        if (target.Kind is not (RegistryValueKind.String or RegistryValueKind.ExpandString) ||
            target.Name.Length is < 1 or > 512 || StartupExecutable(target.Command) is not { } path ||
            !path.StartsWith(programs + "\\", StringComparison.OrdinalIgnoreCase) || !IsOrdinaryExecutable(path))
            throw new InvalidOperationException("La entrada queda fuera del ámbito administrado por Guardian.");
        using var hkcu = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64);
        using var key = hkcu.OpenSubKey(Run, writable: true) ??
            throw new InvalidOperationException("Windows no ofrece la clave de inicio del usuario.");
        var current = key.GetValue(target.Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        if (restore)
        {
            if (current is not null)
                throw new InvalidOperationException("Ya existe una entrada con ese nombre. Se conservó el valor actual.");
            key.SetValue(target.Name, target.Command, target.Kind);
        }
        else
        {
            if (current is not string value || value != target.Command || key.GetValueKind(target.Name) != target.Kind)
                throw new InvalidOperationException("La entrada cambió. Actualiza el inventario y vuelve a revisarla.");
            key.DeleteValue(target.Name, throwOnMissingValue: true);
        }
    }

    public static IReadOnlyList<InstalledOptimizerApp> ReadInstalled(CancellationToken token)
    {
        List<InstalledOptimizerApp> apps = [];
        foreach (var (hive, view) in new[] { (RegistryHive.CurrentUser, RegistryView.Registry64),
            (RegistryHive.LocalMachine, RegistryView.Registry64), (RegistryHive.LocalMachine, RegistryView.Registry32) })
        {
            try
            {
                using var root = RegistryKey.OpenBaseKey(hive, view);
                using var uninstall = root.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall");
                if (uninstall is null) continue;
                foreach (string name in uninstall.GetSubKeyNames().Take(5_000))
                {
                    token.ThrowIfCancellationRequested();
                    try
                    {
                        using var app = uninstall.OpenSubKey(name);
                        if (app is null || app.GetValue("SystemComponent") is 1 ||
                            app.GetValue("DisplayName") is not string label || string.IsNullOrWhiteSpace(label)) continue;
                        apps.Add(new(label, app.GetValue("Publisher") as string, app.GetValue("DisplayVersion") as string,
                            app.GetValue("InstallDate") as string, app.GetValue("InstallLocation") as string,
                            app.GetValue("EstimatedSize") is int size && size >= 0 ? size * 1024L : null));
                    }
                    catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException) { }
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException) { }
        }
        return apps.Distinct().OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
    }

    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern SafeProcessHandle OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, int id);

    [DllImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryFullProcessImageName(SafeProcessHandle process, uint flags, StringBuilder path,
        ref int length);

    [DllImport("advapi32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool OpenProcessToken(SafeProcessHandle process, uint access, out SafeAccessTokenHandle token);
}
