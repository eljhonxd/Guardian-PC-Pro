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
        // WPF needs the extended frame before it can paint transparent client pixels.
        bool useBackdrop = accepted && requested is 2 or 3;
        var frame = new FrameMargins(useBackdrop ? -1 : 0);
        useBackdrop = DwmExtendFrameIntoClientArea(handle, ref frame) >= 0 && useBackdrop;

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

    [StructLayout(LayoutKind.Sequential)]
    private struct FrameMargins(int extent)
    {
        public int Left = extent;
        public int Right = extent;
        public int Top = extent;
        public int Bottom = extent;
    }

    [DllImport("dwmapi.dll", ExactSpelling = true)]
    private static extern int DwmExtendFrameIntoClientArea(IntPtr window, ref FrameMargins frame);

    [DllImport("dwmapi.dll", ExactSpelling = true)]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
}
