using System.Runtime.InteropServices;
using System.Security;
using Guardian.Core;
using Microsoft.Win32;

namespace Guardian.Windows;

public sealed record StartupItem(string Name, string Command, string Source);
public sealed record FirewallProfile(string Name, bool Enabled);

public sealed partial class SystemInventory
{
    public SensorResult<IReadOnlyList<StartupItem>> ReadStartup()
    {
        var items = new List<StartupItem>();
        bool partial = false;
        foreach (var (hive, view) in new[] { (RegistryHive.CurrentUser, RegistryView.Registry64),
            (RegistryHive.LocalMachine, RegistryView.Registry64), (RegistryHive.LocalMachine, RegistryView.Registry32) })
        {
            try
            {
                using var root = RegistryKey.OpenBaseKey(hive, view);
                foreach (var subkey in new[] { "Run", "RunOnce" })
                {
                    using var key = root.OpenSubKey($@"Software\Microsoft\Windows\CurrentVersion\{subkey}");
                    if (key is null) continue;
                    foreach (var name in key.GetValueNames())
                        if (key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) is string value)
                            items.Add(new(name, value, $"{hive} · {view} · {subkey}"));
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException) { partial = true; }
        }

        foreach (var folder in new[] { Environment.SpecialFolder.Startup, Environment.SpecialFolder.CommonStartup })
        {
            try
            {
                string path = Environment.GetFolderPath(folder);
                if (string.IsNullOrEmpty(path)) continue;
                foreach (var file in Directory.EnumerateFiles(path).Where(file =>
                    !Path.GetFileName(file).Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)))
                    items.Add(new(Path.GetFileName(file), file, folder == Environment.SpecialFolder.Startup ? "Inicio del usuario" : "Inicio común"));
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { partial = true; }
        }
        return new(items, partial ? SensorState.Partial : SensorState.Available, "Registro y carpetas de inicio",
            partial ? "Algunas fuentes no se pudieron leer." : null);
    }

    public SensorResult<IReadOnlyList<FirewallProfile>> ReadFirewall()
    {
        object? instance = null;
        try
        {
            var policyType = Type.GetTypeFromProgID("HNetCfg.FwPolicy2");
            if (policyType is not null) instance = Activator.CreateInstance(policyType);
            if (instance is null) return new([], SensorState.Unavailable, "Windows · INetFwPolicy2");
            dynamic policy = instance;
            int active = policy.CurrentProfileTypes;
            var profiles = new List<FirewallProfile>();
            foreach (var (flag, label) in new[] { (1, "Dominio"), (2, "Privado"), (4, "Público") })
                if ((active & flag) != 0) profiles.Add(new(label, (bool)policy.FirewallEnabled[flag]));
            return new(profiles, profiles.Count == 0 ? SensorState.Unavailable : SensorState.Available,
                "Windows · INetFwPolicy2", profiles.Count == 0 ? "Windows no informó perfiles activos." : null);
        }
        catch (Exception error) when (error is COMException or UnauthorizedAccessException
            or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
        {
            var state = error is UnauthorizedAccessException or { HResult: unchecked((int)0x80070005) }
                ? SensorState.PermissionDenied : SensorState.Error;
            return new([], state, "Windows · INetFwPolicy2", error.GetType().Name);
        }
        finally
        {
            if (instance is not null && Marshal.IsComObject(instance)) Marshal.ReleaseComObject(instance);
        }
    }
}
