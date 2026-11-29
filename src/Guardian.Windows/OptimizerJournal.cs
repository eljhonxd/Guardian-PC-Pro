using System.Security.Cryptography;
using System.Text.Json;
using Guardian.Core;

namespace Guardian.Windows;

public sealed record OptimizationRecord(Guid Id, DateTimeOffset Date, string Action, string Motive,
    string Before, string After, string Result, FileRelocation? File = null, StartupChange? Startup = null,
    bool Complete = false, bool Reverted = false, long BytesRecovered = 0)
{
    public bool AvailableToRestore => !Reverted && (File is not null || Startup is not null);
}

public sealed class OptimizerJournal(string directory)
{
    private readonly IEventEvidenceProtection protection = new WindowsEvidenceProtection();

    public async Task SaveAsync(OptimizationRecord record, CancellationToken token)
    {
        LocalPathGuard.ValidateCreation(directory);
        Directory.CreateDirectory(directory);
        using var scope = OptimizerFiles.OpenDirectory(directory);
        string path = PathFor(record.Id);
        LocalPathGuard.ValidateCreation(path);
        byte[] data = protection.Protect(JsonSerializer.Serialize(record));
        await AtomicExport.WriteAsync(path, (stream, ct) => stream.WriteAsync(data, ct).AsTask(), token);
    }

    public async Task<(IReadOnlyList<OptimizationRecord> Records, int Skipped)> ReadAsync(CancellationToken token)
    {
        if (!Directory.Exists(directory)) return ([], 0);
        using var scope = OptimizerFiles.OpenDirectory(directory);
        var rows = new List<OptimizationRecord>();
        int skipped = 0;
        foreach (string path in Directory.EnumerateFiles(directory, "*.journal").Take(5_001))
        {
            token.ThrowIfCancellationRequested();
            try
            {
                LocalPathGuard.ValidateExisting(path);
                if (new FileInfo(path).Length > 128 * 1024)
                {
                    skipped++;
                    continue;
                }
                byte[] encoded = await File.ReadAllBytesAsync(path, token).ConfigureAwait(false);
                string json = protection.Unprotect(encoded);
                if (JsonSerializer.Deserialize<OptimizationRecord>(json) is { } record &&
                    PathFor(record.Id).Equals(path, StringComparison.OrdinalIgnoreCase)) rows.Add(record);
                else skipped++;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or
                CryptographicException or JsonException) { skipped++; }
        }
        return (rows.OrderByDescending(r => r.Date).ToArray(), skipped);
    }

    private string PathFor(Guid id) => Path.Combine(directory, $"{id:N}.journal");
}
