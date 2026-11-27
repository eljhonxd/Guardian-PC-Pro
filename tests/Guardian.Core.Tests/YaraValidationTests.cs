using System.Security.Cryptography;
using Guardian.ThreatDetection;

namespace Guardian.Core.Tests;

public sealed class YaraValidationTests
{
    [Fact]
    public async Task RejectsInvalidHashBeforeLaunchingAnyProcess()
    {
        var folder = Directory.CreateTempSubdirectory("guardian-yara-");
        try
        {
            string engine = Path.Combine(folder.FullName, "fake.exe");
            await File.WriteAllTextAsync(engine, "synthetic fixture");
            await Assert.ThrowsAsync<InvalidDataException>(() =>
                LocalYaraScanner.ScanAsync(engine, new string('0', 64), "", "", CancellationToken.None));
        }
        finally { folder.Delete(recursive: true); }
    }

    [Fact]
    public async Task RejectsRuleIncludesBeforeLaunchingAnyProcess()
    {
        var folder = Directory.CreateTempSubdirectory("guardian-yara-");
        try
        {
            string engine = Path.Combine(folder.FullName, "fake.exe");
            string rules = Path.Combine(folder.FullName, "synthetic.yar");
            byte[] content = "synthetic fixture"u8.ToArray();
            await File.WriteAllBytesAsync(engine, content);
            await File.WriteAllTextAsync(rules, "include \"another.yar\"");
            await Assert.ThrowsAsync<InvalidDataException>(() =>
                LocalYaraScanner.ScanAsync(engine, Convert.ToHexString(SHA256.HashData(content)), rules, "", CancellationToken.None));
        }
        finally { folder.Delete(recursive: true); }
    }
}
