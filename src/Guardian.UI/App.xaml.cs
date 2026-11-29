using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using Guardian.Core;
using Guardian.FileMonitor;
using Guardian.Infrastructure;
using Guardian.Network;
using Guardian.Processes;
using Guardian.RemoteAccess;
using Guardian.Storage;
using Guardian.ThreatDetection;
using Guardian.Windows;
using Microsoft.Extensions.DependencyInjection;

namespace Guardian.UI;

public partial class App : Application
{
    private ServiceProvider? services;
    private Mutex? instance;

    private readonly CancellationTokenSource activationLifetime = new();

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000) || RuntimeInformation.OSArchitecture != Architecture.X64)
        {
            MessageBox.Show("Guardian PC Pro requiere Windows 11 x64.", "Guardian PC Pro",
                MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown(1);
            return;
        }

        using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
        AlertDestination? destination = NativeAlertNotifications.Parse(e.Args);
        using var process = System.Diagnostics.Process.GetCurrentProcess();
        string pipeName = $"GuardianPCPro-Alerts-{identity.User?.Value}-{process.SessionId}";
        instance = new Mutex(false, $@"Local\GuardianPCPro-{identity.User?.Value}", out bool first);
        if (!first)
        {
            if (destination is { } target) await AlertActivationChannel.ForwardAsync(pipeName, target);
            else MessageBox.Show("Guardian PC Pro ya está abierto. Puedes acceder desde la bandeja.", "Guardian PC Pro",
                MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown();
            return;
        }

        var data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GuardianPCPro");
        services = new ServiceCollection()
            .AddSingleton(new LocalStore(Path.Combine(data, "guardian.db"), new WindowsEvidenceProtection()))
            .AddSingleton<IProcessSensor, ProcessSensor>()
            .AddSingleton<INetworkSensor, NetworkSensor>()
            .AddSingleton<IResourceSensor, ResourceSensor>()
            .AddSingleton<SustainedCpuRule>()
            .AddSingleton<MonitoringSession>()
            .AddSingleton<FolderMonitor>()
            .AddSingleton<WindowsEventSources>()
            .AddSingleton<FolderAudit>()
            .AddSingleton<RemoteSessions>()
            .AddSingleton<ApplicationFirewall>()
            .AddSingleton<SystemInventory>()
            .AddSingleton(new KernelActivity(data))
            .AddSingleton<AdvancedEventSources>()
            .AddSingleton<SelfPerformance>()
            .AddSingleton<BackgroundInventory>()
            .AddSingleton(new OptimizerViewModel(data))
            .AddSingleton(new VaultViewModel(new VaultStore(Path.Combine(data, "Vaults"))))
            .AddSingleton<MainViewModel>()
            .AddSingleton<MainWindow>()
            .BuildServiceProvider();
        var window = services.GetRequiredService<MainWindow>();
        MainWindow = window;
        window.Show();
        if (destination is { } requested) window.OpenNotification(requested);
        var activationToken = activationLifetime.Token;
        _ = AlertActivationChannel.ListenAsync(pipeName, target =>
        {
            _ = Dispatcher.InvokeAsync(() => window.OpenNotification(target), cancellationToken: activationToken,
                priority: System.Windows.Threading.DispatcherPriority.Normal);
        }, activationToken);
    }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        (MainWindow as MainWindow)?.LockVaultForSession();
        base.OnSessionEnding(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        activationLifetime.Cancel();
        activationLifetime.Dispose();
        services?.Dispose();
        instance?.Dispose();
        base.OnExit(e);
    }
}
