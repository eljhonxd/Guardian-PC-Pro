using System.IO;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Guardian.Core;
using Microsoft.Win32;

namespace Guardian.UI;

public sealed record ApplicationTrends(IReadOnlyList<double?> Cpu, IReadOnlyList<double?> Memory,
    IReadOnlyList<double?> Traffic, IReadOnlyList<double?> Files, double MemoryMax, double TrafficMax, double FilesMax)
{
    public static ApplicationTrends Empty { get; } = new([], [], [], [], 1, 1, 1);
}

public sealed partial class MainViewModel
{
    [ObservableProperty] private ApplicationTrends selectedTrends = ApplicationTrends.Empty;
    [ObservableProperty] private SecurityEvent? selectedDefenderEvent;

    private void UpdateApplicationTrends(IReadOnlyList<ApplicationPerformance> samples)
    {
        var ordered = samples.Reverse().ToArray();
        var memory = ordered.Select(item => item.MemoryMiB).ToArray();
        var traffic = ordered.Select(item => item.Sent is not null && item.Received is not null
            ? (item.Sent + item.Received) / 1024d : null).ToArray();
        var files = ordered.Select(item => (double?)item.FileEvents).ToArray();
        SelectedTrends = new(ordered.Select(item => item.Cpu).ToArray(), memory, traffic, files,
            AxisMaximum(memory), AxisMaximum(traffic), AxisMaximum(files));
    }

    private static double AxisMaximum(IReadOnlyList<double?> points) =>
        Math.Max(1, Math.Ceiling(points.Count == 0 ? 0 : points.Max() ?? 0));

    [RelayCommand]
    private Task ExportApplicationReportAsync() => RunAsync(async () =>
    {
        if (SelectedWatched is not { } selected) { Feedback = "Selecciona primero una aplicación vigilada."; return; }
        string name = selected.Name;
        string image = selected.Executable;
        var dialog = new SaveFileDialog { Filter = "Informe local (*.txt)|*.txt", FileName = "Guardian-informe", DefaultExt = ".txt" };
        if (dialog.ShowDialog() != true) return;
        string path = dialog.FileName;
        ValidateExportPath(path, ".txt");

        var samples = appHistory.TryGetValue(image, out var buffer) ? buffer.ToArray() : [];
        bool duplicate = Watched.Count(item => item.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) > 1;
        int fileEntries = FileReads.Concat(auditBuffer).Distinct().Count(item =>
            image.Equals(item.ImagePath, StringComparison.OrdinalIgnoreCase));
        int sysmonEntries = sysmonBuffer.Count(item => image.Equals(item.Image, StringComparison.OrdinalIgnoreCase));
        var etw = kernel.Health;
        var auditStatusForReport = liveSources.AuditHealth;
        var sysmonStatusForReport = liveSources.SysmonHealth;
        var token = lifetime.Token;
        await Task.Run(async () =>
        {
            var history = duplicate ? [] : store.Query(new TimelineQuery(Limit: 50, ExactApplication: name, IncludeEvidence: false));
            string scope = duplicate
                ? "Omitido porque varias rutas vigiladas comparten el mismo nombre."
                : "Hasta 50 avisos por nombre visible. Los registros sin nombre quedan fuera y el nombre no identifica una instancia.";
            string report = ApplicationActivityReport.Format(name, DateTimeOffset.UtcNow, samples, history, scope,
                etw, auditStatusForReport, sysmonStatusForReport, fileEntries, sysmonEntries);
            await AtomicExport.WriteAsync(path, (stream, cancellation) => stream.WriteAsync(Encoding.UTF8.GetBytes(report), cancellation).AsTask(), token);
        }, token);
        Feedback = "Informe guardado en el equipo.";
    });

    private static void ValidateExportPath(string path, string extension)
    {
        EnsureLocalPath(path);
        if (!Path.GetExtension(path).Equals(extension, StringComparison.OrdinalIgnoreCase) ||
            Path.GetFileName(path).Contains(':') || !string.Equals(Path.GetFullPath(path), path, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException($"Elige un archivo local con extensión {extension}.");
        ValidatePhysicalPath(Path.GetDirectoryName(path)!);
        if (File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new ArgumentException("El destino es un enlace o una redirección.");
    }
}
