using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text.Json;
using Guardian.Core;

namespace Guardian.Windows;

public sealed record VaultInterruptedExport(string Path, string State);

internal static class VaultExportRecovery
{
    private static readonly byte[] Purpose = "Guardian Vault interrupted export v1"u8.ToArray();
    private const string JournalFolder = "export-recovery";

    internal static string Register(string store, string stage, string completed)
    {
        string journal = Path.Combine(store, JournalFolder);
        LocalPathGuard.ValidateCreation(journal);
        Directory.CreateDirectory(journal);
        using var hold = OptimizerFiles.OpenDirectory(journal);
        string file = Path.Combine(journal, Guid.NewGuid().ToString("N") + ".record");
        byte[] data = JsonSerializer.SerializeToUtf8Bytes(new Record(stage, completed));
        try
        {
            var sealedData = ProtectedData.Protect(data, Purpose, DataProtectionScope.CurrentUser);
            using var target = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            target.Write(sealedData);
            target.Flush(flushToDisk: true);
            return file;
        }
        finally { CryptographicOperations.ZeroMemory(data); }
    }

    internal static void CreatePrivateStage(string stage)
    {
        if (OperatingSystem.IsWindows())
        {
            using var identity = WindowsIdentity.GetCurrent();
            var owner = identity.User ?? throw new UnauthorizedAccessException("Windows no informó el usuario de la exportación.");
            var acl = new DirectorySecurity();
            acl.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
            acl.SetOwner(owner);
            acl.AddAccessRule(new FileSystemAccessRule(owner, FileSystemRights.FullControl,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
            new DirectoryInfo(stage).Create(acl);
            var effective = new DirectoryInfo(stage).GetAccessControl(AccessControlSections.Access);
            var rules = effective.GetAccessRules(true, true, typeof(SecurityIdentifier));
            if (!effective.AreAccessRulesProtected || rules.Count == 0 || rules.Cast<FileSystemAccessRule>()
                .Any(rule => !owner.Equals(rule.IdentityReference)))
                throw new UnauthorizedAccessException("El destino no permite una carpeta privada para exportar.");
            return;
        }
        Directory.CreateDirectory(stage, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    internal static IReadOnlyList<VaultInterruptedExport> Find(string store, CancellationToken token)
    {
        string journal = Path.Combine(store, JournalFolder);
        if (!Directory.Exists(journal)) return [];
        using var hold = OptimizerFiles.OpenDirectory(journal);
        var result = new List<VaultInterruptedExport>();
        foreach (var path in Directory.EnumerateFiles(journal, "*.record").Take(200))
        {
            token.ThrowIfCancellationRequested();
            if (!Guid.TryParseExact(Path.GetFileNameWithoutExtension(path), "N", out _)) continue;
            try
            {
                using var input = OptimizerFiles.OpenVaultSource(path);
                if (input.Length is < 1 or > 65536) throw new InvalidDataException("Registro inválido.");
                byte[] data = new byte[(int)input.Length];
                input.ReadExactly(data);
                var clear = ProtectedData.Unprotect(data, Purpose, DataProtectionScope.CurrentUser);
                Record? record;
                try { record = JsonSerializer.Deserialize<Record>(clear); }
                finally { CryptographicOperations.ZeroMemory(clear); }
                if (record is null || !Path.IsPathFullyQualified(record.Stage) ||
                    !Path.GetFileName(record.Stage).StartsWith(VaultPaths.ExportPrefix, StringComparison.Ordinal) ||
                    Path.GetDirectoryName(record.Stage) != Path.GetDirectoryName(record.Published))
                    throw new InvalidDataException("Registro inválido.");
                if (Directory.Exists(record.Stage))
                    result.Add(new(record.Stage, "Copia parcial posible. Revísala en el Explorador."));
                else if (!Directory.Exists(record.Published))
                    result.Add(new(record.Stage, "El destino no está disponible o la carpeta ya se retiró."));
            }
            catch (Exception error) when (error is IOException or JsonException or ArgumentException or
                CryptographicException or UnauthorizedAccessException)
            {
                result.Add(new("", "No se pudo leer una referencia de exportación."));
            }
        }
        return result;
    }

    private sealed record Record(string Stage, string Published);
}
