using System.Buffers;
using System.Security.Cryptography;
using System.Text.Json;
using Guardian.Core;

namespace Guardian.Windows;

public sealed partial class VaultStore
{
    public async Task ImportAsync(VaultLocation vault, byte[] key, IReadOnlyList<string> paths,
        IProgress<int>? progress, CancellationToken token)
    {
        using var scope = LockPath(vault.Path);
        using var write = LockWrites(vault.Path);
        var existing = await ReadContentsAsync(vault.Path, key, token).ConfigureAwait(false);
        var batches = await ReadCatalogAsync(vault.Path, key, token).ConfigureAwait(false);
        var batch = Guid.NewGuid();
        var inputs = Gather(paths, batch, token);
        if (existing.Files.Count + inputs.Count > MaxFiles || batches.Length >= MaxBatches)
            throw new IOException("La bóveda alcanzó su límite de archivos o lotes.");
        CheckSpace(vault.Path, checked(inputs.Sum(x => x.File.Bytes + x.File.Bytes / 2_048 + 2_048) + MaxIndex));
        string stage = Stage(vault.Path);
        var records = new List<VaultFile>(inputs.Count);
        bool published = false;
        try
        {
            foreach (var item in inputs)
            {
                token.ThrowIfCancellationRequested();
                if (item.File.Directory) records.Add(item.File);
                else
                {
                    using var sourceScope = LockPath(Path.GetDirectoryName(item.Path)!);
                    using var source = OpenSource(item.Path);
                    if (source.Length != item.File.Bytes) throw new IOException("Un archivo cambió durante la importación.");
                    string target = Blob(stage, item.File.Id);
                    string hash;
                    var measure = new TransferProgress(progress, records.Count, inputs.Count, item.File.Bytes);
                    await using (var cipher = OpenOutput(target))
                    {
                        using var inputHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                        await age.RunAsync("seal", key, async (output, ct) =>
                            await CopyMeasuredAsync(source, output, inputHash, item.File.Bytes, ct,
                                bytes => measure.Report(bytes, verification: false)).ConfigureAwait(false),
                            (input, ct) => input.CopyToAsync(cipher, ct), token).ConfigureAwait(false);
                        hash = Convert.ToHexString(inputHash.GetHashAndReset());
                        await cipher.FlushAsync(token).ConfigureAwait(false);
                        cipher.Flush(flushToDisk: true);
                    }
                    var record = item.File with { Sha256 = hash };
                    await VerifyFileAsync(target, record, key, Stream.Null, token,
                        bytes => measure.Report(bytes, verification: true)).ConfigureAwait(false);
                    records.Add(record);
                }
                progress?.Report(records.Count * 100 / inputs.Count);
            }
            ValidateBatch(records, batch);
            byte[] index = JsonSerializer.SerializeToUtf8Bytes(records, JsonOptions);
            try
            {
                if (index.Length > MaxIndex) throw new IOException("El índice cifrado supera el límite.");
                string indexPath = Path.Combine(stage, IndexFile);
                await WriteSmallAsync(indexPath, "seal", key, index, token).ConfigureAwait(false);
                var checkedIndex = await ReadSmallAsync(indexPath, "open", key, MaxIndex, token).ConfigureAwait(false);
                try
                {
                    if (!index.AsSpan().SequenceEqual(checkedIndex))
                        throw new InvalidDataException("El índice no coincide tras verificarlo.");
                }
                finally { Erase(checkedIndex); }
            }
            finally { Erase(index); }
            token.ThrowIfCancellationRequested();
            string pendingBatch = Path.Combine(vault.Path, batch.ToString("N"));
            System.IO.Directory.Move(stage, pendingBatch);
            try
            {
                await WriteCatalogAsync(vault.Path, key, [.. batches, batch], replace: true, token).ConfigureAwait(false);
                published = true;
            }
            finally { if (!published) RemoveStage(pendingBatch); }
        }
        finally { if (!published) RemoveStage(stage); }
    }

    public async Task<string> ExportAsync(VaultLocation vault, byte[] key, VaultFile selection, string destination,
        IProgress<int>? progress, CancellationToken token)
    {
        using var sourceScope = LockPath(vault.Path);
        using var targetScope = LockDestination(destination);
        var data = await ReadContentsAsync(vault.Path, key, token).ConfigureAwait(false);
        if (!data.Files.Contains(selection)) throw new InvalidDataException("La selección de archivos ha cambiado.");
        var records = data.Files.Where(item => item.Batch == selection.Batch &&
            (item == selection || (selection.Directory && item.Name.StartsWith(selection.Name + "/", StringComparison.OrdinalIgnoreCase)))).ToArray();
        CheckSpace(destination, checked(records.Sum(item => item.Bytes + 4_096) + 1024 * 1024));
        foreach (var f in records.Where(item => !item.Directory))
            await VerifyFileAsync(Blob(Path.Combine(vault.Path, f.Batch.ToString("N")), f.Id),
                f, key, Stream.Null, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        string target = Path.Combine(destination, $"Guardian-exportado-{Guid.NewGuid():N}");
        string stage = Path.Combine(destination, VaultPaths.ExportPrefix + Guid.NewGuid().ToString("N"));
        string? marker = null;
        try
        {
            if (OperatingSystem.IsWindows()) marker = VaultExportRecovery.Register(directory, stage, target);
            VaultExportRecovery.CreatePrivateStage(stage);
            using (LockPath(stage))
            {
                int done = 0;
                foreach (var file in records.OrderBy(r => r.Name.Count(ch => ch == '/')))
                {
                    token.ThrowIfCancellationRequested();
                    string path = Path.Combine([stage, .. VaultPaths.Segments(file.Name)]);
                    LocalPathGuard.ValidateCreation(path);
                    if (file.Directory) System.IO.Directory.CreateDirectory(path);
                    else
                    {
                        var parent = Path.GetDirectoryName(path)!;
                        System.IO.Directory.CreateDirectory(parent);
                        using var targetParent = LockPath(parent);
                        using var batch = LockPath(Path.Combine(vault.Path, file.Batch.ToString("N")));
                        await using var output = OpenOutput(path);
                        await VerifyFileAsync(Blob(Path.Combine(vault.Path, file.Batch.ToString("N")), file.Id),
                            file, key, output, token).ConfigureAwait(false);
                        await output.FlushAsync(token).ConfigureAwait(false);
                        output.Flush(flushToDisk: true);
                    }
                    progress?.Report(++done * 100 / records.Length);
                }
            }
            token.ThrowIfCancellationRequested();
            System.IO.Directory.Move(stage, target);
            return target;
        }
        finally
        {
            if (marker is not null && !Directory.Exists(stage)) TryDelete(marker);
        }
    }

    public Task<string> BackupAsync(VaultLocation source, byte[] key, string destination, byte[] secret, bool recovery,
        IProgress<int>? progress, CancellationToken token) =>
        CopyVaultAsync(source.Path, key, destination, secret, recovery, progress, token);

    public async Task<VaultLocation> RestoreAsync(string source, byte[] secret, bool recovery, IProgress<int>? progress,
        CancellationToken token)
    {
        if (!source.EndsWith(VaultPaths.VaultExtension, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Selecciona una carpeta de respaldo Guardian Vault.");
        var original = new VaultLocation(source, null);
        PrepareRoot();
        byte[] key = await UnlockAsync(original, secret, recovery, token).ConfigureAwait(false);
        try
        {
            string result = await CopyVaultAsync(source, key, directory, secret, recovery, progress, token).ConfigureAwait(false);
            return new(result, null);
        }
        finally { Erase(key); }
    }

    private async Task<string> CopyVaultAsync(string source, byte[] key, string destination, byte[] secret,
        bool recovery, IProgress<int>? progress, CancellationToken token)
    {
        using var originScope = LockPath(source);
        using var targetScope = LockDestination(destination);
        await ConfirmWrapAsync(Path.Combine(source, recovery ? RecoveryFile : PasswordFile), secret, key, token)
            .ConfigureAwait(false);
        var data = await ReadContentsAsync(source, key, token).ConfigureAwait(false);
        var catalog = await ReadCatalogAsync(source, key, token).ConfigureAwait(false);
        var entries = ReadLayout(source, token, catalog).ToArray();
        CheckSpace(destination, checked(entries.Sum(item => GetLength(item) + 4_096) + 1024 * 1024));
        string stage = Stage(destination);
        string target = Path.Combine(destination, Guid.NewGuid().ToString("N") + VaultPaths.VaultExtension);
        bool published = false;
        try
        {
            int copied = 0;
            foreach (string item in entries)
            {
                token.ThrowIfCancellationRequested();
                using var scope = LockPath(Path.GetDirectoryName(item)!);
                string output = Path.Combine(stage, Path.GetRelativePath(source, item));
                System.IO.Directory.CreateDirectory(Path.GetDirectoryName(output)!);
                using var input = OpenSource(item);
                byte[] digest;
                using (var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
                {
                    await using var writer = OpenOutput(output);
                    await CopyMeasuredAsync(input, writer, hash, input.Length, token).ConfigureAwait(false);
                    await writer.FlushAsync(token).ConfigureAwait(false);
                    writer.Flush(flushToDisk: true);
                    digest = hash.GetHashAndReset();
                }
                using var check = OpenSource(output);
                byte[] readDigest = await SHA256.HashDataAsync(check, token).ConfigureAwait(false);
                if (!CryptographicOperations.FixedTimeEquals(digest, readDigest))
                    throw new InvalidDataException("Una copia cifrada cambió al escribirse.");
                progress?.Report(++copied * 50 / entries.Length);
            }
            await ConfirmWrapAsync(Path.Combine(stage, recovery ? RecoveryFile : PasswordFile), secret, key, token)
                .ConfigureAwait(false);
            var readBack = await ReadContentsAsync(stage, key, token).ConfigureAwait(false);
            if (data.Name != readBack.Name || data.Recovery != readBack.Recovery ||
                !data.Files.OrderBy(x => x.Id).SequenceEqual(readBack.Files.OrderBy(x => x.Id)))
                throw new InvalidDataException("El índice de la copia no coincide.");
            int verified = 0;
            foreach (var file in readBack.Files.Where(f => !f.Directory))
            {
                await VerifyFileAsync(Blob(Path.Combine(stage, file.Batch.ToString("N")), file.Id),
                    file, key, Stream.Null, token).ConfigureAwait(false);
                progress?.Report(50 + ++verified * 50 / readBack.Files.Count);
            }
            token.ThrowIfCancellationRequested();
            System.IO.Directory.Move(stage, target);
            published = true;
            progress?.Report(100);
            return target;
        }
        finally { if (!published) RemoveStage(stage); }
    }

    private async Task VerifyFileAsync(string path, VaultFile record, byte[] identity, Stream output, CancellationToken token,
        Action<long>? transferred = null)
    {
        using var scope = LockPath(Path.GetDirectoryName(path)!);
        using var input = OpenSource(path);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        await age.RunAsync("open", identity, (stream, ct) => input.CopyToAsync(stream, ct),
            (stream, ct) => CopyMeasuredAsync(stream, output, hash, record.Bytes, ct, transferred), token).ConfigureAwait(false);
        if (!CryptographicOperations.FixedTimeEquals(Convert.FromHexString(record.Sha256), hash.GetHashAndReset()))
            throw new InvalidDataException("El SHA-256 del archivo recuperado no coincide.");
    }

    private static async Task CopyMeasuredAsync(Stream input, Stream output, IncrementalHash hash, long length,
        CancellationToken token, Action<long>? transferred = null)
    {
        byte[] buffer = ArrayPool<byte>.Shared.Rent(128 * 1024);
        try
        {
            long count = 0;
            int read;
            while ((read = await input.ReadAsync(buffer, token).ConfigureAwait(false)) != 0)
            {
                count += read;
                if (count > length) throw new InvalidDataException("El tamaño del archivo no coincide.");
                hash.AppendData(buffer.AsSpan(0, read));
                await output.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false);
                transferred?.Invoke(count);
            }
            if (count != length) throw new InvalidDataException("El archivo quedó incompleto.");
        }
        finally { ArrayPool<byte>.Shared.Return(buffer, clearArray: true); }
    }

    private sealed class TransferProgress(IProgress<int>? target, int completed, int total, long length)
    {
        private int previous = completed * 100 / total;

        public void Report(long bytes, bool verification)
        {
            if (target is null || length == 0) return;
            double fraction = (double)bytes / length;
            int percent = (int)(100 * (completed + ((verification ? 1 : 0) + fraction) / 2) / total);
            if (percent > previous && percent < (completed + 1) * 100 / total)
            {
                previous = percent;
                target.Report(percent);
            }
        }
    }

    private static List<(VaultFile File, string Path)> Gather(IReadOnlyList<string> selected, Guid batch, CancellationToken token)
    {
        if (selected.Count is < 1 or > MaxFiles) throw new ArgumentException("Selecciona entre 1 y 5 000 elementos propios.");
        var result = new List<(VaultFile, string)>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string item in selected)
        {
            token.ThrowIfCancellationRequested();
            string path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(item));
            GuardUserLocation(path);
            string name = Path.GetFileName(path);
            Walk(path, name);
        }
        return result;

        void Walk(string path, string name)
        {
            token.ThrowIfCancellationRequested();
            VaultPaths.Segments(name);
            if (result.Count == MaxFiles || !names.Add(name.Normalize()))
                throw new IOException("La selección excede el límite o contiene nombres duplicados.");
            LocalPathGuard.ValidateExisting(path);
            var attributes = File.GetAttributes(path);
            bool folder = attributes.HasFlag(FileAttributes.Directory);
            if (!OptimizerCleanupPreview.IsSuitable(attributes & ~(FileAttributes.ReadOnly | FileAttributes.Directory)))
                throw new IOException("La selección contiene un archivo protegido, redirigido o fuera de línea.");
            result.Add((new(batch, Guid.NewGuid(), name, folder ? 0 : GetLength(path), "", folder), path));
            if (!folder) return;
            using var scope = LockPath(path);
            foreach (string item in System.IO.Directory.EnumerateFileSystemEntries(path))
                Walk(item, name + "/" + Path.GetFileName(item));
        }
    }

    private static IDisposable? LockDestination(string path)
    {
        GuardUserLocation(path);
        return LockPath(path);
    }

    private static void GuardUserLocation(string path)
    {
        if (VaultPaths.IsProtected(path) || Path.GetPathRoot(path) == path)
            throw new ArgumentException("Selecciona una carpeta propia fuera de las bóvedas y de las raíces de unidades.");
        if (!OperatingSystem.IsWindows()) return;
        foreach (var folder in new[] { Environment.SpecialFolder.Windows, Environment.SpecialFolder.ProgramFiles,
            Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.CommonApplicationData })
        {
            string root = Environment.GetFolderPath(folder);
            if (root.Length > 0 && (path.Equals(root, StringComparison.OrdinalIgnoreCase) ||
                path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)))
                throw new ArgumentException("Selecciona una ubicación fuera de las carpetas del sistema y de programas.");
        }
    }
}
