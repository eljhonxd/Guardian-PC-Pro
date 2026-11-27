using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Guardian.Infrastructure;
using Guardian.Network;
using Guardian.Processes;

namespace Guardian.UI;

public sealed partial class MainViewModel
{
    [ObservableProperty] private IReadOnlyList<SyntheticResult> syntheticResults = [];
    [ObservableProperty] private string syntheticStatus = "Pruebas sintéticas sin iniciar.";

    [RelayCommand(IncludeCancelCommand = true)]
    private Task RunSyntheticTestsAsync(CancellationToken cancellationToken) => RunAsync(async () =>
    {
        if (closing || syntheticActive || maintenanceActive || setupWorking) return;
        if (MessageBox.Show("El asistente pausa brevemente la monitorización, usa un archivo temporal inocuo y abre una conexión que permanece en este equipo. Los resultados aparecen solo en Pruebas sintéticas.",
            "Iniciar pruebas sintéticas", MessageBoxButton.OKCancel, MessageBoxImage.Information, MessageBoxResult.Cancel) != MessageBoxResult.OK) return;
        bool resume = IsMonitoring;
        syntheticActive = true;
        SyntheticResults = [];
        SyntheticStatus = "Ejecutando pruebas sintéticas en un ámbito aislado…";
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token, cancellationToken);
        try
        {
            if (resume) await StopSamplingAsync();
            var tests = new SyntheticDiagnostics(new ProcessSensor(), new NetworkSensor());
            SyntheticResults = await Task.Run(() => tests.RunAsync(linked.Token), linked.Token);
            SyntheticStatus = $"{SyntheticResults.Count(test => test.Passed)} de {SyntheticResults.Count} señales sintéticas comprobadas.";
        }
        catch (OperationCanceledException) when (linked.IsCancellationRequested)
        {
            SyntheticStatus = "Pruebas sintéticas canceladas.";
        }
        catch
        {
            SyntheticStatus = "Las pruebas sintéticas no se completaron.";
            throw;
        }
        finally
        {
            syntheticActive = false;
            if (resume && !closing && initialized) StartSampling();
        }
    });
}
