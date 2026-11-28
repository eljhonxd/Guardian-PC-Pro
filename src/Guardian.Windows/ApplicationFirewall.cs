using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace Guardian.Windows;

public sealed class ApplicationFirewall
{
    private const string Group = "Guardian PC Pro";
    private const string Description = "Bloqueo saliente opcional administrado por Guardian PC Pro.";
    private const int Outbound = 2;
    private const int Block = 0;
    private const int AnyProtocol = 256;
    private const int AllProfiles = int.MaxValue;

    public bool Read(string path) => WithRules(path, (rules, name) => IsOwnedRule(rules, name, path));

    public void SetBlocked(string path, bool blocked)
    {
        WithRules(path, (rules, name) =>
        {
            if (IsOwnedRule(rules, name, path) == blocked) return true;
            if (!blocked)
            {
                rules.Remove(name);
                return true;
            }

            dynamic rule = Create("HNetCfg.FWRule");
            try
            {
                rule.Name = name;
                rule.Description = Description;
                rule.Grouping = Group;
                rule.ApplicationName = path;
                rule.Direction = Outbound;
                rule.Action = Block;
                rule.Protocol = AnyProtocol;
                rule.Profiles = AllProfiles;
                rule.Enabled = true;
                rules.Add(rule);
                return true;
            }
            finally { Release(rule); }
        });
    }

    private static bool IsOwnedRule(dynamic rules, string name, string path)
    {
        object? existing = null;
        try
        {
            try { existing = rules.Item(name); }
            // COM interop can translate ERROR_FILE_NOT_FOUND to FileNotFoundException.
            catch (Exception error) when (error.HResult is unchecked((int)0x80070002) or unchecked((int)0x80070490))
            {
                return false;
            }
            if (existing is null) return false;
            dynamic rule = existing;
            if ((string)rule.Grouping != Group || (string)rule.Description != Description ||
                !string.Equals((string)rule.ApplicationName, path, StringComparison.OrdinalIgnoreCase) ||
                (int)rule.Direction != Outbound || (int)rule.Action != Block || (int)rule.Protocol != AnyProtocol ||
                (int)rule.Profiles != AllProfiles || !(bool)rule.Enabled)
                throw new InvalidOperationException("La regla cambió fuera de Guardian. Revísala en el Firewall de Windows.");
            return true;
        }
        finally { Release(existing); }
    }

    private static T WithRules<T>(string path, Func<dynamic, string, T> operation)
    {
        string full = Path.GetFullPath(path);
        if (!string.Equals(full, path, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(Path.GetExtension(full), ".exe", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Selecciona la ruta completa de un ejecutable.");

        var name = "Guardian PC Pro · " + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(full.ToUpperInvariant())));
        dynamic policy = Create("HNetCfg.FwPolicy2");
        object? rules = null;
        try
        {
            rules = policy.Rules;
            return operation(rules!, name);
        }
        finally
        {
            Release(rules);
            Release(policy);
        }
    }

    private static object Create(string programId) =>
        Type.GetTypeFromProgID(programId) is { } type && Activator.CreateInstance(type) is { } instance
            ? instance : throw new InvalidOperationException("La API del firewall de Windows no está disponible.");

    private static void Release(object? value)
    {
        if (value is not null && Marshal.IsComObject(value)) Marshal.ReleaseComObject(value);
    }
}
