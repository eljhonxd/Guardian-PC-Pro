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

    protected override void OnStartup(StartupEventArgs e)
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
        instance = new Mutex(false, $@"Local\GuardianPCPro-{identity.User?.Value}", out bool first);
        if (!first)
        {
            MessageBox.Show("Guardian PC Pro ya está abierto. Puedes acceder desde la bandeja.", "Guardian PC Pro",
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
            .AddSingleton<FileChangeRule>()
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
            .AddSingleton<MainViewModel>()
            .AddSingleton<MainWindow>()
            .BuildServiceProvider();
        MainWindow = services.GetRequiredService<MainWindow>();
        MainWindow.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        services?.Dispose();
        instance?.Dispose();
        base.OnExit(e);
    }
}
