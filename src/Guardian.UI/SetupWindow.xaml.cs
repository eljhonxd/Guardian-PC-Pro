using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media.Animation;
using CommunityToolkit.Mvvm.ComponentModel;
using Guardian.Core;
using Microsoft.Win32;

namespace Guardian.UI;

public sealed record SetupChoices(GuardianSettings Settings, IReadOnlyList<string> Applications, IReadOnlyList<string> Folders);

public partial class SetupWindow : Window
{
    private static readonly string[] Titles = ["Tu equipo, tus datos", "Sensores y permisos", "Elige qué observar", "Historial y privacidad"];
    private readonly SetupDraft draft;
    private readonly GuardianSettings original;
    private int step;

    public SetupChoices? Choices { get; private set; }

    public SetupWindow(GuardianSettings settings, IReadOnlyList<SensorDiagnostic> diagnostics)
    {
        original = settings;
        draft = new(settings, diagnostics);
        DataContext = draft;
        InitializeComponent();
        RenderStep(animate: false);
        SourceInitialized += (_, _) => WindowBackdrop.Apply(this, settings.LightTheme, settings.WindowBackdrop);
    }

    private void RenderStep(bool animate)
    {
        StepTitle.Text = Titles[step];
        StepCounter.Text = $"Paso {step + 1} de {Titles.Length}";
        BackButton.IsEnabled = step > 0;
        NextButton.Content = step == Titles.Length - 1 ? "Guardar configuración" : "Continuar";
        Validation.Text = "";
        for (int i = 0; i < Steps.Children.Count; i++)
            Steps.Children[i].Visibility = i == step ? Visibility.Visible : Visibility.Collapsed;
        if (animate && !original.ReduceMotion)
            Steps.Children[step].BeginAnimation(OpacityProperty, new DoubleAnimation(0.84, 1, TimeSpan.FromMilliseconds(140))
            { FillBehavior = FillBehavior.Stop });
    }

    private void Back(object sender, RoutedEventArgs e)
    {
        if (step > 0) { step--; RenderStep(animate: true); }
    }

    private void Next(object sender, RoutedEventArgs e)
    {
        if (step < Titles.Length - 1)
        {
            step++;
            RenderStep(animate: true);
            return;
        }

        if (!int.TryParse(draft.Retention, out int days) || days is < 1 or > 365 ||
            !int.TryParse(draft.Capacity, out int capacity) || capacity is < 1 or > 256)
        {
            Validation.Text = "Escribe de 1 a 365 días y una cuota de 1 a 256 MiB.";
            return;
        }

        var settings = original with
        {
            EnableEtw = draft.EnableEtw, EnableSysmon = draft.EnableSysmon, RetentionDays = days,
            HistoryMiB = capacity, KeepFileNames = draft.KeepFileNames,
            OmitApplicationNames = draft.OmitApplicationNames, StartMonitoring = draft.StartMonitoring
        };
        Choices = new(settings, draft.Applications.ToArray(), draft.Folders.ToArray());
        DialogResult = true;
    }

    private void AddApplication(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "Aplicaciones (*.exe)|*.exe", CheckFileExists = true };
        if (dialog.ShowDialog(this) != true) return;
        if (!Path.GetExtension(dialog.FileName).Equals(".exe", StringComparison.OrdinalIgnoreCase))
        {
            Validation.Text = "Elige un archivo ejecutable de Windows (.exe).";
            return;
        }
        AddPath(draft.Applications, dialog.FileName, 100, MainViewModel.EnsureFixedFile);
    }

    private void AddFolder(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "Elige una carpeta propia" };
        if (dialog.ShowDialog(this) != true) return;
        AddPath(draft.Folders, Path.TrimEndingDirectorySeparator(dialog.FolderName), 8, MainViewModel.ValidateFolderScope);
    }

    private void AddPath(ObservableCollection<string> paths, string path, int limit, Action<string> validate)
    {
        try
        {
            validate(path);
            if (paths.Contains(path, StringComparer.OrdinalIgnoreCase)) return;
            if (paths.Count >= limit) { Validation.Text = "Se alcanzó el límite de selección."; return; }
            paths.Add(path);
            Validation.Text = "";
        }
        catch (Exception error) when (error is ArgumentException or IOException or UnauthorizedAccessException)
        {
            Validation.Text = "Elige una ruta local accesible sin enlaces ni redirecciones.";
        }
    }

    private void RemoveApplication(object sender, RoutedEventArgs e)
    {
        if (ApplicationList.SelectedItem is string item) draft.Applications.Remove(item);
    }

    private void RemoveFolder(object sender, RoutedEventArgs e)
    {
        if (FolderList.SelectedItem is string item) draft.Folders.Remove(item);
    }
}

internal sealed partial class SetupDraft(GuardianSettings settings, IReadOnlyList<SensorDiagnostic> diagnostics) : ObservableObject
{
    public IReadOnlyList<SensorDiagnostic> Diagnostics { get; } = diagnostics;
    public ObservableCollection<string> Applications { get; } = [];
    public ObservableCollection<string> Folders { get; } = [];

    [ObservableProperty] private bool enableEtw = settings.EnableEtw;
    [ObservableProperty] private bool enableSysmon = settings.EnableSysmon;
    [ObservableProperty] private bool keepFileNames = settings.KeepFileNames;
    [ObservableProperty] private bool omitApplicationNames = settings.OmitApplicationNames;
    [ObservableProperty] private bool startMonitoring = settings.StartMonitoring;
    [ObservableProperty] private string retention = settings.RetentionDays.ToString(CultureInfo.CurrentCulture);
    [ObservableProperty] private string capacity = settings.HistoryMiB.ToString(CultureInfo.CurrentCulture);
}
