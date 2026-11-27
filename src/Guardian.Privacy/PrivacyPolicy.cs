using Microsoft.Win32;
using System.Security;

namespace Guardian.Privacy;

public sealed record DevicePrivacyPolicy(string Device, string Policy);

public static class PrivacyPolicy
{
    public static IReadOnlyList<DevicePrivacyPolicy> Read()
    {
        try
        {
            using var registry = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var key = registry.OpenSubKey(@"SOFTWARE\Policies\Microsoft\Windows\AppPrivacy");
            return
            [
                new("Cámara", Describe(key?.GetValue("LetAppsAccessCamera"))),
                new("Micrófono", Describe(key?.GetValue("LetAppsAccessMicrophone")))
            ];
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException)
        {
            return [new("Cámara", "Política no disponible"), new("Micrófono", "Política no disponible")];
        }
    }

    private static string Describe(object? value) => value switch
    {
        0 => "Control del usuario",
        1 => "Permitir por política",
        2 => "Denegar por política",
        null => "Sin política administrativa predeterminada",
        _ => "Valor de política desconocido"
    };
}
