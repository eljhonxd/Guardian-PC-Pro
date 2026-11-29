using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;

if (args.Length != 4) throw new ArgumentException("Faltan la biblioteca, el motor YARA, Handle y la carpeta de resultados.");
string directory = Directory.CreateDirectory(args[3]).FullName;
string engine = Path.GetFullPath(args[1]);
string digest = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(engine)));
string rules = Path.Combine(directory, "synthetic.yar");
string target = Path.Combine(directory, "synthetic.txt");
File.WriteAllText(rules, "rule benign { condition: false }");
File.WriteAllText(target, "Muestra local de prueba");
var library = Assembly.LoadFrom(Path.GetFullPath(args[0]));
var scan = library.GetType("Guardian.ThreatDetection.LocalYaraScanner", throwOnError: true)!
    .GetMethod("ScanAsync")!.CreateDelegate<Func<string, string, string, string, CancellationToken, Task<string>>>();
await scan(engine, digest, rules, target, CancellationToken.None);
using var process = Process.GetCurrentProcess();
async Task<(int Handles, int Pipes)> ReadAsync()
{
    var si = new ProcessStartInfo(args[2]) { UseShellExecute = false, RedirectStandardOutput = true };
    foreach (var arg in new[] { "-accepteula", "-nobanner", "-a", "-p", process.Id.ToString() }) si.ArgumentList.Add(arg);
    using var counter = Process.Start(si) ?? throw new IOException("No se inició el contador.");
    using var reader = counter.StandardOutput;
    int pipes = 0;
    bool seen = false;
    while (await reader.ReadLineAsync() is { } row)
    {
        if (row.Contains("EtwRegistration", StringComparison.OrdinalIgnoreCase)) seen = true;
        if (row.Contains(@"\Device\NamedPipe\", StringComparison.OrdinalIgnoreCase) ||
            row.TrimEnd().EndsWith(@"\Device\NamedPipe", StringComparison.OrdinalIgnoreCase)) pipes++;
    }
    await counter.WaitForExitAsync();
    if (counter.ExitCode != 0 || !seen) throw new IOException("No se pudo enumerar el proceso de prueba.");
    process.Refresh();
    return (process.HandleCount, pipes);
}

_ = await ReadAsync();
var before = await ReadAsync();
for (int i = 0; i < 32; i++) await scan(engine, digest, rules, target, CancellationToken.None);
var after = await ReadAsync();
File.WriteAllText(Path.Combine(directory, "conductos.json"), JsonSerializer.Serialize(new
{
    sha256Biblioteca = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(args[0]))),
    sha256Yara = digest, consultas = 32, handlesAntes = before.Handles, handlesDespues = after.Handles,
    conductosConNombreVisibleAntes = before.Pipes, conductosConNombreVisibleDespues = after.Pipes
}, new JsonSerializerOptions { WriteIndented = true }));
