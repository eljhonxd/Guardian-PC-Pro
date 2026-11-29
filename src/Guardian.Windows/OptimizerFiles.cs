using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Guardian.Core;
using Microsoft.Win32.SafeHandles;

namespace Guardian.Windows;

public sealed record CleanupCandidate(string Path, long Bytes, DateTime ModifiedUtc, ulong Identity);
public sealed record FileRelocation(CleanupCandidate Candidate, string RecoveryPath);

public sealed class OptimizerFiles(string dataDirectory)
{
    private const uint ReadAttributes = 0x80;
    private const uint DeleteAccess = 0x10000;
    private const uint OpenReparsePoint = 0x00200000;
    private const uint BackupSemantics = 0x02000000;

    public IReadOnlyList<CleanupCandidate> Inspect(CancellationToken token)
    {
        if (!Directory.Exists(dataDirectory)) return [];
        using var scope = new DirectoryScope(dataDirectory);
        var result = new List<CleanupCandidate>();
        foreach (string path in Directory.EnumerateFiles(dataDirectory).Take(5_000))
        {
            token.ThrowIfCancellationRequested();
            if (!IsOwnedTemporary(path)) continue;
            try
            {
                using var file = Open(path, ReadAttributes | DeleteAccess, FileShare.None, OpenReparsePoint);
                var item = Inspect(file, path);
                if (item.ModifiedUtc < DateTime.UtcNow.AddDays(-1)) result.Add(item);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        return result.OrderBy(x => x.ModifiedUtc).ToArray();
    }

    public FileRelocation Plan(CleanupCandidate candidate)
    {
        if (!IsOwnedTemporary(candidate.Path)) throw new IOException("El archivo queda fuera del ámbito de limpieza.");
        return new(candidate, Path.Combine(dataDirectory, $"recuperar-{Guid.NewGuid():N}.guardian-recovery"));
    }

    public void Move(FileRelocation relocation, bool restoring = false)
    {
        var original = relocation.Candidate;
        string archived = relocation.RecoveryPath;
        if (!IsOwnedTemporary(original.Path) || !IsArchive(archived))
            throw new IOException("La ubicación queda fuera del ámbito de limpieza.");
        using var scope = new DirectoryScope(dataDirectory);
        string from = restoring ? archived : original.Path;
        string to = restoring ? original.Path : archived;
        using var file = Open(from, ReadAttributes | DeleteAccess, FileShare.None, OpenReparsePoint);
        if (Inspect(file, from) with { Path = original.Path } != original ||
            (!restoring && original.ModifiedUtc >= DateTime.UtcNow.AddDays(-1)))
            throw new IOException("El archivo cambió desde la vista previa. Vuelve a analizarlo.");
        Rename(file, to);
    }

    public long Purge(FileRelocation relocation)
    {
        if (!IsOwnedTemporary(relocation.Candidate.Path) || !IsArchive(relocation.RecoveryPath))
            throw new IOException("El archivo queda fuera del ámbito de limpieza.");
        using var scope = new DirectoryScope(dataDirectory);
        using var file = Open(relocation.RecoveryPath, ReadAttributes | DeleteAccess, FileShare.None, OpenReparsePoint);
        if (Inspect(file, relocation.RecoveryPath) with { Path = relocation.Candidate.Path } != relocation.Candidate)
            throw new IOException("El archivo cambió. Conserva la copia para revisarla.");
        int delete = 1;
        if (!SetDisposition(file, 4, ref delete, 4)) throw Error("Windows no pudo eliminar el temporal.");
        return relocation.Candidate.Bytes;
    }

    internal static IDisposable OpenVaultWriteLock(string path)
    {
        const uint readWrite = 0xC0000000;
        const uint openAlways = 4;
        var handle = Open(path, readWrite, FileShare.None, OpenReparsePoint, openAlways);
        try
        {
            var item = Inspect(handle, path);
            if (item.Bytes != 0) throw new IOException("El archivo de coordinación de Vault no está vacío.");
            return handle;
        }
        catch
        {
            handle.Dispose();
            throw;
        }
    }

    internal static FileStream OpenVaultSource(string path)
    {
        var handle = Open(path, 0x80000000, FileShare.Read, OpenReparsePoint | 0x08000000);
        try
        {
            if (!GetFileInformationByHandle(handle, out var info) ||
                !OptimizerCleanupPreview.IsSuitable(info.Attributes & ~FileAttributes.ReadOnly) || info.Links != 1)
                throw new IOException("Windows informó un enlace, una redirección o un archivo no disponible localmente.");
            return new FileStream(handle, FileAccess.Read);
        }
        catch
        {
            handle.Dispose();
            throw;
        }
    }

    internal static CleanupCandidate ReadPreview(string path)
    {
        using var handle = Open(path, 0x80000000, FileShare.None, OpenReparsePoint);
        return Inspect(handle, path);
    }

    public static IDisposable OpenDirectory(string path) => new DirectoryScope(path);

    public static async Task<string?> HashAsync(StorageItem item, CancellationToken token)
    {
        try
        {
            using var scope = new DirectoryScope(Path.GetDirectoryName(item.Path)!);
            using var file = Open(item.Path, 0x80000000, FileShare.Read, OpenReparsePoint | 0x08000000);
            var before = Inspect(file, item.Path);
            if (before.Bytes != item.Bytes || before.ModifiedUtc != item.ModifiedUtc) return null;
            using var read = new FileStream(file, FileAccess.Read);
            return Convert.ToHexString(await SHA256.HashDataAsync(read, token).ConfigureAwait(false));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
    }

    private bool IsOwnedTemporary(string path)
    {
        if (!InDataDirectory(path)) return false;
        string name = Path.GetFileName(path);
        return HasGuid(name, ".etw-", ".tmp") || HasGuid(name, ".guardian-", ".tmp") ||
            HasGuid(name, ".guardian-backup-", ".tmp");
    }

    private bool IsArchive(string path) => InDataDirectory(path) &&
        HasGuid(Path.GetFileName(path), "recuperar-", ".guardian-recovery");

    private bool InDataDirectory(string path) =>
        Path.GetDirectoryName(path)?.Equals(dataDirectory, StringComparison.OrdinalIgnoreCase) == true;

    private static bool HasGuid(string name, string prefix, string suffix) =>
        name.Length == prefix.Length + 32 + suffix.Length &&
        name.StartsWith(prefix, StringComparison.Ordinal) && name.EndsWith(suffix, StringComparison.Ordinal) &&
        Guid.TryParseExact(name.AsSpan(prefix.Length, 32), "N", out _);

    private static CleanupCandidate Inspect(SafeFileHandle file, string path)
    {
        if (!GetFileInformationByHandle(file, out var info)) throw Error("No se pudieron consultar los metadatos.");
        if (!OptimizerCleanupPreview.IsSuitable(info.Attributes) || info.Links != 1)
            throw new IOException("Windows informa que el archivo está protegido, redirigido o tiene varios enlaces.");
        long timestamp = ((long)info.WriteHigh << 32) | info.WriteLow;
        return new(path, ((long)info.SizeHigh << 32) | info.SizeLow, DateTime.FromFileTimeUtc(timestamp),
            ((ulong)info.IndexHigh << 32) | info.IndexLow);
    }

    private static SafeFileHandle Open(string path, uint access, FileShare share, uint flags, uint creation = 3)
    {
        var handle = CreateFile(path, access, share, 0, creation, flags, 0);
        if (!handle.IsInvalid) return handle;
        var error = Error("Windows no pudo abrir la ruta de forma segura.");
        handle.Dispose();
        throw error;
    }

    private static void Rename(SafeFileHandle file, string to)
    {
        byte[] destination = Encoding.Unicode.GetBytes(to);
        // FILE_RENAME_INFO: Flags, RootDirectory, FileNameLength and the inline UTF-16 name (x64).
        int offset = IntPtr.Size == 8 ? 20 : 12;
        byte[] buffer = new byte[offset + destination.Length + sizeof(char)];
        BitConverter.TryWriteBytes(buffer.AsSpan(offset - sizeof(uint)), (uint)destination.Length);
        destination.CopyTo(buffer, offset);
        if (!SetRename(file, 3, buffer, (uint)buffer.Length)) throw Error("Windows no pudo mover el archivo sin sobrescribir.");
    }

    private static IOException Error(string message) => new(message, new Win32Exception(Marshal.GetLastPInvokeError()));

    private sealed class DirectoryScope : IDisposable
    {
        private readonly List<SafeFileHandle> directories = [];

        public DirectoryScope(string path)
        {
            try
            {
                LocalPathGuard.ValidateExisting(path);
                string root = Path.GetPathRoot(path)!;
                string current = root;
                Lock(current);
                foreach (string segment in path[root.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
                {
                    current = Path.Combine(current, segment);
                    Lock(current);
                }
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        private void Lock(string directory)
        {
            var handle = Open(directory, ReadAttributes, FileShare.ReadWrite, BackupSemantics | OpenReparsePoint);
            directories.Add(handle);
            if (!GetFileInformationByHandle(handle, out var info) ||
                (info.Attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != FileAttributes.Directory)
                throw new IOException("La carpeta cambió o contiene una redirección.");
        }

        public void Dispose()
        {
            for (int i = directories.Count - 1; i >= 0; i--) directories[i].Dispose();
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FileInformation
    {
        public FileAttributes Attributes;
        public uint CreationLow, CreationHigh, AccessLow, AccessHigh, WriteLow, WriteHigh, Volume, SizeHigh, SizeLow,
            Links, IndexHigh, IndexLow;
    }

    [DllImport("kernel32.dll", EntryPoint = "CreateFileW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFile(string path, uint access, FileShare share, nint security,
        uint creation, uint flags, nint template);
    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle handle, out FileInformation info);
    [DllImport("kernel32.dll", EntryPoint = "SetFileInformationByHandle", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetRename(SafeFileHandle handle, int type, byte[] info, uint size);
    [DllImport("kernel32.dll", EntryPoint = "SetFileInformationByHandle", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetDisposition(SafeFileHandle handle, int type, ref int info, uint size);
}
