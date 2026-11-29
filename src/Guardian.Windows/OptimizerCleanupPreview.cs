using System.Security;
using Guardian.Core;


namespace Guardian.Windows;

public sealed record CleanupRecommendation(string Category, string Location, long? Bytes, string Reason,
    string Risk, string Status);

public static class OptimizerCleanupPreview
{
    private const FileAttributes Unsuitable = FileAttributes.Directory | FileAttributes.ReparsePoint |
        FileAttributes.Hidden | FileAttributes.System | FileAttributes.Offline | FileAttributes.ReadOnly |
        FileAttributes.Device | (FileAttributes)0x00440000;

    public static IReadOnlyList<CleanupRecommendation> Read(string localData, DateTime utcNow, CancellationToken token)
    {
        if (!Path.IsPathFullyQualified(localData)) throw new ArgumentException("Esta cuenta no ofrece un perfil local.");
        var rows = new List<CleanupRecommendation>();
        var old = utcNow.AddDays(-30);
        Inspect("Temporales antiguos del usuario", Path.Combine(localData, "Temp"), old,
            "Archivos .tmp o .temp con más de 30 días.", "Una aplicación puede seguir necesitando temporales; revísalos desde Windows.",
            path => Path.GetExtension(path).ToUpperInvariant() is ".TMP" or ".TEMP", false);
        Inspect("Informes de errores archivados", Path.Combine(localData, "Microsoft", "Windows", "WER", "ReportArchive"),
            old, "Informes WER archivados con más de 30 días.", "Al limpiarlos se pierde información para diagnosticar errores.",
            path => Path.GetFileName(path).Equals("Report.wer", StringComparison.OrdinalIgnoreCase), true);
        Inspect("Caché DirectX de sombreadores", Path.Combine(localData, "D3DSCache"), utcNow.AddDays(-7),
            "Caché regenerable de gráficos administrada por Windows.", "El primer arranque posterior puede volver a compilar sombreadores.",
            path => Path.GetExtension(path).ToUpperInvariant() is ".IDX" or ".VAL" or ".BIN", false);
        return rows;

        void Inspect(string category, string location, DateTime cutoff, string reason, string risk,
            Func<string, bool> allowed, bool reportFolders)
        {
            token.ThrowIfCancellationRequested();
            if (!Directory.Exists(location))
            {
                rows.Add(new(category, location, null, reason, risk, "Windows no expuso esta carpeta."));
                return;
            }
            int visited = 0;
            int found = 0;
            long bytes = 0;
            bool partial = false;
            try
            {
                using var scope = OptimizerFiles.OpenDirectory(location);
                foreach (var entry in Directory.EnumerateFileSystemEntries(location))
                {
                    token.ThrowIfCancellationRequested();
                    if (visited++ == 4_000)
                    {
                        partial = true;
                        break;
                    }
                    if (!reportFolders)
                    {
                        Count(entry);
                        continue;
                    }
                    if ((File.GetAttributes(entry) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != FileAttributes.Directory)
                        continue;
                    using var report = OptimizerFiles.OpenDirectory(entry);
                    Count(Path.Combine(entry, "Report.wer"));
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or SecurityException)
            {
                partial = true;
            }
            rows.Add(new(category, location, partial && found == 0 ? null : bytes, reason, risk,
                partial ? "Vista parcial · no se pudieron revisar todas las entradas." :
                $"{found:N0} {(found == 1 ? "candidato visible" : "candidatos visibles")} · revisión y limpieza en Windows."));

            void Count(string path)
            {
                if (!allowed(path) || VaultPaths.IsProtected(path)) return;
                try
                {
                    var file = OptimizerFiles.ReadPreview(path);
                    if (file.ModifiedUtc >= cutoff) return;
                    bytes += file.Bytes;
                    found++;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    if (e.InnerException is not System.ComponentModel.Win32Exception { NativeErrorCode: 2 or 32 or 33 })
                        partial = true;
                }
            }
        }
    }

    internal static bool IsSuitable(FileAttributes attributes) => (attributes & Unsuitable) == 0;
}
