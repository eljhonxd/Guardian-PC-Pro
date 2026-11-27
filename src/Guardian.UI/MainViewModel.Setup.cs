using System.Globalization;

namespace Guardian.UI;

public sealed partial class MainViewModel
{
    private bool setupWorking;

    public bool NeedsFirstRun => initialized && !settings.SetupCompleted;
    public bool CanOpenSetup => initialized && !setupWorking && !closing && !syntheticActive && !maintenanceActive;
    public Guardian.Core.GuardianSettings SetupSettings => settings.SetupCompleted
        ? settings with { StartMonitoring = IsMonitoring } : settings;

    public Task ApplySetupAsync(SetupChoices? choices, bool automatic) => RunAsync(async () =>
    {
        if (!CanOpenSetup || choices is null && !automatic) return;
        setupWorking = true;
        try
        {
            var proposed = choices?.Settings ?? settings;
            await Task.Run(() => store.CompleteSetup(proposed, choices?.Applications ?? [], choices?.Folders ?? []),
                lifetime.Token);
            settings = proposed with { SetupCompleted = true };
            if (closing) return;
            if (sampling is not null) await StopSamplingAsync();
            Retention = settings.RetentionDays.ToString(CultureInfo.CurrentCulture);
            KeepFileNames = settings.KeepFileNames;
            LoadAdvancedPreferences();
            await LoadWatchedAsync();
            await ReloadFoldersAsync();
            await ReloadHistoryAsync();
            Status = "Monitorización en pausa";
            if (settings.StartMonitoring) StartSampling();
            UpdateDiagnostics();
        }
        finally { setupWorking = false; }
    });
}
