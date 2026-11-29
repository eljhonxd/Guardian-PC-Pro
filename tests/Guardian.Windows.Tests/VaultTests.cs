using System.Security.AccessControl;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Guardian.Core;
using Guardian.Windows;

namespace Guardian.Windows.Tests;

public sealed class VaultTests
{
    [Fact]
    public async Task EncryptRecoverRotateBackUpAndRestoreWithoutTouchingOriginals()
    {
        using var fixture = new Fixture();
        byte[] password = Encoding.UTF8.GetBytes("Frase sintética para pruebas Vault");
        byte[] updated = Encoding.UTF8.GetBytes("Otra frase de prueba actualizada");
        byte[] wrong = Encoding.UTF8.GetBytes("Frase incorrecta de prueba");
        byte[] recovery = VaultStore.NewRecoveryCode();
        byte[] key = [];
        byte[] secondKey = [];
        try
        {
            string tree = Directory.CreateDirectory(Path.Combine(fixture.Root, "área de prueba")).FullName;
            string nested = Directory.CreateDirectory(Path.Combine(tree, "階層")).FullName;
            Directory.CreateDirectory(Path.Combine(tree, "Sin contenido"));
            File.WriteAllBytes(Path.Combine(tree, "vacío.txt"), []);
            string large = Path.Combine(nested, "sintético.bin");
            await WriteFixtureAsync(large, 24);
            byte[] expected = await DigestAsync(large);
            var token = CancellationToken.None;
            var vault = await fixture.Store.CreateAsync("Bóveda sintética", password, recovery, token);
            Assert.Single(fixture.Store.List(token));
            await Assert.ThrowsAsync<InvalidDataException>(() => fixture.Store.UnlockAsync(vault, wrong, false, token));
            key = await fixture.Store.UnlockAsync(vault, password, false, token);
            await fixture.Store.ImportAsync(vault, key, [tree], null, token);
            var contents = await fixture.Store.ReadAsync(vault, key, token);
            Assert.Equal("Bóveda sintética", contents.Name);
            Assert.True(contents.Recovery);
            Assert.Equal(5, contents.Files.Count);
            Assert.Contains(contents.Files, f => f.Name.EndsWith("vacío.txt", StringComparison.Ordinal) && f.Bytes == 0);
            Assert.Equal(expected, await DigestAsync(large));
            Assert.DoesNotContain("vacío", string.Join('|', Directory.GetFiles(vault.Path, "*", SearchOption.AllDirectories)));
            string external = Directory.CreateDirectory(Path.Combine(fixture.Root, "exportaciones")).FullName;
            string keep = Path.Combine(external, "vacío.txt");
            File.WriteAllText(keep, "mantener");
            string export = await fixture.Store.ExportAsync(vault, key, contents.Files.Single(f => f.Name == "área de prueba"),
                external, null, token);
            Assert.True(Directory.Exists(Path.Combine(export, "área de prueba", "Sin contenido")));
            Assert.Equal(expected, await DigestAsync(Path.Combine(export, "área de prueba", "階層", "sintético.bin")));
            Assert.Equal("mantener", File.ReadAllText(keep));

            await fixture.Store.ChangePasswordAsync(vault, key, updated, token);
            await Assert.ThrowsAsync<InvalidDataException>(() => fixture.Store.UnlockAsync(vault, password, false, token));
            secondKey = await fixture.Store.UnlockAsync(vault, updated, false, token);
            Assert.Equal(key, secondKey);
            byte[] restoredKey = await fixture.Store.UnlockAsync(vault, recovery, true, token);
            try { Assert.Equal(key, restoredKey); }
            finally { VaultStore.Erase(restoredKey); }
            string backup = await fixture.Store.BackupAsync(vault, secondKey, external, updated, false, null, token);
            var restored = await fixture.Store.RestoreAsync(backup, recovery, true, null, token);
            Assert.NotEqual(vault.Path, restored.Path);
            Assert.Equal(2, fixture.Store.List(token).Count);
            var reopened = await new VaultStore(fixture.Managed, Fixture.Engine).ReadAsync(restored, key, token);
            Assert.Equal(contents.Files.OrderBy(f => f.Id), reopened.Files.OrderBy(f => f.Id));
        }
        finally
        {
            foreach (var bytes in new[] { password, updated, wrong, recovery, key, secondKey }) VaultStore.Erase(bytes);
        }
    }

    [Fact]
    public async Task DamageCancellationAndInterruptedStagesDoNotPublishData()
    {
        using var fixture = new Fixture();
        var token = CancellationToken.None;
        byte[] secret = Encoding.UTF8.GetBytes("Frase sintética para prueba de fallos");
        var vault = await fixture.Store.CreateAsync("Daño y cancelación", secret, null, token);
        byte[] key = await fixture.Store.UnlockAsync(vault, secret, false, token);
        try
        {
            string file = Path.Combine(fixture.Root, "prueba.bin");
            await WriteFixtureAsync(file, 4);
            using var cancelled = new CancellationTokenSource();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                fixture.Store.ImportAsync(vault, key, [file], new InlineProgress(cancelled.Cancel), cancelled.Token));
            Assert.Empty((await fixture.Store.ReadAsync(vault, key, token)).Files);
            Directory.CreateDirectory(Path.Combine(vault.Path, ".stage-cierre.guardianvault"));
            Directory.CreateDirectory(Path.Combine(vault.Path, Guid.NewGuid().ToString("N")));
            Assert.Empty((await fixture.Store.ReadAsync(vault, key, token)).Files);

            await fixture.Store.ImportAsync(vault, key, [file], null, token);
            VaultFile record = Assert.Single((await fixture.Store.ReadAsync(vault, key, token)).Files);
            string encrypted = Path.Combine(vault.Path, record.Batch.ToString("N"), record.Id.ToString("N") + ".age");
            using (var stream = File.Open(encrypted, FileMode.Open, FileAccess.Write))
                stream.SetLength(stream.Length - 1);
            string dest = Directory.CreateDirectory(Path.Combine(fixture.Root, "destino")).FullName;
            await Assert.ThrowsAsync<InvalidDataException>(() => fixture.Store.ExportAsync(vault, key, record, dest, null, token));
            await Assert.ThrowsAsync<InvalidDataException>(() => fixture.Store.BackupAsync(vault, key, dest, secret, false, null, token));
            Assert.Empty(Directory.EnumerateFileSystemEntries(dest));
            Assert.True(File.Exists(file));
            Assert.Throws<IOException>(() => VaultStore.CheckSpace(dest, 100, _ => 99));

            string alias = Path.Combine(fixture.Root, "enlace.bin");
            File.CreateSymbolicLink(alias, file);
            await Assert.ThrowsAnyAsync<ArgumentException>(() => fixture.Store.ImportAsync(vault, key, [alias], null, token));
            string other = Directory.CreateDirectory(Path.Combine(fixture.Root, "carpeta real")).FullName;
            string junction = Path.Combine(fixture.Root, "carpeta redirigida");
            Directory.CreateSymbolicLink(junction, other);
            await Assert.ThrowsAnyAsync<ArgumentException>(() => fixture.Store.ExportAsync(vault, key, record, junction, null, token));
            Directory.Move(Path.GetDirectoryName(encrypted)!, Path.Combine(fixture.Root, "lote retirado"));
            await Assert.ThrowsAsync<InvalidDataException>(() => fixture.Store.ReadAsync(vault, key, token));
        }
        finally { VaultStore.Erase(secret); VaultStore.Erase(key); }
    }

    [Fact]
    public async Task OldBackupRestoresWithItsOriginalPasswordAfterRotation()
    {
        using var fixture = new Fixture();
        var token = CancellationToken.None;
        byte[] oldPassword = Encoding.UTF8.GetBytes("Frase anterior única de prueba");
        byte[] newPassword = Encoding.UTF8.GetBytes("Frase posterior única de prueba");
        byte[] key = [];
        byte[] restoredKey = [];
        try
        {
            var vault = await fixture.Store.CreateAsync("Respaldo de prueba", oldPassword, null, token);
            key = await fixture.Store.UnlockAsync(vault, oldPassword, false, token);
            string source = Path.Combine(fixture.Root, "indicio.txt");
            File.WriteAllText(source, "Contenido inofensivo");
            await fixture.Store.ImportAsync(vault, key, [source], null, token);
            string backup = await fixture.Store.BackupAsync(vault, key, fixture.Root, oldPassword, false, null, token);
            var cleaner = new OptimizerFiles(fixture.Root);
            string recoveryPath = Path.Combine(fixture.Root, $"recuperar-{Guid.NewGuid():N}.guardian-recovery");
            Assert.Empty(cleaner.Inspect(token));
            foreach (string location in new[] { vault.Path, backup })
            {
                string passwordFile = Path.Combine(location, "password.age");
                byte[] before = await DigestAsync(passwordFile);
                var candidate = new CleanupCandidate(passwordFile, new FileInfo(passwordFile).Length,
                    DateTime.UtcNow.AddDays(-5), 0);
                var relocation = new FileRelocation(candidate, recoveryPath);
                Assert.Throws<IOException>(() => cleaner.Plan(candidate));
                Assert.Throws<IOException>(() => cleaner.Move(relocation));
                Assert.Throws<IOException>(() => cleaner.Move(relocation, restoring: true));
                Assert.Throws<IOException>(() => cleaner.Purge(relocation));
                Assert.Equal(before, await DigestAsync(passwordFile));
            }
            await fixture.Store.ChangePasswordAsync(vault, key, newPassword, token);
            await Assert.ThrowsAsync<InvalidDataException>(() => fixture.Store.RestoreAsync(backup, newPassword, false, null, token));
            var restored = await fixture.Store.RestoreAsync(backup, oldPassword, false, null, token);
            Assert.NotEqual(vault.Path, restored.Path);
            restoredKey = await fixture.Store.UnlockAsync(restored, oldPassword, false, token);
            Assert.Single((await fixture.Store.ReadAsync(restored, restoredKey, token)).Files);
            File.Copy(Path.Combine(backup, "password.age"), Path.Combine(restored.Path, "catalog.age"), overwrite: true);
            await Assert.ThrowsAsync<InvalidDataException>(() => fixture.Store.ReadAsync(restored, restoredKey, token));
            Assert.Single((await fixture.Store.ReadAsync(vault, key, token)).Files);
        }
        finally
        {
            foreach (byte[] secret in new[] { oldPassword, newPassword, key, restoredKey }) VaultStore.Erase(secret);
        }
    }

    [Fact]
    public async Task CancelledExportRetainsPrivateStageAndRecordsItAcrossReopening()
    {
        using var fixture = new Fixture();
        var token = CancellationToken.None;
        byte[] password = Encoding.UTF8.GetBytes("Frase segura de prueba para exportar");
        var vault = await fixture.Store.CreateAsync("Exportación sintética", password, null, token);
        byte[] key = await fixture.Store.UnlockAsync(vault, password, false, token);
        try
        {
            string source = Path.Combine(fixture.Root, "muestra.txt");
            File.WriteAllText(source, "Datos sintéticos");
            await fixture.Store.ImportAsync(vault, key, [source], null, token);
            var file = Assert.Single((await fixture.Store.ReadAsync(vault, key, token)).Files);
            using var cancel = new CancellationTokenSource();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => fixture.Store.ExportAsync(vault, key,
                file, fixture.Root, new InlineProgress(cancel.Cancel), cancel.Token));
            var reopened = new VaultStore(fixture.Managed, Fixture.Engine);
            var interruption = Assert.Single(reopened.FindInterruptedExports(token));
            Assert.True(Directory.Exists(interruption.Path));
            var directory = new DirectoryInfo(interruption.Path);
            var acl = directory.GetAccessControl(System.Security.AccessControl.AccessControlSections.Access);
            Assert.True(acl.AreAccessRulesProtected);
            using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
            var rules = acl.GetAccessRules(true, true, typeof(System.Security.Principal.SecurityIdentifier));
            Assert.All(rules.Cast<System.Security.AccessControl.FileSystemAccessRule>(), rule =>
                Assert.Equal(identity.User, rule.IdentityReference));
            Assert.True(File.Exists(source));
            Assert.Empty(Directory.EnumerateDirectories(fixture.Root, "Guardian-exportado-*"));
            var scan = await StorageExplorer.ScanAsync(fixture.Root, false, (_, _) => Task.FromResult<string?>(null), token);
            Assert.DoesNotContain(scan.LargeFiles, entry => entry.Path.StartsWith(interruption.Path, StringComparison.OrdinalIgnoreCase));
            string moved = Path.Combine(fixture.Root, "destino-retirado");
            Directory.Move(interruption.Path, moved);
            var missing = Assert.Single(reopened.FindInterruptedExports(token));
            Assert.Equal(interruption.Path, missing.Path);
            Assert.Contains("no está disponible", missing.State);
            string published = await reopened.ExportAsync(vault, key, file, fixture.Root, null, token);
            Assert.Equal(await DigestAsync(source), await DigestAsync(Path.Combine(published, "muestra.txt")));
            Assert.Equal(missing, Assert.Single(reopened.FindInterruptedExports(token)));
        }
        finally { VaultStore.Erase(password); VaultStore.Erase(key); }
    }

    [Fact]
    public async Task RejectsASecondWriterBeforeUpdatingExistingVault()
    {
        using var fixture = new Fixture();
        byte[] secret = Encoding.UTF8.GetBytes("Frase sintética de coordinación");
        byte[] key = [];
        try
        {
            var vault = await fixture.Store.CreateAsync("Escritura exclusiva", secret, null, CancellationToken.None);
            key = await fixture.Store.UnlockAsync(vault, secret, false, CancellationToken.None);
            string file = Path.Combine(fixture.Root, "copia.txt");
            File.WriteAllText(file, "Archivo de prueba");
            using (var firstWriter = new FileStream(Path.Combine(vault.Path, ".vault-write.lock"),
                FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
            {
                await Assert.ThrowsAsync<IOException>(() =>
                    fixture.Store.ImportAsync(vault, key, [file], null, CancellationToken.None));
                Assert.Empty((await fixture.Store.ReadAsync(vault, key, CancellationToken.None)).Files);
            }
            await fixture.Store.ImportAsync(vault, key, [file], null, CancellationToken.None);
            Assert.Single((await fixture.Store.ReadAsync(vault, key, CancellationToken.None)).Files);
        }
        finally { VaultStore.Erase(secret); VaultStore.Erase(key); }
    }

    private static async Task WriteFixtureAsync(string path, int mebibytes)
    {
        var data = new byte[1024 * 1024];
        new Random(37).NextBytes(data);
        await using var stream = File.Create(path);
        for (int i = 0; i < mebibytes; i++) await stream.WriteAsync(data);
    }

    private static async Task<byte[]> DigestAsync(string path)
    {
        await using var file = File.OpenRead(path);
        return await SHA256.HashDataAsync(file);
    }

    private sealed class InlineProgress(Action cancel) : IProgress<int>
    {
        public void Report(int value) => cancel();
    }

    private sealed class Fixture : IDisposable
    {
        public static string Engine => Environment.GetEnvironmentVariable("GUARDIAN_VAULT_ENGINE") ??
            throw new InvalidOperationException("Ejecuta scripts/Test-Windows.ps1 para preparar el motor de prueba.");
        public string Root { get; } = Directory.CreateTempSubdirectory("vault-fixture-").FullName;
        public string Managed => Path.Combine(Root, "protegidas");
        public VaultStore Store => new(Managed, Engine);
        public void Dispose() => Directory.Delete(Root, recursive: true);
    }
}
