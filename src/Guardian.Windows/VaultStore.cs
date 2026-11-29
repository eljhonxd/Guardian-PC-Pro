using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Guardian.Core;

namespace Guardian.Windows;

public sealed record VaultLocation(string Path, long? Bytes)
{
    public string Code => System.IO.Path.GetFileNameWithoutExtension(Path);
}

public sealed record VaultFile(Guid Batch, Guid Id, string Name, long Bytes, string Sha256, bool Directory);
public sealed record VaultContents(string Name, IReadOnlyList<VaultFile> Files, bool Recovery);

public sealed partial class VaultStore(string directory, string? helper = null)
{
    private const string PasswordFile = "password.age";
    private const string RecoveryFile = "recovery.age";
    private const string NameFile = "name.age";
    private const string IndexFile = "index.age";
    private const string CatalogFile = "catalog.age";
    private const int MaxFiles = 5_000;
    private const int MaxBatches = 128;
    private const int MaxIndex = 4 * 1024 * 1024;
    private static readonly JsonSerializerOptions JsonOptions = new() { MaxDepth = 8 };
    private readonly VaultAge age = new(helper ?? Path.Combine(AppContext.BaseDirectory, "GuardianVaultEngine.exe"));
    public bool Available => age.Available;

    public IReadOnlyList<VaultInterruptedExport> FindInterruptedExports(CancellationToken token) =>
        OperatingSystem.IsWindows() ? VaultExportRecovery.Find(directory, token) : [];

    public IReadOnlyList<VaultLocation> List(CancellationToken token)
    {
        if (!Directory.Exists(directory)) return [];
        using var scope = LockPath(directory);
        var locations = new List<VaultLocation>();
        foreach (string path in System.IO.Directory.EnumerateDirectories(directory, "*" + VaultPaths.VaultExtension).Take(MaxBatches))
        {
            token.ThrowIfCancellationRequested();
            if (!IsVaultName(path)) continue;
            long? size = null;
            try
            {
                using var vault = LockPath(path);
                var layout = ReadLayout(path, token);
                size = layout.Sum(x => GetLength(x));
            }
            catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException) { }
            locations.Add(new(path, size));
        }
        return locations.OrderBy(l => l.Code, StringComparer.Ordinal).ToArray();
    }

    public static byte[] NewRecoveryCode()
    {
        byte[] random = RandomNumberGenerator.GetBytes(32);
        try
        {
            byte[] text = new byte[64];
            const string digits = "0123456789ABCDEF";
            for (int i = 0; i < random.Length; i++)
            {
                text[2 * i] = (byte)digits[random[i] >> 4];
                text[2 * i + 1] = (byte)digits[random[i] & 0x0F];
            }
            return text;
        }
        finally { Erase(random); }
    }

    public async Task<VaultLocation> CreateAsync(string name, byte[] password, byte[]? recovery, CancellationToken token)
    {
        CheckPassword(password);
        if (name.Trim().Length is < 1 or > 80 || name.Any(char.IsControl))
            throw new ArgumentException("Escribe un nombre de bóveda de 1 a 80 caracteres.");
        PrepareRoot();
        using var scope = LockPath(directory);
        CheckSpace(directory, 1024 * 1024);
        string target = Path.Combine(directory, Guid.NewGuid().ToString("N") + VaultPaths.VaultExtension);
        string stage = Stage(directory);
        byte[] identity = [];
        bool published = false;
        try
        {
            identity = await age.GenerateAsync(token).ConfigureAwait(false);
            RequireIdentity(identity);
            await WriteSmallAsync(Path.Combine(stage, PasswordFile), "wrap", password, identity, token).ConfigureAwait(false);
            await ConfirmWrapAsync(Path.Combine(stage, PasswordFile), password, identity, token).ConfigureAwait(false);
            if (recovery is not null)
            {
                await WriteSmallAsync(Path.Combine(stage, RecoveryFile), "wrap", recovery, identity, token).ConfigureAwait(false);
                await ConfirmWrapAsync(Path.Combine(stage, RecoveryFile), recovery, identity, token).ConfigureAwait(false);
            }
            await WriteSmallAsync(Path.Combine(stage, NameFile), "seal", identity, Encoding.UTF8.GetBytes(name.Trim()), token).ConfigureAwait(false);
            await WriteCatalogAsync(stage, identity, [], replace: false, token).ConfigureAwait(false);
            if (await ReadNameAsync(stage, identity, token).ConfigureAwait(false) != name.Trim())
                throw new InvalidDataException("El nombre cifrado no coincide tras verificarlo.");
            token.ThrowIfCancellationRequested();
            System.IO.Directory.Move(stage, target);
            published = true;
            return new(target, null);
        }
        finally
        {
            Erase(identity);
            if (!published) RemoveStage(stage);
        }
    }

    public async Task<byte[]> UnlockAsync(VaultLocation vault, byte[] secret, bool recovery, CancellationToken token)
    {
        using var scope = LockPath(vault.Path);
        string wrap = Path.Combine(vault.Path, recovery ? RecoveryFile : PasswordFile);
        if (recovery && !File.Exists(wrap)) throw new InvalidDataException("Esta bóveda no dispone de clave de recuperación.");
        byte[] identity = await ReadSmallAsync(wrap, "unwrap", secret, 128, token).ConfigureAwait(false);
        try
        {
            RequireIdentity(identity);
            _ = await ReadNameAsync(vault.Path, identity, token).ConfigureAwait(false);
            return identity;
        }
        catch
        {
            Erase(identity);
            throw;
        }
    }

    public async Task ChangePasswordAsync(VaultLocation vault, byte[] identity, byte[] password, CancellationToken token)
    {
        CheckPassword(password);
        using var scope = LockPath(vault.Path);
        using var write = LockWrites(vault.Path);
        _ = await ReadNameAsync(vault.Path, identity, token).ConfigureAwait(false);
        string final = Path.Combine(vault.Path, PasswordFile);
        using (OpenSource(final)) { } // Refuse redirected or non-regular password files.
        string stage = Path.Combine(vault.Path, $"password-{Guid.NewGuid():N}.age");
        try
        {
            await WriteSmallAsync(stage, "wrap", password, identity, token).ConfigureAwait(false);
            await ConfirmWrapAsync(stage, password, identity, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            File.Replace(stage, final, null);
        }
        finally { TryDelete(stage); }
    }

    public async Task<VaultContents> ReadAsync(VaultLocation vault, byte[] identity, CancellationToken token)
    {
        using var scope = LockPath(vault.Path);
        return await ReadContentsAsync(vault.Path, identity, token).ConfigureAwait(false);
    }

    private async Task<VaultContents> ReadContentsAsync(string root, byte[] identity, CancellationToken token)
    {
        string name = await ReadNameAsync(root, identity, token).ConfigureAwait(false);
        var items = new List<VaultFile>();
        foreach (Guid batchId in await ReadCatalogAsync(root, identity, token).ConfigureAwait(false))
        {
            string batch = Path.Combine(root, batchId.ToString("N"));
            if (!Directory.Exists(batch)) throw new InvalidDataException("Falta un lote que estaba confirmado.");

            token.ThrowIfCancellationRequested();
            using var scope = LockPath(batch);
            byte[] json = await ReadSmallAsync(Path.Combine(batch, IndexFile), "open", identity, MaxIndex, token)
                .ConfigureAwait(false);
            try
            {
                var records = JsonSerializer.Deserialize<VaultFile[]>(json, JsonOptions)
                    ?? throw new InvalidDataException("El índice está vacío.");
                ValidateBatch(records, batchId);
                if (items.Count + records.Length > MaxFiles)
                    throw new InvalidDataException("El índice supera el límite de archivos de la bóveda.");
                var expected = records.Where(r => !r.Directory).Select(r => Path.GetFileName(Blob(batch, r.Id)))
                    .Append(IndexFile).ToHashSet(StringComparer.OrdinalIgnoreCase);
                foreach (string path in System.IO.Directory.EnumerateFileSystemEntries(batch).Take(MaxFiles + 2))
                {
                    token.ThrowIfCancellationRequested();
                    if (!expected.Remove(Path.GetFileName(path))) throw new InvalidDataException("Hay una entrada inesperada en el lote.");
                }
                if (expected.Count != 0) throw new InvalidDataException("Falta un archivo cifrado del lote.");
                items.AddRange(records);
            }
            finally { Erase(json); }
        }
        return new(name, items, File.Exists(Path.Combine(root, RecoveryFile)));
    }

    private async Task<Guid[]> ReadCatalogAsync(string root, byte[] key, CancellationToken token)
    {
        byte[] json = await ReadSmallAsync(Path.Combine(root, CatalogFile), "open", key, 8192, token).ConfigureAwait(false);
        try
        {
            var entries = JsonSerializer.Deserialize<Guid[]>(json, JsonOptions);
            if (entries is null || entries.Length > MaxBatches || entries.Contains(Guid.Empty) ||
                entries.Distinct().Count() != entries.Length)
                throw new InvalidDataException("El catálogo cifrado no es compatible.");
            return entries;
        }
        finally { Erase(json); }
    }

    private async Task WriteCatalogAsync(string root, byte[] key, Guid[] batches, bool replace, CancellationToken token)
    {
        string path = Path.Combine(root, CatalogFile);
        string stage = Path.Combine(root, $"catalog-{Guid.NewGuid():N}.age");
        byte[] json = JsonSerializer.SerializeToUtf8Bytes(batches, JsonOptions);
        try
        {
            await WriteSmallAsync(stage, "seal", key, json, token).ConfigureAwait(false);
            byte[] check = await ReadSmallAsync(stage, "open", key, 8192, token).ConfigureAwait(false);
            try
            {
                if (!json.AsSpan().SequenceEqual(check)) throw new InvalidDataException("No coincide el catálogo verificado.");
            }
            finally { Erase(check); }
            token.ThrowIfCancellationRequested();
            if (replace) File.Replace(stage, path, null);
            else File.Move(stage, path);
        }
        finally { TryDelete(stage); Erase(json); }
    }

    private static void ValidateBatch(IReadOnlyList<VaultFile> files, Guid batch)
    {
        if (files.Count is < 1 or > MaxFiles) throw new InvalidDataException("Número de archivos fuera de rango.");
        var names = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        var ids = new HashSet<Guid>();
        foreach (var item in files)
        {
            if (item is null || item.Name is null || item.Sha256 is null || item.Batch != batch || item.Id == Guid.Empty ||
                !ids.Add(item.Id) || item.Bytes < 0 || (item.Directory
                    ? item.Bytes != 0 || item.Sha256.Length != 0
                    : item.Sha256.Length != 64 || !item.Sha256.All(Uri.IsHexDigit)))
                throw new InvalidDataException("El índice contiene datos incompatibles.");
            VaultPaths.Segments(item.Name);
            if (!names.TryAdd(item.Name.Normalize(), item.Directory))
                throw new InvalidDataException("Hay rutas duplicadas en el lote.");
        }
        foreach (string name in names.Keys)
            for (int end = name.LastIndexOf('/'); end > 0; end = name.LastIndexOf('/', end - 1))
                if (names.TryGetValue(name[..end], out bool folder) && !folder)
                    throw new InvalidDataException("Un archivo ocupa la ruta de una carpeta.");
    }

    private async Task<string> ReadNameAsync(string root, byte[] identity, CancellationToken token)
    {
        byte[] name = await ReadSmallAsync(Path.Combine(root, NameFile), "open", identity, 512, token).ConfigureAwait(false);
        try
        {
            string value = new UTF8Encoding(false, true).GetString(name);
            return value.Length is >= 1 and <= 80 && !value.Any(char.IsControl) ? value :
                throw new InvalidDataException("El nombre de la bóveda está dañado.");
        }
        finally { Erase(name); }
    }

    private async Task ConfirmWrapAsync(string path, byte[] secret, byte[] identity, CancellationToken token)
    {
        byte[] confirmed = await ReadSmallAsync(path, "unwrap", secret, 128, token).ConfigureAwait(false);
        try
        {
            if (!CryptographicOperations.FixedTimeEquals(identity, confirmed))
                throw new InvalidDataException("La clave guardada no coincide tras verificarla.");
        }
        finally { Erase(confirmed); }
    }

    private async Task<byte[]> ReadSmallAsync(string path, string mode, byte[] secret, int cap, CancellationToken token)
    {
        using var source = OpenSource(path);
        if (source.Length > cap + 65_536) throw new InvalidDataException("El metadato cifrado supera el límite.");
        return await age.ReadSmallAsync(mode, secret, source, cap, token).ConfigureAwait(false);
    }

    private async Task WriteSmallAsync(string path, string mode, byte[] secret, byte[] data, CancellationToken token)
    {
        using var source = new MemoryStream(data, writable: false);
        await using var output = OpenOutput(path);
        await age.TransformAsync(mode, secret, source, output, token).ConfigureAwait(false);
        await output.FlushAsync(token).ConfigureAwait(false);
        output.Flush(flushToDisk: true);
    }

    private void PrepareRoot()
    {
        LocalPathGuard.ValidateCreation(directory);
        System.IO.Directory.CreateDirectory(directory);
    }

    private static bool IsVaultName(string path) =>
        Path.GetExtension(path).Equals(VaultPaths.VaultExtension, StringComparison.OrdinalIgnoreCase) &&
        Guid.TryParseExact(Path.GetFileNameWithoutExtension(path), "N", out _);

    private static string[] Batches(string root)
    {
        var batches = System.IO.Directory.EnumerateDirectories(root).Where(p =>
            Guid.TryParseExact(Path.GetFileName(p), "N", out _)).Take(MaxBatches + 1).ToArray();
        return batches.Length <= MaxBatches ? batches : throw new InvalidDataException("La bóveda supera el límite de lotes.");
    }

    private static IEnumerable<string> ReadLayout(string root, CancellationToken token, Guid[]? catalog = null)
    {
        foreach (string name in new[] { PasswordFile, NameFile, CatalogFile, RecoveryFile })
        {
            var path = Path.Combine(root, name);
            if (name != RecoveryFile || File.Exists(path)) yield return path;
        }
        foreach (string batch in catalog?.Select(id => Path.Combine(root, id.ToString("N"))) ?? Batches(root))
        {
            using var scope = LockPath(batch);
            int count = 0;
            foreach (string path in System.IO.Directory.EnumerateFileSystemEntries(batch))
            {
                token.ThrowIfCancellationRequested();
                if (++count > MaxFiles + 1 ||
                    (Path.GetFileName(path) != IndexFile && !IsBlob(path)))
                    throw new InvalidDataException("Hay una entrada de respaldo incompatible.");
                yield return path;
            }
        }
    }

    private static bool IsBlob(string path) => Path.GetExtension(path) == ".age" &&
        Guid.TryParseExact(Path.GetFileNameWithoutExtension(path), "N", out _);
    private static string Blob(string batch, Guid id) => Path.Combine(batch, id.ToString("N") + ".age");
    private static string Stage(string parent) =>
        System.IO.Directory.CreateDirectory(Path.Combine(parent, $".stage-{Guid.NewGuid():N}.guardianvault")).FullName;

    private static IDisposable LockWrites(string root)
    {
        string path = Path.Combine(root, ".vault-write.lock");
        LocalPathGuard.ValidateCreation(path);
        return OperatingSystem.IsWindows() ? OptimizerFiles.OpenVaultWriteLock(path) :
            new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
    }

    private static IDisposable? LockPath(string path)
    {
        LocalPathGuard.ValidateExisting(path);
        if (!System.IO.Directory.Exists(path)) throw new DirectoryNotFoundException("Selecciona una carpeta local existente.");
        return OperatingSystem.IsWindows() ? OptimizerFiles.OpenDirectory(path) : null;
    }

    private static FileStream OpenSource(string path)
    {
        if (OperatingSystem.IsWindows()) return OptimizerFiles.OpenVaultSource(path);
        LocalPathGuard.ValidateExisting(path);
        return new(path, FileMode.Open, FileAccess.Read, FileShare.Read);
    }

    private static long GetLength(string path)
    {
        using var source = OpenSource(path);
        return source.Length;
    }

    private static FileStream OpenOutput(string path) =>
        new(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 64 * 1024, FileOptions.Asynchronous);

    internal static void CheckSpace(string parent, long bytes, Func<string, long>? available = null)
    {
        long free = available?.Invoke(parent) ?? new DriveInfo(Path.GetPathRoot(parent)!).AvailableFreeSpace;
        if (bytes < 0 || free < bytes) throw new IOException("No hay espacio libre suficiente para completar esta operación.");
    }

    private static void CheckPassword(byte[] password)
    {
        if (password.Length is < 12 or > 1024 || Encoding.UTF8.GetCharCount(password) < 12)
            throw new ArgumentException("La contraseña debe tener al menos 12 caracteres.");
    }

    private static void RequireIdentity(byte[] value)
    {
        if (value.Length != 74 || !value.AsSpan().StartsWith("AGE-SECRET-KEY-1"u8))
            throw new InvalidDataException("La identidad cifrada no es compatible.");
    }

    public static void Erase(byte[]? value)
    {
        if (value is not null) CryptographicOperations.ZeroMemory(value);
    }

    private static void TryDelete(string path)
    {
        try { File.Delete(path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    private static void RemoveStage(string path)
    {
        try { System.IO.Directory.Delete(path, recursive: true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
