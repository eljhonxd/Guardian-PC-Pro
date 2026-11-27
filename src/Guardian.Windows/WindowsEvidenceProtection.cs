using System.Security.Cryptography;
using System.Text;
using Guardian.Core;

namespace Guardian.Windows;

public sealed class WindowsEvidenceProtection : IEventEvidenceProtection
{
    private const DataProtectionScope Scope = DataProtectionScope.CurrentUser;
    private static readonly byte[] Purpose = "Guardian PC Pro · SQLite Evidence v1"u8.ToArray();

    public byte[] Protect(string evidence)
    {
        byte[] clear = Encoding.UTF8.GetBytes(evidence);
        try { return ProtectedData.Protect(clear, Purpose, Scope); }
        finally { CryptographicOperations.ZeroMemory(clear); }
    }

    public string Unprotect(byte[] protectedEvidence)
    {
        byte[] clear = ProtectedData.Unprotect(protectedEvidence, Purpose, Scope);
        try { return Encoding.UTF8.GetString(clear); }
        finally { CryptographicOperations.ZeroMemory(clear); }
    }
}
