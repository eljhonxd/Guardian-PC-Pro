using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.Input;
using Guardian.Core;
using Guardian.Windows;

namespace Guardian.UI;

public sealed partial class OptimizerViewModel
{
    [RelayCommand]
    private void PlanClose()
    {
        if (Busy) return;
        if (SelectedProcess is not { CanClose: true } app)
        {
            Status = "Selecciona una aplicación de tu sesión que tenga una ventana y admita cierre normal.";
            return;
        }
        if (closePlan.Count < 8 && !closePlan.Any(p => p.Pid == app.Pid && p.Started == app.Started))
            closePlan.Add(app);
        UpdatePlan();
    }

    [RelayCommand]
    private void PlanCleanup()
    {
        if (!Busy && SelectedCleanup is { } file)
        {
            pendingFile = file;
            UpdatePlan();
        }
    }

    [RelayCommand]
    private void PlanStartup()
    {
        if (Busy) return;
        if (SelectedStartup?.Change is not { } startup)
        {
            Status = "Para esta entrada, utiliza la página de aplicaciones de inicio de Windows.";
            return;
        }
        pendingStartup = startup;
        UpdatePlan();
    }

    [RelayCommand]
    private void ClearPlan()
    {
        if (!Busy) ClearPlanCore();
    }

    private void ClearPlanCore()
    {
        closePlan.Clear();
        profileRequests.Clear();
        pendingFile = null;
        pendingStartup = null;
        UpdatePlan();
    }

    private void UpdatePlan()
    {
        List<string> parts = closePlan.Select(p => $"Solicitar cierre normal de {p.Name} (PID {p.Pid}).").ToList();
        if (pendingFile is { } file) parts.Add($"Apartar {file.Path} ({Bytes(file.Bytes)}). Podrás restaurarlo desde el historial.");
        if (pendingStartup is { } startup) parts.Add($"Retirar «{startup.Name}» del inicio del usuario. Podrás restaurarlo.");
        Planned = parts.Count == 0 ? "Ninguna acción seleccionada." : string.Join(Environment.NewLine, parts);
    }

    [RelayCommand]
    private Task AnalyzeAndOptimizeAsync() => RunAsync(async token =>
    {
        var before = await MeasureAsync(token);
        Apply(before);
        Report = $"Medición a las {before.Sample.Time.LocalDateTime:T}. RAM disponible: {Bytes(before.Sample.RamAvailable)}." +
            (Findings.Count == 0 ? " Las muestras actuales no sustentan una recomendación urgente." :
                $"{Environment.NewLine}{string.Join(Environment.NewLine, Findings.Select(f => $"{f.Evidence} {f.Action}"))}");
        if (closePlan.Count == 0 && pendingFile is null && pendingStartup is null)
        {
            Status = "Análisis actualizado. Puedes seleccionar acciones en Memoria, Limpieza o Inicio.";
            return;
        }

        var prompt = $"{Planned}\n\nGuarda tu trabajo antes de solicitar el cierre de una aplicación. " +
            "Apartar un temporal conserva su contenido y no recupera espacio todavía.";
        if (!Confirm(prompt, "Confirmar optimización")) return;
        token.ThrowIfCancellationRequested();

        List<(OptimizationRecord Record, string Outcome, long Recovered)> results = [];
        bool cancelled = false;
        try
        {
            foreach (var app in closePlan)
                results.Add(await PerformAsync(NewRecord($"Cierre de {app.Name}", "Cierre normal confirmado por el usuario",
                    $"PID {app.Pid}; memoria privada {Bytes((ulong?)app.PrivateBytes)}"), async () =>
                {
                    if (VaultOperationActive?.Invoke() == true)
                        return "El cierre se omitió durante la operación de Guardian Vault.";
                    bool protectedCheck = profileRequests.ContainsKey((app.Pid, app.Started)) || QuietPresentation;
                    if (protectedCheck && !OptimizerApplications.IsProfileCandidate(app, GamingTarget, ProductivityTarget))
                        return "Guardian conservó la aplicación porque coincide con una carga de trabajo protegida.";
                    ClosingApplication = true;
                    try
                    {
                        if (!await Task.Run(() => OptimizerApplications.RequestClose(app, protectedCheck)))
                            return "No se efectuó el cierre. Revisa la actividad reciente, los permisos y la identidad de la aplicación.";
                        await Task.Delay(850);
                        return StillRunning(app)
                            ? "Solicitud enviada. La aplicación sigue abierta o requiere guardar su trabajo."
                            : "Windows dejó de informar esa instancia después de solicitar el cierre.";
                    }
                    finally { ClosingApplication = false; }
                }, token));
            if (pendingFile is { } file)
            {
                var move = cleanup.Plan(file);
                results.Add(await PerformAsync(NewRecord("Apartar temporal", "Temporal propio antiguo elegido en la vista previa",
                    file.Path, file: move), () => Task.Run(() =>
                {
                    cleanup.Move(move);
                    return "Archivo apartado. Espacio recuperado: 0 bytes. Puede restaurarse.";
                }), token));
            }
            if (pendingStartup is { } startup)
                results.Add(await PerformAsync(NewRecord("Retirar entrada de inicio", "Cambio individual solicitado",
                    "Entrada presente en HKCU Run", startup: startup), () => Task.Run(() =>
                {
                    applications.ChangeStartup(startup, restore: false);
                    return "Entrada del usuario retirada. La restauración no sobrescribe valores.";
                }), token));
        }
        catch (OperationCanceledException) { cancelled = true; }

        OptimizerReading? after = lifetime.IsCancellationRequested ? null : await MeasureAsync(lifetime.Token);
        string measurement = FormatComparison(before.Sample, after?.Sample);
        foreach (var item in results)
            await journal.SaveAsync(item.Record with { After = measurement, Result = item.Outcome, Complete = true,
                BytesRecovered = item.Recovered }, CancellationToken.None);

        Report += $"{Environment.NewLine}{measurement}{Environment.NewLine}" +
            string.Join(Environment.NewLine, results.Select(i => $"{i.Record.Action}. {i.Outcome}"));
        ClearPlanCore();
        if (!lifetime.IsCancellationRequested)
        {
            if (after is not null) Apply(after);
            await RefreshHistoryCoreAsync(lifetime.Token);
            CleanupRows = await Task.Run(() => cleanup.Inspect(lifetime.Token), lifetime.Token);
            StartupRows = await Task.Run(applications.ReadStartup, lifetime.Token);
            Status = cancelled ? "Se cancelaron las acciones que aún no habían empezado." : "Optimización finalizada. Consulta el resultado de cada acción.";
        }
    });

    private static bool StillRunning(OptimizerProcess app)
    {
        try
        {
            using var process = System.Diagnostics.Process.GetProcessById(app.Pid);
            return !process.HasExited && process.StartTime.ToUniversalTime() == app.Started;
        }
        catch (ArgumentException) { return false; }
        catch (Exception error) when (Expected(error)) { return true; }
    }

    private Task<OptimizerReading> MeasureAsync(CancellationToken token) =>
        Task.Run(() => (sensors ??= new OptimizerSensors()).Read(token), token);

    private static OptimizationRecord NewRecord(string action, string motive, string before,
        FileRelocation? file = null, StartupChange? startup = null) =>
        new(Guid.NewGuid(), DateTimeOffset.UtcNow, action, motive, before, "", "Acción preparada. Comprueba su estado antes de restaurar.",
            file, startup);

    private async Task<(OptimizationRecord Record, string Outcome, long Recovered)> PerformAsync(
        OptimizationRecord record, Func<Task<string>> action, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        await journal.SaveAsync(record, token);
        try
        {
            string outcome = await action();
            return (record, outcome, 0);
        }
        catch (Exception error) when (Expected(error))
        {
            // Keep the prepared record so a partially completed Windows operation can still be reconciled.
            return (record, $"Windows no confirmó la acción. {error.Message}", 0);
        }
    }

    [RelayCommand]
    private Task RestoreAsync() => RunAsync(async token =>
    {
        if (SelectedRecord is not { AvailableToRestore: true } record) return;
        if (!Confirm($"Restaurar «{record.Action}». Los datos actuales se conservarán si ya existe un reemplazo.",
                "Confirmar restauración")) return;
        token.ThrowIfCancellationRequested();
        await Task.Run(() =>
        {
            if (record.File is { } file) cleanup.Move(file, restoring: true);
            if (record.Startup is { } startup) applications.ChangeStartup(startup, restore: true);
        }, CancellationToken.None);
        await journal.SaveAsync(record with { Reverted = true, Complete = true,
            Result = "Restauración confirmada por Windows." }, CancellationToken.None);
        await RefreshHistoryCoreAsync(lifetime.Token);
        Status = "Restauración completada.";
    });

    [RelayCommand]
    private Task PurgeAsync() => RunAsync(async token =>
    {
        if (SelectedRecord is not { AvailableToRestore: true, File: { } file } record) return;
        if (!Confirm($"Eliminar definitivamente este temporal propio apartado ({Bytes(file.Candidate.Bytes)}). " +
            "Windows no podrá recuperarlo desde Guardian ni desde la papelera.", "Confirmar eliminación permanente")) return;
        token.ThrowIfCancellationRequested();
        var before = await MeasureAsync(token);
        string root = Path.GetPathRoot(file.RecoveryPath)!;
        var drive = OptimizerSensors.ReadDrives().FirstOrDefault(d => d.Name == root);
        long removed = await Task.Run(() => cleanup.Purge(file), CancellationToken.None);
        OptimizerReading? after = lifetime.IsCancellationRequested ? null : await MeasureAsync(lifetime.Token);
        var afterDrive = OptimizerSensors.ReadDrives().FirstOrDefault(d => d.Name == root);
        string free = drive is not null && afterDrive is not null
            ? $" Espacio disponible en {root}: {Bytes(drive.Free)} → {Bytes(afterDrive.Free)}. Puede variar por otra actividad."
            : " Espacio libre de la unidad no disponible.";
        string result = $"Eliminación permanente. Tamaño lógico retirado: {Bytes(removed)}.{free}";
        string comparison = FormatComparison(before.Sample, after?.Sample);
        await journal.SaveAsync(record with { Reverted = true, Complete = true, BytesRecovered = removed,
            After = comparison, Result = result }, CancellationToken.None);
        Report = $"{result}{Environment.NewLine}{comparison}";
        await RefreshHistoryCoreAsync(lifetime.Token);
        Status = result;
    });

    private static string FormatComparison(OptimizerSample before, OptimizerSample? after) =>
        $"Antes → después. RAM disponible: {Bytes(before.RamAvailable)} → {Bytes(after?.RamAvailable)}. " +
        $"CPU: {Percent(before.Cpu)} → {Percent(after?.Cpu)}. " +
        $"Memoria comprometida: {Bytes(before.Committed)} → {Bytes(after?.Committed)}. " +
        $"Lecturas de paginación: {Number(before.PageReads, " lect/s")} → {Number(after?.PageReads, " lect/s")}. " +
        "Dos instantes no atribuyen por sí solos un cambio de rendimiento.";

    private static bool Confirm(string prompt, string title) =>
        MessageBox.Show(Application.Current.MainWindow, prompt, title, MessageBoxButton.YesNo,
            MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;
}
