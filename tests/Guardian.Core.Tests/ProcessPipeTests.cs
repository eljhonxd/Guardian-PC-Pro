using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Guardian.ThreatDetection;

namespace Guardian.Core.Tests;

public sealed class ProcessPipeTests
{
    private sealed class ProcFileSystemFactAttribute : FactAttribute
    {
        public ProcFileSystemFactAttribute()
        {
            if (!OperatingSystem.IsLinux()) Skip = "Comprueba los inodos de las tuberías usando procfs en Linux.";
        }
    }

    [ProcFileSystemFact]
    public async Task ClosingAnEngineReleasesBothSpecificPipeDescriptorsImmediately()
    {
        if (!OperatingSystem.IsLinux()) return;
        var fixture = Directory.CreateTempSubdirectory("guardian-pipes-");
        try
        {
            string engine = Path.Combine(fixture.FullName, "fixture.sh");
            await File.WriteAllTextAsync(engine, "#!/bin/sh\nreadlink /proc/$$/fd/1 /proc/$$/fd/2\n");
            File.SetUnixFileMode(engine, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            string rules = Path.Combine(fixture.FullName, "synthetic.yar");
            string target = Path.Combine(fixture.FullName, "synthetic.txt");
            await File.WriteAllTextAsync(rules, "rule synthetic { condition: false }");
            await File.WriteAllTextAsync(target, "contenido sintético");
            string hash = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(engine)));
            for (int attempt = 0; attempt < 4; attempt++)
            {
                string observed = await LocalYaraScanner.ScanAsync(engine, hash, rules, target, CancellationToken.None);
                string[] pipes = Regex.Matches(observed, @"pipe:\[\d+\]").Select(match => match.Value).Distinct().ToArray();
                Assert.Equal(2, pipes.Length);
                var open = Directory.EnumerateFileSystemEntries("/proc/self/fd").Select(path => new FileInfo(path).LinkTarget);
                Assert.Empty(open.Intersect(pipes));
            }
        }
        finally { fixture.Delete(recursive: true); }
    }
}
