using System.Globalization;

namespace Guardian.Core;

public sealed record FileReadObservation(DateTimeOffset ObservedUtc, string RelativePath, int? Pid,
    string? ImagePath, string? Application = null, string? ConcurrentEndpoints = null, string Operation = "Lectura/listado")
{
    public static FileReadObservation? FromAudit(DateTimeOffset observed, IReadOnlyDictionary<string, string> fields,
        IReadOnlyList<string> folders, bool onlyRead = true)
    {
        if (!fields.TryGetValue("ObjectType", out var type) || type != "File" ||
            !TryHex(fields.GetValueOrDefault("AccessMask"), out var mask) || (onlyRead && (mask & 1) == 0) ||
            !fields.TryGetValue("ObjectName", out var path) || !Path.IsPathFullyQualified(path)) return null;

        string fullPath;
        try { fullPath = Path.GetFullPath(path); }
        catch (Exception error) when (error is ArgumentException or IOException or NotSupportedException) { return null; }

        var operations = new List<string>(4);
        if ((mask & 1) != 0) operations.Add("Lectura/listado");
        if (!onlyRead)
        {
            if ((mask & 0x6) != 0) operations.Add("Escritura");
            if ((mask & 0x110) != 0) operations.Add("Cambio de atributos");
            if ((mask & 0x10040) != 0) operations.Add("Acceso de eliminación");
        }
        if (operations.Count == 0) return null;
        string operation = string.Join(" + ", operations);

        foreach (var folder in folders.OrderByDescending(folder => folder.Length))
        {
            var prefix = Path.TrimEndingDirectorySeparator(folder) + Path.DirectorySeparatorChar;
            if (!fullPath.StartsWith(prefix, OperatingSystem.IsWindows()
                ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)) continue;

            int? pid = TryHex(fields.GetValueOrDefault("ProcessId"), out var number) && number is > 0 and <= int.MaxValue
                ? (int)number : null;
            string? image = fields.GetValueOrDefault("ProcessName");
            return new(observed, fullPath[prefix.Length..], pid, string.IsNullOrWhiteSpace(image) || image == "-" ? null : image, Operation: operation);
        }
        return null;
    }

    private static bool TryHex(string? input, out uint value)
    {
        value = 0;
        return input is not null && input.StartsWith("0x", StringComparison.OrdinalIgnoreCase) &&
            uint.TryParse(input.AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out value);
    }
}

public static class ObservationCorrelation
{
    public static FileReadObservation Match(FileReadObservation entry, DateTimeOffset snapshotTime,
        IReadOnlyList<ProcessObservation> processes, IReadOnlyList<ConnectionObservation> connections)
    {
        if (entry.Pid is not int pid || entry.ImagePath is null ||
            snapshotTime < entry.ObservedUtc || snapshotTime - entry.ObservedUtc > TimeSpan.FromSeconds(30))
            return entry;

        var process = processes.FirstOrDefault(item => item.Pid == pid &&
            item.StartedUtc <= entry.ObservedUtc && string.Equals(item.Executable, entry.ImagePath, StringComparison.OrdinalIgnoreCase));
        if (process?.StartedUtc is not DateTimeOffset started) return entry;

        var endpoints = connections.Where(item => item.Pid == pid && item.OwnerStartedUtc == started)
            .Select(item => item.RemoteEndpoint).OfType<string>().Distinct().Take(8);
        return entry with { Application = process.Name, ConcurrentEndpoints = string.Join(", ", endpoints) };
    }
}
