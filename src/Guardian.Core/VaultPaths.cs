namespace Guardian.Core;

public static class VaultPaths
{
    public const string VaultExtension = ".guardianvault";
    public const string ExportPrefix = ".guardian-decrypted-";

    public static bool IsProtected(string path) => path.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
        .Any(part => part.EndsWith(VaultExtension, StringComparison.OrdinalIgnoreCase) ||
            part.StartsWith(ExportPrefix, StringComparison.OrdinalIgnoreCase) ||
            part.EndsWith(".age", StringComparison.OrdinalIgnoreCase));

    public static string[] Segments(string relative)
    {
        if (relative.Length is < 1 or > 1024) throw BadName();
        var parts = relative.Split('/');
        if (parts.Length > 32) throw BadName();
        foreach (string part in parts)
        {
            if (part.Length is < 1 or > 180 || part[^1] is '.' or ' ' ||
                part.Any(ch => ch < 32 || "<>:\"\\|?*".Contains(ch)) || IsProtected(part))
                throw BadName();
            string stem = part.Split('.', 2)[0].TrimEnd().ToUpperInvariant();
            if (stem is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$" ||
                (stem.Length == 4 && (stem.StartsWith("COM", StringComparison.Ordinal) ||
                    stem.StartsWith("LPT", StringComparison.Ordinal)) && "0123456789¹²³".Contains(stem[^1])))
                throw BadName();
        }
        return parts;
    }

    private static InvalidDataException BadName() => new("La bóveda contiene una ruta incompatible o fuera de su ámbito.");
}
