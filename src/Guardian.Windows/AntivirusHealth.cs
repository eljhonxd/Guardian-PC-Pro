using System.Runtime.InteropServices;
using Guardian.Core;

namespace Guardian.Windows;

public static class AntivirusHealth
{
    private const uint AntivirusProvider = 4;

    public static SensorResult<string> Read()
    {
        const string source = "Centro de seguridad de Windows";
        int result, health;
        try { result = WscGetSecurityProviderHealth(AntivirusProvider, out health); }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException)
        {
            return new("Sensor no disponible", SensorState.Unavailable, source,
                "Esta edición de Windows no ofrece la API del Centro de seguridad.");
        }
        if (result != 0)
            return new("Sensor no disponible", SensorState.Unavailable, source, $"HRESULT 0x{result:X8}");
        string status = health switch
        {
            0 => "El Centro de seguridad informa un estado correcto.",
            1 => "El Centro de seguridad informa que el antivirus no se supervisa.",
            2 => "El Centro de seguridad indica un estado que requiere atención.",
            3 => "El Centro de seguridad informa que la protección está en pausa.",
            _ => "El Centro de seguridad informó un estado desconocido."
        };
        return new(status, health is >= 0 and <= 3 ? SensorState.Available : SensorState.Partial, source);
    }

    [DllImport("wscapi.dll", ExactSpelling = true)]
    private static extern int WscGetSecurityProviderHealth(uint providers, out int health);
}
