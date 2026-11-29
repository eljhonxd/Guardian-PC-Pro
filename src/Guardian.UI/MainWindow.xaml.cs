using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;
using System.Windows.Input;
using Forms = System.Windows.Forms;

namespace Guardian.UI;

public partial class MainWindow : Window
{
    private readonly MainViewModel model;
    private readonly OptimizerViewModel optimizer;
    private readonly VaultViewModel vault;
    private bool vaultVisible;
    private readonly Forms.NotifyIcon tray;
    private readonly System.Drawing.Icon icon;
    private bool finishing;
    private bool allowClose;

    public MainWindow(MainViewModel model, OptimizerViewModel optimizer, VaultViewModel vault)
    {
        this.model = model;
        this.optimizer = optimizer;
        this.vault = vault;
        optimizer.VaultOperationActive = () => vault.Busy;
        vault.OptimizerClosingApplication = () => optimizer.ClosingApplication;
        DataContext = model;
        InitializeComponent();
        OptimizerPanel.DataContext = optimizer;
        VaultPanel.DataContext = vault;
        Microsoft.Win32.SystemEvents.SessionSwitch += SessionSwitch;

        using var resource = Application.GetResourceStream(new Uri("/GuardianPCPro;component/Assets/Guardian.ico", UriKind.Relative)).Stream;
        using var original = new System.Drawing.Icon(resource, 32, 32);
        icon = (System.Drawing.Icon)original.Clone();
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Abrir Guardian PC Pro", null, (_, _) => Dispatcher.Invoke(ShowFromTray));
        menu.Items.Add("Consultar alertas", null, (_, _) => Dispatcher.Invoke(ShowHistory));
        menu.Items.Add("Pausar / reanudar", null, (_, _) => Dispatcher.Invoke(() =>
        {
            if (model.ToggleMonitoringCommand.CanExecute(null)) model.ToggleMonitoringCommand.Execute(null);
        }));
        menu.Items.Add("Configuración", null, (_, _) => Dispatcher.Invoke(ShowSettings));
        menu.Items.Add("Salir completamente", null, (_, _) => Dispatcher.Invoke(Close));
        tray = new Forms.NotifyIcon { Text = "Guardian PC Pro", Icon = icon, ContextMenuStrip = menu, Visible = true };
        tray.DoubleClick += (_, _) => Dispatcher.Invoke(ShowFromTray);
        tray.BalloonTipClicked += (_, _) => Dispatcher.Invoke(ShowHistory);

        model.ThemeChanged += SetTheme;
        model.BackdropChanged += ApplyBackdrop;
        SourceInitialized += (_, _) => SetTheme(model.LightTheme);
        SystemParameters.StaticPropertyChanged += OnSystemAppearanceChanged;
        IsVisibleChanged += (_, _) => UpdatePresentation();
        StateChanged += (_, _) => UpdatePresentation();
        model.ShowAlert += OnAlert;
        model.ViewHistory += ShowHistory;
        Loaded += Start;
        Closing += Shutdown;
        PreviewKeyDown += NavigateWithKeyboard;
    }

    private async void Start(object sender, RoutedEventArgs e)
    {
        Loaded -= Start;
        await model.InitializeAsync();
        if (model.NeedsFirstRun) await ShowSetupAsync(automatic: true);
    }

    private async void OpenSetup(object sender, RoutedEventArgs e) => await ShowSetupAsync(automatic: false);

    private async Task ShowSetupAsync(bool automatic)
    {
        if (finishing || !model.CanOpenSetup) return;
        var dialog = new SetupWindow(model.SetupSettings, model.SensorDiagnostics) { Owner = this };
        dialog.ShowDialog();
        await model.ApplySetupAsync(dialog.Choices, automatic);
    }

    private void SetTheme(bool light)
    {
        var dictionaries = Application.Current.Resources.MergedDictionaries;
        string palette = SystemParameters.HighContrast ? "HighContrast" : light ? "Light" : "Dark";
        dictionaries[0] = new ResourceDictionary
        {
            Source = new Uri($"Themes/{palette}.xaml", UriKind.Relative)
        };
        ApplyBackdrop();
    }

    private void OnSystemAppearanceChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(SystemParameters.HighContrast)) return;
        _ = Dispatcher.InvokeAsync(() =>
        {
            if (!finishing) SetTheme(model.LightTheme);
        });
    }

    private void ApplyBackdrop() => WindowBackdrop.Apply(this, model.LightTheme, model.SystemBackdrop);

    private void UpdatePresentation()
    {
        bool visible = IsVisible && WindowState != WindowState.Minimized;
        model.SetPresentationActive(visible);
        optimizer.SetPresentation(visible && ReferenceEquals(Navigation?.SelectedContent, OptimizerPanel) && OptimizerPanel is not null);
        bool showVault = visible && VaultPanel is not null && ReferenceEquals(Navigation?.SelectedContent, VaultPanel);
        if (showVault == vaultVisible) return;
        vaultVisible = showVault;
        if (showVault) VaultPanel!.Enter();
        else
        {
            VaultPanel?.ClearSecrets();
            vault.Leave();
        }
    }

    private void SwitchSection(object sender, SelectionChangedEventArgs e)
    {
        if (!ReferenceEquals(e.Source, Navigation)) return;
        model.SetPresentationSection((Navigation.SelectedItem as TabItem)?.Header as string);
        UpdatePresentation();
        if (model.ReduceMotion || optimizer.QuietPresentation || !IsVisible || WindowState == WindowState.Minimized ||
            Navigation.SelectedContent is not UIElement content) return;
        content.BeginAnimation(OpacityProperty, new DoubleAnimation(0.8, 1, TimeSpan.FromMilliseconds(140))
        {
            FillBehavior = FillBehavior.Stop
        });
    }

    internal void LockVaultForSession()
    {
        VaultPanel.ClearSecrets();
        vault.RequestLock("Bóveda bloqueada por el estado de la sesión de Windows.");
    }

    private void SessionSwitch(object sender, Microsoft.Win32.SessionSwitchEventArgs e)
    {
        if (e.Reason is Microsoft.Win32.SessionSwitchReason.SessionLock or Microsoft.Win32.SessionSwitchReason.SessionLogoff)
            _ = Dispatcher.InvokeAsync(LockVaultForSession, System.Windows.Threading.DispatcherPriority.Send);
    }

    private void HideToTray(object sender, RoutedEventArgs e) => Hide();

    private void ShowFromTray()
    {
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    private void ShowHistory() => OpenNotification(AlertDestination.History);

    internal void OpenNotification(AlertDestination destination)
    {
        if (finishing) return;
        ShowFromTray();
        var tab = destination == AlertDestination.Sensors ? DiagnosticsTab : HistoryTab;
        tab.IsSelected = true;
        tab.Focus();
    }

    private void NavigateWithKeyboard(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.Alt || e.SystemKey is not (Key.H or Key.D)) return;
        OpenNotification(e.SystemKey == Key.D ? AlertDestination.Sensors : AlertDestination.History);
        e.Handled = true;
    }

    private void ShowSettings()
    {
        ShowFromTray();
        SettingsTab.IsSelected = true;
    }

    private void OnAlert()
    {
        if (NativeAlertNotifications.TryShow()) return;
        tray.BalloonTipTitle = "Actividad para revisar";
        // Keep private paths and account names inside the application.
        tray.BalloonTipText = "Abre Guardian PC Pro para consultar la evidencia.";
        tray.BalloonTipIcon = Forms.ToolTipIcon.Warning;
        tray.ShowBalloonTip(4000);
    }

    private async void Shutdown(object? sender, CancelEventArgs e)
    {
        if (allowClose) return;
        e.Cancel = true;
        if (finishing) return;
        finishing = true;
        IsEnabled = false;
        try
        {
            await Task.WhenAll(model.ShutdownAsync(), optimizer.ShutdownAsync(), vault.FinishAsync());
        }
        catch (Exception error)
        {
            System.Diagnostics.Debug.WriteLine(error);
        }
        finally
        {
            Microsoft.Win32.SystemEvents.SessionSwitch -= SessionSwitch;
            SystemParameters.StaticPropertyChanged -= OnSystemAppearanceChanged;
            model.ThemeChanged -= SetTheme;
            model.BackdropChanged -= ApplyBackdrop;
            model.ShowAlert -= OnAlert;
            model.ViewHistory -= ShowHistory;
            tray.Visible = false;
            tray.ContextMenuStrip?.Dispose();
            tray.Dispose();
            icon.Dispose();
            allowClose = true;
            // Closing can complete synchronously when monitoring is paused.
            _ = Dispatcher.BeginInvoke(Close);
        }
    }
}
