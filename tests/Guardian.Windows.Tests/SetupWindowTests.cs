using System.IO;
using System.Windows.Controls;
using System.Windows.Threading;
using Guardian.FileMonitor;
using Guardian.Infrastructure;
using Guardian.Network;
using Guardian.Processes;
using Guardian.RemoteAccess;
using Guardian.Storage;
using Guardian.ThreatDetection;
using Guardian.Windows;
using Guardian.Core;
using Guardian.UI;

namespace Guardian.Windows.Tests;

public sealed class SetupWindowTests
{
    [Fact]
    public async Task DesktopWindowsLoadCompiledViewsAndThemesOnAnStaThread()
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                var app = new App();
                app.InitializeComponent();
                var highContrast = new System.Windows.ResourceDictionary
                {
                    Source = new Uri("/GuardianPCPro;component/Themes/HighContrast.xaml", UriKind.Relative)
                };
                Assert.True(highContrast.Contains("TextBrush"));
                var window = new SetupWindow(new GuardianSettings(ReduceMotion: true), []);
                Assert.Equal("Tu equipo, tus datos", Assert.IsType<TextBlock>(window.FindName("StepTitle")).Text);
                Assert.Null(window.Choices);
                window.Close();

                var store = new LocalStore(Path.Combine(Path.GetTempPath(), "guardian-unused.db"));
                var monitor = new MonitoringSession(new ProcessSensor(), new NetworkSensor(), new ResourceSensor(),
                    store, new SustainedCpuRule());
                using var folders = new FolderMonitor();
                using var sources = new AdvancedEventSources();
                using var model = new MainViewModel(store, monitor, folders, new WindowsEventSources(), new SystemInventory(),
                    new FolderAudit(), new RemoteSessions(), new ApplicationFirewall(), new KernelActivity(), sources,
                    new SelfPerformance(), new BackgroundInventory());
                model.SetPresentationSection("Monitor de archivos");
                FileReadObservation[] displayed = [new(DateTimeOffset.UtcNow, "sintetico.txt", null, null)];
                model.LiveFileEvents = displayed;
                model.SetPresentationActive(true);
                Assert.Same(displayed, model.LiveFileEvents);
                model.SetPresentationActive(false);
                Assert.Same(displayed, model.LiveFileEvents);
                model.SetPresentationActive(true);
                Assert.Empty(model.LiveFileEvents);

                var main = new MainWindow(model, new OptimizerViewModel(Path.GetTempPath()), new VaultViewModel(new VaultStore(Path.GetTempPath())));
                var navigation = Assert.IsType<TabControl>(main.FindName("Navigation"));
                navigation.ApplyTemplate();
                Assert.IsType<ContentPresenter>(navigation.Template.FindName("PART_SelectedContentHost", navigation));
                var diagnostics = Assert.IsType<TabItem>(main.FindName("DiagnosticsTab"));
                Assert.IsType<DockPanel>(diagnostics.Content);
                main.Close();
                Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                app.Shutdown();
                completion.SetResult();
            }
            catch (Exception error)
            {
                completion.SetException(error);
            }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        await completion.Task.WaitAsync(TimeSpan.FromSeconds(15));
    }
}
