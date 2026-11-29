using System.Diagnostics;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Guardian.Windows;

namespace Guardian.UI;

public sealed partial class OptimizerViewModel
{
    private readonly HashSet<string> gamingCloseList = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> aiCloseList = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<(int Pid, DateTime? Started), string> profileRequests = [];

    [ObservableProperty] private string gamingCloseSummary = "Sin aplicaciones en la lista.";
    [ObservableProperty] private string aiCloseSummary = "Sin aplicaciones en la lista.";
    [ObservableProperty] private string selectedProcessSummary = "Selecciona una aplicación en Memoria RAM.";

    partial void OnSelectedProcessChanged(OptimizerProcess? value) =>
        SelectedProcessSummary = value is { } app ? $"Aplicación seleccionada en Memoria RAM: {app.Name}." :
            "Selecciona una aplicación en Memoria RAM.";

    [RelayCommand]
    private void AddProfileApp(string profile)
    {
        if (Busy) return;
        if (SelectedProcess is not { Path: { } path } app ||
            !OptimizerApplications.IsProfileCandidate(app, GamingTarget, ProductivityTarget))
        {
            Status = "Selecciona en Memoria RAM una aplicación con ventana que puedas cerrar y que quede fuera de la carga de trabajo.";
            return;
        }
        var list = ProfileList(profile);
        if (list.Count >= 8 && !list.Contains(path))
        {
            Status = "El perfil admite hasta ocho aplicaciones durante esta sesión.";
            return;
        }
        list.Add(path);
        UpdateProfileLists();
        Status = $"Añadida a la lista de {profile}: {app.Name}.";
    }

    [RelayCommand]
    private void ClearProfileApps(string profile)
    {
        if (Busy) return;
        ProfileList(profile).Clear();
        closePlan.RemoveAll(app =>
        {
            var key = (app.Pid, app.Started);
            return profileRequests.TryGetValue(key, out string? owner) && owner == profile && profileRequests.Remove(key);
        });
        UpdateProfileLists();
        UpdatePlan();
        Status = $"Lista de {profile} vaciada. Se retiraron sus cierres preparados.";
    }

    [RelayCommand]
    private void PlanProfileApps(string profile)
    {
        if (Busy) return;
        if (lastProcessRead == 0 || Stopwatch.GetElapsedTime(lastProcessRead).TotalSeconds > 35)
        {
            StartSample();
            Status = "Actualizando las aplicaciones. Vuelve a preparar los cierres después de la siguiente muestra.";
            return;
        }
        var list = ProfileList(profile);
        int added = 0;
        foreach (var app in allProcesses.Where(p => p.Path is { } path && list.Contains(path)))
        {
            if (closePlan.Count >= 8) break;
            if (!OptimizerApplications.IsProfileCandidate(app, GamingTarget, ProductivityTarget) ||
                app.CpuPercent is null || app.CpuPercent > 5 || app.SustainedCpu > 5 ||
                closePlan.Any(a => a.Pid == app.Pid && a.Started == app.Started)) continue;
            closePlan.Add(app);
            profileRequests.Add((app.Pid, app.Started), profile);
            added++;
        }
        UpdatePlan();
        Status = $"{added:N0} {(added == 1 ? "cierre preparado" : "cierres preparados")}. Revisa la selección y confirma antes de ejecutarla.";
    }

    private HashSet<string> ProfileList(string profile) => profile == "Gaming" ? gamingCloseList : aiCloseList;

    private void UpdateProfileLists()
    {
        GamingCloseSummary = ListSummary(gamingCloseList);
        AiCloseSummary = ListSummary(aiCloseList);
    }

    private static string ListSummary(HashSet<string> list) => list.Count == 0 ? "Sin aplicaciones en la lista."
        : string.Join(Environment.NewLine, list.Order(StringComparer.OrdinalIgnoreCase).Select(Path.GetFileName));
}
