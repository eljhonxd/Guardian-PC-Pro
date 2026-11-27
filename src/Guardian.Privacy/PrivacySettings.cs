using System.Diagnostics;

namespace Guardian.Privacy;

public static class PrivacySettings
{
    public static void Open(string device)
    {
        var uri = device switch
        {
            "camera" => "ms-settings:privacy-webcam",
            "microphone" => "ms-settings:privacy-microphone",
            _ => throw new ArgumentException("Dispositivo desconocido.", nameof(device))
        };
        using var process = Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true });
    }
}
