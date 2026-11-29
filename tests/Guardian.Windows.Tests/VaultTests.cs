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
