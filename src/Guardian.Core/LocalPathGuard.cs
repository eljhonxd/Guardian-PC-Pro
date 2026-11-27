namespace Guardian.Core;

public static class LocalPathGuard
{
    public static void ValidateExisting(string path) => Validate(path, allowMissing: false);

    public static void ValidateCreation(string path) => Validate(path, allowMissing: true);

    private static void Validate(string path, bool allowMissing)
    {
        string? root = Path.GetPathRoot(path);
        if (!Path.IsPathFullyQualified(path) || root is null ||
            !string.Equals(Path.GetFullPath(path), path, OperatingSystem.IsWindows()
                ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
            throw new ArgumentException("Selecciona una ruta local absoluta y canónica.");

        if (OperatingSystem.IsWindows() && (root.Length != 3 || root[1] != ':' ||
            new DriveInfo(root).DriveType is not (DriveType.Fixed or DriveType.Removable)))
            throw new ArgumentException("Selecciona una ruta de una unidad local.");

        string prefix = root;
        foreach (string segment in path[root.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            if (OperatingSystem.IsWindows() && segment.Contains(':'))
                throw new ArgumentException("Selecciona una ruta de archivos local.");
            prefix = Path.Combine(prefix, segment);
            FileAttributes attributes;
            try { attributes = File.GetAttributes(prefix); }
            catch (Exception error) when (allowMissing && error is (FileNotFoundException or DirectoryNotFoundException))
            {
                return;
            }
            if ((attributes & FileAttributes.ReparsePoint) != 0)
                throw new ArgumentException("Selecciona una ruta sin enlaces ni redirecciones.");
        }
    }
}
