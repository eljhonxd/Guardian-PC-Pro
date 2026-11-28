using System.Collections;
using System.Runtime.InteropServices;
using System.Security;
using Guardian.Core;
using Microsoft.CSharp.RuntimeBinder;

namespace Guardian.Windows;

public sealed record FirewallRuleInfo(string Name, string Direction, string Action, bool Enabled,
    string Profiles, string Application, string Protocol)
{
    public string Status => Enabled ? "Habilitada" : "Deshabilitada";
}

public sealed partial class SystemInventory
{
    public SensorResult<IReadOnlyList<FirewallRuleInfo>> ReadFirewallRules(CancellationToken token)
    {
        const string source = "Windows · INetFwPolicy2.Rules";
        const int limit = 3_000;
        object? owner = null, rules = null;
        var items = new List<FirewallRuleInfo>();
        bool partial = false;
        try
        {
            token.ThrowIfCancellationRequested();
            var type = Type.GetTypeFromProgID("HNetCfg.FwPolicy2");
            owner = type is null ? null : Activator.CreateInstance(type);
            if (owner is null) return new([], SensorState.Unavailable, source);
            rules = ((dynamic)owner).Rules;
            if (rules is not IEnumerable inventory)
                return new([], SensorState.Error, source, "Windows no devolvió una colección de reglas.");

            int visited = 0;
            foreach (object rule in inventory)
            {
                try
                {
                    token.ThrowIfCancellationRequested();
                    if (visited++ == limit) { partial = true; break; }
                    dynamic value = rule;
                    items.Add(new((string)value.Name, (int)value.Direction switch { 1 => "Entrada", 2 => "Salida", _ => "—" },
                        (int)value.Action switch { 0 => "Bloqueo", 1 => "Permiso", _ => "—" },
                        (bool)value.Enabled, DescribeProfiles((int)value.Profiles), (string?)value.ApplicationName ?? "",
                        (int)value.Protocol switch { 6 => "TCP", 17 => "UDP", 1 => "ICMPv4", 58 => "ICMPv6", 256 => "Cualquiera", int n => $"{n}" }));
                }
                catch (Exception error) when (IsFirewallError(error)) { partial = true; }
                finally { ReleaseCom(rule); }
            }
            return new(items, partial ? SensorState.Partial : SensorState.Available, source,
                partial ? "Algunas reglas no se pudieron consultar o se alcanzó el límite de 3000." : null);
        }
        catch (Exception error) when (IsFirewallError(error))
        {
            var reason = error is UnauthorizedAccessException or SecurityException or { HResult: unchecked((int)0x80070005) }
                ? SensorState.PermissionDenied : SensorState.Error;
            return new(items, items.Count > 0 ? SensorState.Partial : reason, source,
                "Windows limitó el inventario de reglas.");
        }
        finally
        {
            ReleaseCom(rules);
            ReleaseCom(owner);
        }
    }

    private static string DescribeProfiles(int profiles)
    {
        var known = new[] { (Id: 1, Name: "Dominio"), (Id: 2, Name: "Privado"), (Id: 4, Name: "Público") };
        return profiles == 0 ? "—" : string.Join(", ", known.Where(profile => (profile.Id & profiles) != 0).Select(profile => profile.Name));
    }

    private static bool IsFirewallError(Exception error) => error is COMException or RuntimeBinderException or
        UnauthorizedAccessException or SecurityException or InvalidCastException;

    private static void ReleaseCom(object? value)
    {
        if (value is not null && Marshal.IsComObject(value)) Marshal.ReleaseComObject(value);
    }
}
