using System.IO;
using System.Net;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Guardian.Core;
using Guardian.Windows;
using Microsoft.Win32;

namespace Guardian.UI;

public sealed partial class MainViewModel
{
    private BurstExclusions burstExclusions = BurstExclusions.Empty;
    private string? referenceScope;
    private IReadOnlyList<FirewallRuleInfo> loadedFirewallRules = [];

    [ObservableProperty] private string referenceText = "";
    [ObservableProperty] private string referenceStatus = "Selecciona una aplicación y carga o prepara su referencia.";
    [ObservableProperty] private string excludedFolders = "";
    [ObservableProperty] private string excludedExtensions = "";
    [ObservableProperty] private string firewallRuleFilter = "";
    [ObservableProperty] private string firewallRuleStatus = "Consulta manual de reglas visibles en Windows.";
    [ObservableProperty] private IReadOnlyList<FirewallRuleInfo> firewallRules = [];

    [RelayCommand]
    private Task LoadConnectionReferenceAsync() => RunAsync(async () =>
    {
        if (SelectedWatched is not { } selected) { Feedback = "Selecciona una aplicación."; return; }
        var saved = await Task.Run(store.GetConnectionReferences, lifetime.Token);
        if (!string.Equals(selected.Executable, SelectedWatched?.Executable, StringComparison.OrdinalIgnoreCase)) return;
        var reference = saved.FirstOrDefault(item => string.Equals(item.Executable, selected.Executable, StringComparison.OrdinalIgnoreCase));
        referenceScope = selected.Executable;
        ReferenceText = string.Join(Environment.NewLine, reference?.Endpoints ?? []);
        ReferenceStatus = $"Referencia de {selected.Name}. Cada línea contiene una IP y su puerto.";
    });

    [RelayCommand]
    private void CaptureConnectionReference()
    {
        if (SelectedWatched is not { } selected) { Feedback = "Selecciona una aplicación."; return; }
        referenceScope = selected.Executable;
        var endpoints = new HashSet<string>(StringComparer.Ordinal);
        foreach (var row in AppConnections)
        {
            if (endpoints.Count == 50) break;
            if (row.State == "Establecida" && row.OwnerStartedUtc.HasValue &&
                ConnectionReference.TryEndpoint(row.RemoteEndpoint, out var endpoint) && !IPAddress.IsLoopback(endpoint.Address))
                endpoints.Add(endpoint.ToString());
        }
        ReferenceText = string.Join(Environment.NewLine, endpoints);
        ReferenceStatus = $"Borrador de {selected.Name}. Revisa los destinos antes de guardarlo.";
    }

    [RelayCommand]
    private Task SaveConnectionReferenceAsync() => RunAsync(async () =>
    {
        if (SelectedWatched is not { } selected || !string.Equals(referenceScope, selected.Executable, StringComparison.OrdinalIgnoreCase))
        {
            Feedback = "Carga o prepara primero la referencia de la aplicación seleccionada.";
            return;
        }
        var endpoints = ConnectionReference.Parse(ReferenceText);
        var notice = endpoints.Length switch
        {
            0 => "Referencia desactivada",
            1 => "1 destino en la referencia",
            _ => $"{endpoints.Length} destinos en la referencia"
        };
        await Task.Run(() => store.SetConnectionReference(selected.Executable, endpoints), lifetime.Token);
        ReferenceStatus = $"{selected.Name} · {notice}.";
    });

    private async Task LoadAlertOptionsAsync()
    {
        burstExclusions = await Task.Run(store.GetBurstExclusions, lifetime.Token);
        ExcludedFolders = string.Join(Environment.NewLine, burstExclusions.Directories);
        ExcludedExtensions = string.Join(", ", burstExclusions.Extensions);
    }

    [RelayCommand]
    private void ChooseExcludedFolder()
    {
        var dialog = new OpenFolderDialog { Title = "Añadir una subcarpeta a las exclusiones del detector" };
        if (dialog.ShowDialog() != true) return;
        string path = Path.TrimEndingDirectorySeparator(dialog.FolderName);
        ExcludedFolders = string.Join(Environment.NewLine, Entries(ExcludedFolders).Append(path).Distinct(StringComparer.OrdinalIgnoreCase));
    }

    [RelayCommand]
    private Task SaveBurstExclusionsAsync() => RunAsync(async () =>
    {
        var paths = Entries(ExcludedFolders).Select(path => Path.TrimEndingDirectorySeparator(path)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var extensions = ExcludedExtensions.Split([',', ';', '\n', '\r'],
            StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (paths.Length > 20 || extensions.Length > 20)
            throw new ArgumentException("Se permiten hasta 20 subcarpetas y 20 extensiones.");
        foreach (string path in paths)
        {
            ValidateFolderScope(path);
            if (!MonitoredFolders.Any(root => !path.Equals(root, StringComparison.OrdinalIgnoreCase) &&
                BurstExclusions.IsInside(path, root, StringComparison.OrdinalIgnoreCase)))
                throw new ArgumentException("Usa subcarpetas dentro de una carpeta monitorizada.");
        }
        if (extensions.Any(ext => ext.Length is < 2 or > 32 || ext[0] != '.' ||
            ext[1..].Any(ch => !char.IsAsciiLetterOrDigit(ch) && ch is not ('_' or '-'))))
            throw new ArgumentException("Escribe extensiones simples con punto, por ejemplo .tmp, .bak.");

        var saved = new BurstExclusions(paths, extensions);
        await Task.Run(() => store.SaveBurstExclusions(saved), lifetime.Token);
        burstExclusions = saved;
        monitor.ResetFileAlerts();
        Feedback = "Exclusiones del detector guardadas.";
    });

    private static IEnumerable<string> Entries(string text) =>
        text.Split(['\n', '\r'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    [RelayCommand]
    private Task ReadFirewallRulesAsync() => RunAsync(async () =>
    {
        var result = await Task.Run(() => inventory.ReadFirewallRules(lifetime.Token), lifetime.Token);
        loadedFirewallRules = result.Data;
        FirewallRuleStatus = $"{Present("Reglas visibles", result)} · {loadedFirewallRules.Count} obtenidas.";
        ApplyFirewallRuleFilter();
    });

    partial void OnFirewallRuleFilterChanged(string value) => ApplyFirewallRuleFilter();

    private void ApplyFirewallRuleFilter() => FirewallRules = string.IsNullOrWhiteSpace(FirewallRuleFilter)
        ? loadedFirewallRules
        : loadedFirewallRules.Where(rule => ObservationFilters.Matches(FirewallRuleFilter, rule.Name,
            rule.Application, rule.Direction, rule.Action, rule.Status, rule.Profiles, rule.Protocol)).ToArray();
}
