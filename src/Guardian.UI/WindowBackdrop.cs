using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace Guardian.UI;

internal static class WindowBackdrop
{
    public static void Apply(Window window, bool light, int material)
    {
        IntPtr handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero) return;

        int dark = light ? 0 : 1;
        _ = DwmSetWindowAttribute(handle, 20, ref dark, sizeof(int));
        int requested = SystemParameters.HighContrast ? 1 : material;
        bool accepted = OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22621) &&
            DwmSetWindowAttribute(handle, 38, ref requested, sizeof(int)) >= 0;
        bool useBackdrop = accepted && requested is 2 or 3;

        if (HwndSource.FromHwnd(handle)?.CompositionTarget is not { } target) return;
        if (useBackdrop)
        {
            target.BackgroundColor = Colors.Transparent;
            window.Background = Brushes.Transparent;
        }
        else
        {
            target.BackgroundColor = SystemColors.WindowColor;
            window.SetResourceReference(System.Windows.Controls.Control.BackgroundProperty, "BackgroundBrush");
        }
    }

    [DllImport("dwmapi.dll", ExactSpelling = true)]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
}
