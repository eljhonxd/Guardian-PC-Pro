using System.Net;

namespace Guardian.Core;

public sealed record ConnectionReference(string Executable, IReadOnlyList<string> Endpoints)
{
    public static string[] Parse(string value)
    {
        var endpoints = new HashSet<string>(StringComparer.Ordinal);
        foreach (var part in value.Split(new[] { '\r', '\n', ',', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!TryEndpoint(part, out var endpoint))
                throw new ArgumentException("Escribe una IP y su puerto. Para IPv6 usa corchetes, por ejemplo [2001:db8::1]:443.");
            endpoints.Add(endpoint.ToString());
        }
        if (endpoints.Count > 50) throw new ArgumentException("Guarda como máximo 50 destinos por aplicación.");
        return endpoints.Order(StringComparer.Ordinal).ToArray();
    }

    public static bool TryEndpoint(string? text, out IPEndPoint endpoint)
    {
        endpoint = new(IPAddress.None, 0);
        if (text is null || !IPEndPoint.TryParse(text, out var parsed) || parsed.Port == 0) return false;
        if (parsed.Address.IsIPv4MappedToIPv6) parsed = new(parsed.Address.MapToIPv4(), parsed.Port);
        if (parsed.Address.Equals(IPAddress.Any) || parsed.Address.Equals(IPAddress.IPv6Any)) return false;
        endpoint = parsed;
        return true;
    }
}

public sealed record BurstExclusions(IReadOnlyList<string> Directories, IReadOnlyList<string> Extensions)
{
    public static BurstExclusions Empty { get; } = new([], []);

    public bool Matches(string? path)
    {
        if (path is null) return false;
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (Extensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase)) return true;
        return Directories.Any(directory => IsInside(path, directory, comparison));
    }

    public static bool IsInside(string path, string directory, StringComparison comparison) =>
        string.Equals(Path.TrimEndingDirectorySeparator(path), Path.TrimEndingDirectorySeparator(directory), comparison) ||
        path.StartsWith(Path.EndsInDirectorySeparator(directory) ? directory : directory + Path.DirectorySeparatorChar, comparison);
}
