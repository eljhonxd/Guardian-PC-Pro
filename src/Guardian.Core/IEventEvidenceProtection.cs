namespace Guardian.Core;

public interface IEventEvidenceProtection
{
    byte[] Protect(string evidence);
    string Unprotect(byte[] protectedEvidence);
}
