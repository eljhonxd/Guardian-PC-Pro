using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security;
using Microsoft.Win32;
using Windows.Data.Xml.Dom;
using Windows.UI.Notifications;

namespace Guardian.UI;

internal enum AlertDestination : byte { History = 1, Sensors = 2 }

internal static class NativeAlertNotifications
{
    internal const string HistoryUri = "guardianpcpro-local://alertas";
    internal const string SensorsUri = "guardianpcpro-local://sensores";
    private const string AppId = "Guardian.PCPro";
    internal const string ToastXml = $"""
        <toast activationType="protocol" launch="{HistoryUri}">
          <visual><binding template="ToastGeneric">
            <text>Actividad para revisar</text>
            <text>Abre Guardian PC Pro para consultar la evidencia local.</text>
          </binding></visual>
          <actions>
            <action content="Ver historial" arguments="{HistoryUri}" activationType="protocol"/>
            <action content="Ver sensores" arguments="{SensorsUri}" activationType="protocol"/>
          </actions>
        </toast>
        """;

    internal static AlertDestination? Parse(string[] arguments) => arguments is [var uri] ? uri switch
    {
        // Windows ShellExecute adds a root slash to authority-only activation URIs.
        HistoryUri or HistoryUri + "/" => AlertDestination.History,
        SensorsUri or SensorsUri + "/" => AlertDestination.Sensors,
        _ => null
    } : null;

    internal static bool TryShow()
    {
        try
        {
            using var command = Registry.CurrentUser.OpenSubKey(@"Software\Classes\guardianpcpro-local\shell\open\command");
            string? executable = Environment.ProcessPath;
            if (executable is null || command?.GetValue(null) is not string registered ||
                !string.Equals(registered, $"\"{executable}\" \"%1\"", StringComparison.OrdinalIgnoreCase)) return false;

            var notifier = ToastNotificationManager.CreateToastNotifier(AppId);
            if (notifier.Setting != NotificationSetting.Enabled) return true;
            var content = new XmlDocument();
            content.LoadXml(ToastXml);
            notifier.Show(new ToastNotification(content)
            {
                ExpirationTime = DateTimeOffset.UtcNow.AddMinutes(5),
                NotificationMirroring = NotificationMirroring.Disabled
            });
            return true;
        }
        catch (Exception error) when (error is COMException or IOException or UnauthorizedAccessException or
            SecurityException or InvalidOperationException)
        {
            return false;
        }
    }
}

internal static class AlertActivationChannel
{
    private const PipeOptions Options = PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly;

    internal static async Task ForwardAsync(string name, AlertDestination destination)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(1));
        try
        {
            using var pipe = new NamedPipeClientStream(".", name, PipeDirection.Out, Options);
            await pipe.ConnectAsync(timeout.Token).ConfigureAwait(false);
            await pipe.WriteAsync(new byte[] { (byte)destination }, timeout.Token).ConfigureAwait(false);
        }
        catch (Exception error) when (error is IOException or OperationCanceledException or UnauthorizedAccessException)
        {
            System.Diagnostics.Debug.WriteLine(error.GetType().Name);
        }
    }

    internal static async Task ListenAsync(string name, Action<AlertDestination> open, CancellationToken token)
    {
        var value = new byte[1];
        while (!token.IsCancellationRequested)
        {
            try
            {
                using var pipe = new NamedPipeServerStream(name, PipeDirection.In, 1, PipeTransmissionMode.Byte, Options);
                await pipe.WaitForConnectionAsync(token).ConfigureAwait(false);
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                timeout.CancelAfter(TimeSpan.FromSeconds(1));
                if (await pipe.ReadAsync(value, timeout.Token).ConfigureAwait(false) == 1 &&
                    value[0] is (byte)AlertDestination.History or (byte)AlertDestination.Sensors)
                    open((AlertDestination)value[0]);
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested) { }
            catch (OperationCanceledException) { return; }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                System.Diagnostics.Debug.WriteLine(error.GetType().Name);
                return;
            }
        }
    }
}
