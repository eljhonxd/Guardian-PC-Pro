using System.ComponentModel;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Guardian.Core;

namespace Guardian.Windows;

internal sealed class EtwRecovery
{
    private const string Prefix = "GuardianPCPro-";
    private const int MaxBytes = 8_192;
    private static readonly byte[] Purpose = Encoding.UTF8.GetBytes("Guardian PC Pro: reclamación local ETW v1");
    private readonly string path;

    internal sealed record Claim(string Name, Guid Identity, int Pid, long StartedUtcTicks);

    public EtwRecovery(string directory, int sessionId) => path = Path.Combine(directory, $"etw-recovery-{sessionId}.bin");

    public SensorHealth Recover()
    {
        try
        {
            var claim = Read();
            if (claim is null) return new(DiagnosticState.Available, "No hay una sesión ETW registrada para recuperar.");
            if (IsOwnerAlive(claim)) return new(DiagnosticState.Partial, "El proceso propietario de la sesión ETW sigue activo.");
            OwnedKernelSession.Recover(claim.Name, claim.Identity);
            File.Delete(path);
            return new(DiagnosticState.Available, "Recuperación de la sesión propia completada.");
        }
        catch (Exception error) when (error is IOException or InvalidDataException or ArgumentException or UnauthorizedAccessException or
            Win32Exception or CryptographicException or JsonException or InvalidOperationException)
        {
            return new(error is UnauthorizedAccessException or Win32Exception { NativeErrorCode: 5 or 1314 }
                ? DiagnosticState.PermissionDenied : DiagnosticState.Error,
                "Se conservó el registro ETW porque no se pudo verificar o recuperar la sesión propia.");
        }
    }

    public void Write(Claim claim)
    {
        Validate(claim);
        string directory = Path.GetDirectoryName(path)!;
        LocalPathGuard.ValidateExisting(directory);
        var temporary = Path.Combine(directory, $".etw-{Guid.NewGuid():N}.tmp");
        bool created = false;
        try
        {
            var bytes = ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(claim), Purpose, DataProtectionScope.CurrentUser);
            using (var stream = File.Open(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                created = true;
                stream.Write(bytes);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temporary, path);
            created = false;
        }
        finally
        {
            if (created) File.Delete(temporary);
        }
    }

    public void Complete(Claim expected)
    {
        try
        {
            if (Read() == expected && !OwnedKernelSession.IsPresent(expected.Name, expected.Identity))
                File.Delete(path);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or ArgumentException or UnauthorizedAccessException or
            Win32Exception or CryptographicException or JsonException or InvalidOperationException)
        {
            // Leave the protected claim available for the next diagnosis.
        }
    }

    private Claim? Read()
    {
        try { LocalPathGuard.ValidateExisting(path); }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
        using var stream = File.OpenRead(path);
        if (stream.Length is <= 0 or > MaxBytes) throw new InvalidDataException("Registro ETW fuera de tamaño.");
        var buffer = new byte[(int)stream.Length];
        stream.ReadExactly(buffer);
        var claim = JsonSerializer.Deserialize<Claim>(ProtectedData.Unprotect(buffer, Purpose, DataProtectionScope.CurrentUser))
            ?? throw new InvalidDataException("Registro ETW inválido.");
        Validate(claim);
        return claim;
    }

    private static bool IsOwnerAlive(Claim claim)
    {
        try
        {
            using var candidate = Process.GetProcessById(claim.Pid);
            return candidate.StartTime.ToUniversalTime().Ticks == claim.StartedUtcTicks && !candidate.HasExited;
        }
        catch (ArgumentException) { return false; }
    }

    private static void Validate(Claim claim)
    {
        if (claim.Identity == Guid.Empty || claim.Pid <= 0 || claim.StartedUtcTicks <= 0 ||
            !string.Equals(claim.Name, Prefix + claim.Identity.ToString("N"), StringComparison.Ordinal))
            throw new InvalidDataException("Identidad local ETW inválida.");
    }
}
