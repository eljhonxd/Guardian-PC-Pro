namespace Guardian.Core;

public sealed record StorageItem(string Path, long Bytes, DateTime ModifiedUtc);
public sealed record StorageGroup(string Name, long Bytes);
public sealed record DuplicateGroup(string Sha256, long Bytes, IReadOnlyList<string> Paths);
public sealed record StorageScan(IReadOnlyList<StorageItem> LargeFiles, IReadOnlyList<StorageGroup> Folders,
    IReadOnlyList<StorageGroup> Categories, IReadOnlyList<DuplicateGroup> Duplicates,
    int Examined, int Skipped, bool Limited);

public static class StorageExplorer
{
    public static async Task<StorageScan> ScanAsync(string root, bool duplicates,
        Func<StorageItem, CancellationToken, Task<string?>> hash, CancellationToken token,
        int entryLimit = 50_000, long hashByteLimit = 2L * 1024 * 1024 * 1024,
        Func<string, IDisposable>? openDirectory = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(entryLimit);
        ArgumentOutOfRangeException.ThrowIfNegative(hashByteLimit);
        token.ThrowIfCancellationRequested();
        LocalPathGuard.ValidateExisting(root);
        if (VaultPaths.IsProtected(root)) throw new ArgumentException("Esta ubicación está reservada para Guardian Vault.");
        var entries = new List<StorageItem>();
        var categories = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        var folders = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        var pending = new Stack<string>();
        pending.Push(root);
        int examined = 0;
        int skipped = 0;
        bool limited = false;
        while (pending.TryPop(out string? dir) && !limited)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                LocalPathGuard.ValidateExisting(dir);
                using var scope = openDirectory?.Invoke(dir);
                foreach (var path in Directory.EnumerateFileSystemEntries(dir))
                {
                    token.ThrowIfCancellationRequested();
                    if (examined == entryLimit)
                    {
                        limited = true;
                        break;
                    }
                    examined++;
                    try
                    {
                        if (VaultPaths.IsProtected(path))
                        {
                            skipped++;
                            continue;
                        }
                        var attributes = File.GetAttributes(path);
                        if ((attributes & (FileAttributes.ReparsePoint | FileAttributes.Offline |
                            FileAttributes.System | FileAttributes.Device | FileAttributes.Hidden |
                            (FileAttributes)0x00440000)) != 0)
                        {
                            skipped++;
                            continue;
                        }
                        if (attributes.HasFlag(FileAttributes.Directory))
                        {
                            pending.Push(path);
                            continue;
                        }
                        var file = new FileInfo(path);
                        var item = new StorageItem(path, file.Length, file.LastWriteTimeUtc);
                        entries.Add(item);
                        string relative = Path.GetRelativePath(root, path);
                        int separator = relative.IndexOf(Path.DirectorySeparatorChar);
                        Add(folders, separator >= 0 ? relative[..separator] : "Archivos de la carpeta raíz", item.Bytes);
                        string extension = Path.GetExtension(path);
                        Add(categories, extension.Length == 0 ? "Sin extensión" : extension.ToLowerInvariant(), item.Bytes);
                    }
                    catch (Exception error) when (error is IOException or UnauthorizedAccessException) { skipped++; }
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException) { skipped++; }
        }

        var matches = new List<DuplicateGroup>();
        long remaining = hashByteLimit;
        if (duplicates)
            foreach (var size in entries.Where(e => e.Bytes > 0).GroupBy(e => e.Bytes).Where(g => g.Count() > 1))
            {
                var digests = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
                foreach (var entry in size)
                {
                    token.ThrowIfCancellationRequested();
                    if (entry.Bytes > remaining)
                    {
                        limited = true;
                        continue;
                    }
                    remaining -= entry.Bytes;
                    string? digest = await hash(entry, token).ConfigureAwait(false);
                    if (digest is null)
                    {
                        skipped++;
                        continue;
                    }
                    if (!digests.TryGetValue(digest, out var paths)) digests.Add(digest, paths = []);
                    paths.Add(entry.Path);
                }
                matches.AddRange(digests.Where(d => d.Value.Count > 1)
                    .Select(d => new DuplicateGroup(d.Key, size.Key, d.Value)));
            }

        return new(entries.OrderByDescending(e => e.Bytes).Take(200).ToArray(),
            Rank(folders), Rank(categories), matches.OrderByDescending(d => d.Bytes).Take(200).ToArray(),
            examined, skipped, limited);
    }

    private static void Add(Dictionary<string, long> totals, string key, long bytes) =>
        totals[key] = totals.GetValueOrDefault(key) + bytes;

    private static StorageGroup[] Rank(Dictionary<string, long> totals) =>
        totals.OrderByDescending(e => e.Value).Take(100).Select(e => new StorageGroup(e.Key, e.Value)).ToArray();
}
