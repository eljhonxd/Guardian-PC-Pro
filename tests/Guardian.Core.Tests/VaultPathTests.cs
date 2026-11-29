using Guardian.Core;

namespace Guardian.Core.Tests;

public sealed class VaultPathTests
{
    [Theory]
    [InlineData("../confidencial")]
    [InlineData("C:/Windows")]
    [InlineData("/raíz")]
    [InlineData("sub\\otro")]
    [InlineData("elemento/CON.txt")]
    [InlineData("elemento/LPT¹.txt")]
    [InlineData("elemento/archivo.")]
    [InlineData("elemento/archivo ")]
    [InlineData("elemento//otro")]
    [InlineData("elemento/x.txt:flujo")]
    [InlineData("respaldo.guardianvault/dato")]
    public void RejectsNamesWindowsCouldRedirect(string path) =>
        Assert.Throws<InvalidDataException>(() => VaultPaths.Segments(path));

    [Fact]
    public async Task OptimizerDoesNotEnterOrHashVaultsOrBackups()
    {
        var root = Directory.CreateTempSubdirectory("guardian-vault-exclusion-");
        try
        {
            string backup = Directory.CreateDirectory(Path.Combine(root.FullName, "Copia.GUARDIANVAULT")).FullName;
            File.WriteAllBytes(Path.Combine(backup, "privado.age"), [1]);
            File.WriteAllBytes(Path.Combine(root.FullName, "otra.age"), [1]);
            File.WriteAllBytes(Path.Combine(root.FullName, "uno.txt"), [1]);
            File.WriteAllBytes(Path.Combine(root.FullName, "dos.txt"), [1]);
            var hashed = new List<string>();
            Task<string?> Hash(StorageItem file, CancellationToken token)
            {
                hashed.Add(Path.GetFileName(file.Path));
                return Task.FromResult<string?>("synthetic");
            }
            var results = await StorageExplorer.ScanAsync(root.FullName, true, Hash, CancellationToken.None);
            Assert.Equal(2, results.Skipped);
            Assert.Equal(new[] { "dos.txt", "uno.txt" }, hashed.Order());
            await Assert.ThrowsAsync<ArgumentException>(() =>
                StorageExplorer.ScanAsync(backup, true, Hash, CancellationToken.None));
        }
        finally { root.Delete(recursive: true); }
    }
}
