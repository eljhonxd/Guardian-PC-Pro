using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Guardian.ThreatDetection;

public static partial class LocalYaraScanner
{
    [GeneratedRegex(@"\b(?:include|import)\b", RegexOptions.CultureInvariant)]
    private static partial Regex ExternalDirectives();

    public static async Task<string> ScanAsync(string engine, string expectedSha256, string rules, string target,
        CancellationToken cancellationToken)
    {
        if (expectedSha256.Length != 64 || !expectedSha256.All(Uri.IsHexDigit))
            throw new ArgumentException("Introduce los 64 caracteres del SHA-256 del motor confiable.");

        using var executable = File.OpenRead(engine);
        if (executable.Length > 64 * 1024 * 1024) throw new InvalidDataException("El binario YARA supera el límite local.");
        string actual = Convert.ToHexString(await SHA256.HashDataAsync(executable, cancellationToken));
        if (!actual.Equals(expectedSha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("El SHA-256 del motor no coincide.");

        using var ruleFile = File.OpenRead(rules);
        if (ruleFile.Length is 0 or > 65536) throw new InvalidDataException("Las reglas deben ocupar entre 1 y 65 536 bytes.");
        var data = new byte[(int)ruleFile.Length];
        await ruleFile.ReadExactlyAsync(data, cancellationToken);
        var source = new UTF8Encoding(false, true).GetString(data);
        if (source.Contains('\0') || ExternalDirectives().IsMatch(source))
            throw new InvalidDataException("Usa reglas de texto sin directivas include o import.");

        if (!Path.IsPathFullyQualified(rules) || !Path.IsPathFullyQualified(target))
            throw new ArgumentException("YARA requiere rutas absolutas para las reglas y el archivo.");
        using var input = File.OpenRead(target);
        if (input.Length > 64 * 1024 * 1024) throw new InvalidDataException("El archivo seleccionado supera el límite de 64 MiB.");

        var options = new ProcessStartInfo(engine)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true,
            RedirectStandardError = true, WorkingDirectory = Path.GetDirectoryName(engine)!
        };
        foreach (var argument in new[] { "--timeout=10", rules, target }) options.ArgumentList.Add(argument);
        cancellationToken.ThrowIfCancellationRequested();
        using var process = Process.Start(options) ?? throw new InvalidOperationException("No se pudo iniciar YARA.");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        using var outputReader = process.StandardOutput;
        using var errorReader = process.StandardError;
        var stdout = ReadBoundedAsync(outputReader, timeout.Token);
        var stderr = ReadBoundedAsync(errorReader, timeout.Token);
        try
        {
            await Task.WhenAll(process.WaitForExitAsync(timeout.Token), stdout, stderr);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new InvalidOperationException("La consulta local de YARA agotó su plazo.");
        }
        finally
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                    await process.WaitForExitAsync(CancellationToken.None);
                }
            }
            catch (InvalidOperationException) { /* The child already exited. */ }
        }

        if (process.ExitCode != 0) throw new InvalidOperationException($"YARA rechazó el análisis (código {process.ExitCode}).");
        return string.IsNullOrWhiteSpace(stdout.Result)
            ? "YARA no informó coincidencias con las reglas seleccionadas."
            : "Requiere revisión · coincidencias YARA.\n" + stdout.Result.Replace(target, Path.GetFileName(target), StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<string> ReadBoundedAsync(StreamReader reader, CancellationToken token)
    {
        var result = new StringBuilder();
        var buffer = new char[1024];
        int read;
        while ((read = await reader.ReadAsync(buffer, token)) > 0)
        {
            int remaining = 8192 - result.Length;
            if (remaining > 0) result.Append(buffer, 0, Math.Min(read, remaining));
        }
        return result.ToString();
    }
}
