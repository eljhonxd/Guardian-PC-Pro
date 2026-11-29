using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

public static class GuardianDesktopNative
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr OpenInputDesktop(uint flags, bool inherit, uint access);
    [DllImport("user32.dll")] private static extern bool CloseDesktop(IntPtr handle);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool GetUserObjectInformation(IntPtr handle, int index, StringBuilder result, uint size, out uint needed);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
    [DllImport("user32.dll")] private static extern bool ShowWindowAsync(IntPtr window, int command);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out Rect bounds);
    [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr window, out Rect bounds);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out Rect bounds, int size);
    [DllImport("dwmapi.dll")] private static extern int DwmFlush();
    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool SetProcessDpiAwarenessContext(IntPtr context);

    private delegate bool WindowVisitor(IntPtr window, IntPtr state);
    [DllImport("user32.dll")] private static extern bool EnumWindows(WindowVisitor visit, IntPtr state);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr window, StringBuilder text, int capacity);

    public static IntPtr FindVisibleWindow(int expectedPid, string title)
    {
        IntPtr found = IntPtr.Zero;
        var text = new StringBuilder(512);
        EnumWindows(delegate(IntPtr window, IntPtr state)
        {
            uint process;
            GetWindowThreadProcessId(window, out process);
            if (process != expectedPid || !IsWindowVisible(window)) return true;
            if (GetWindowText(window, text, text.Capacity) == 0 || text.ToString() != title) return true;
            found = window;
            return false;
        }, IntPtr.Zero);
        return found;
    }

    public static string[] VisibleWindowTitles(int expectedPid)
    {
        var result = new System.Collections.Generic.List<string>();
        var text = new StringBuilder(512);
        EnumWindows(delegate(IntPtr window, IntPtr state)
        {
            uint process;
            GetWindowThreadProcessId(window, out process);
            if (process == expectedPid && IsWindowVisible(window) && GetWindowText(window, text, text.Capacity) > 0)
                result.Add(text.ToString());
            return true;
        }, IntPtr.Zero);
        return result.ToArray();
    }

    public static IntPtr ForegroundDialog(int expectedPid, IntPtr owner)
    {
        IntPtr active = GetForegroundWindow();
        uint process;
        GetWindowThreadProcessId(active, out process);
        return active != owner && process == expectedPid ? active : IntPtr.Zero;
    }

    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr window, uint command);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr window, StringBuilder name, int capacity);

    public static IntPtr OwnedFolderDialog(int expectedPid, IntPtr owner, string title)
    {
        IntPtr result = IntPtr.Zero;
        var name = new StringBuilder(128);
        var caption = new StringBuilder(512);
        EnumWindows(delegate(IntPtr window, IntPtr state)
        {
            if (GetWindow(window, 4) != owner || !IsWindowVisible(window)) return true; // GW_OWNER
            uint pid;
            GetWindowThreadProcessId(window, out pid);
            if (pid != expectedPid || GetClassName(window, name, name.Capacity) == 0 || name.ToString() != "#32770" ||
                GetWindowText(window, caption, caption.Capacity) == 0 || caption.ToString() != title) return true;
            result = window;
            return false;
        }, IntPtr.Zero);
        return result;
    }

    public static void PressOwnedFolderButton(IntPtr dialog, IntPtr owner, int expectedPid, string title, int id)
    {
        if (dialog == IntPtr.Zero || OwnedFolderDialog(expectedPid, owner, title) != dialog)
            throw new InvalidOperationException("No se encontró el selector propio de Guardian.");
        IntPtr button = GetDlgItem(dialog, id);
        if (button == IntPtr.Zero || !PostMessage(button, 0x00F5, IntPtr.Zero, IntPtr.Zero))
            throw new InvalidOperationException("El botón del selector no recibió la respuesta.");
    }

    [DllImport("user32.dll")] private static extern IntPtr GetDlgItem(IntPtr dialog, int id);

    public static void AcceptDialog(IntPtr dialog, int expectedPid)
    {
        PressDialogCommand(dialog, expectedPid, 1);
    }

    public static void PressDialogCommand(IntPtr dialog, int expectedPid, int commandId)
    {
        uint process;
        GetWindowThreadProcessId(dialog, out process);
        if (process != expectedPid || !IsForeground(dialog))
            throw new InvalidOperationException("El diálogo de Guardian no está en primer plano.");
        IntPtr button = GetDlgItem(dialog, commandId);
        bool queued = button == IntPtr.Zero
            ? PostMessage(dialog, 0x0111, new IntPtr(commandId), IntPtr.Zero)
            : PostMessage(button, 0x00F5, IntPtr.Zero, IntPtr.Zero);
        if (!queued) throw new InvalidOperationException("El diálogo de Guardian no recibió la respuesta.");
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput
    {
        public int X, Y;
        public uint Data, Flags, Time;
        public IntPtr Extra;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Input { public uint Type; public MouseInput Mouse; }

    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint count, Input[] events, int size);

    public static void Click(IntPtr window, int x, int y)
    {
        Rect bounds;
        if (!IsForeground(window) || !GetWindowRect(window, out bounds) ||
            x < bounds.Left || x >= bounds.Right || y < bounds.Top || y >= bounds.Bottom)
            throw new InvalidOperationException("El punto de la tabla quedó fuera de la ventana activa.");
        if (!SetCursorPos(x, y)) throw new InvalidOperationException("Windows no pudo colocar el puntero.");
        var events = new[] { new Input { Mouse = new MouseInput { Flags = 2 } },
            new Input { Mouse = new MouseInput { Flags = 4 } } };
        if (SendInput(2, events, Marshal.SizeOf(typeof(Input))) != 2)
            throw new InvalidOperationException("Windows no pudo pulsar la celda visible.");
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IoCounters
    {
        public ulong ReadOperations, WriteOperations, OtherOperations, ReadBytes, WriteBytes, OtherBytes;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetProcessIoCounters(IntPtr process, out IoCounters counters);

    public static ulong[] ReadProcessIo(IntPtr process)
    {
        IoCounters counters;
        return GetProcessIoCounters(process, out counters) ? new[] { counters.ReadBytes, counters.WriteBytes } : null;
    }

    [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr window);

    // DEVMODEW has a fixed header on both Windows architectures. Initialize dmSize before each query.
    [StructLayout(LayoutKind.Explicit, Size = 220)]
    private struct DisplayMode
    {
        [FieldOffset(68)] public ushort Size;
        [FieldOffset(72)] public uint Fields;
        [FieldOffset(172)] public uint Width;
        [FieldOffset(176)] public uint Height;
    }

    [DllImport("user32.dll", EntryPoint = "EnumDisplaySettingsW", CharSet = CharSet.Unicode)]
    private static extern bool EnumDisplaySettings(string device, int index, ref DisplayMode mode);
    [DllImport("user32.dll", EntryPoint = "ChangeDisplaySettingsW", CharSet = CharSet.Unicode)]
    private static extern int ChangeDisplaySettings(ref DisplayMode mode, uint flags);

    public static string[] AvailableResolutions()
    {
        var values = new System.Collections.Generic.HashSet<string>();
        for (int i = 0; i < 512; i++)
        {
            var mode = new DisplayMode { Size = 220 };
            if (!EnumDisplaySettings(null, i, ref mode)) break;
            values.Add(mode.Width + "x" + mode.Height);
        }
        var result = new string[values.Count];
        values.CopyTo(result);
        return result;
    }

    public static bool SetResolution(uint width, uint height)
    {
        var mode = new DisplayMode { Size = 220 };
        if (!EnumDisplaySettings(null, -1, ref mode)) return false;
        if (mode.Width == width && mode.Height == height) return true;
        var requested = new DisplayMode { Size = 220, Fields = 0x180000, Width = width, Height = height };
        return ChangeDisplaySettings(ref requested, 2) == 0 &&
            ChangeDisplaySettings(ref requested, 0) == 0;
    }

    public static void EnablePerMonitorDpi()
    {
        SetProcessDpiAwarenessContext(new IntPtr(-4));
    }

    public static string InputDesktop()
    {
        IntPtr desktop = OpenInputDesktop(0, false, 1);
        if (desktop == IntPtr.Zero) return "";
        try
        {
            var result = new StringBuilder(128);
            uint needed;
            return GetUserObjectInformation(desktop, 2, result, 256, out needed) ? result.ToString() : "";
        }
        finally { CloseDesktop(desktop); }
    }

    public static bool IsForeground(IntPtr window) { return GetForegroundWindow() == window; }

    public static void Focus(IntPtr window) { SetForegroundWindow(window); }

    public static void Show(IntPtr window, int command)
    {
        if (window == IntPtr.Zero || !ShowWindowAsync(window, command))
            throw new InvalidOperationException("Windows no pudo cambiar el estado de la ventana.");
    }

    public static void Close(IntPtr window)
    {
        if (!PostMessage(window, 0x0010, IntPtr.Zero, IntPtr.Zero))
            throw new InvalidOperationException("Windows no pudo enviar la solicitud de cierre.");
    }

    public static int Width(IntPtr window)
    {
        Rect bounds;
        if (!GetClientRect(window, out bounds)) throw new InvalidOperationException("Ventana sin área cliente.");
        return bounds.Right - bounds.Left;
    }

    public static void Resize(IntPtr window, int width, int height)
    {
        if (!SetWindowPos(window, IntPtr.Zero, 18, 18, width, height, 0x0014))
            throw new InvalidOperationException("Windows no pudo cambiar el tamaño.");
    }

    public static double Capture(IntPtr window, int expectedPid, string path)
    {
        uint process;
        GetWindowThreadProcessId(window, out process);
        if (process != expectedPid || !IsWindowVisible(window) || IsIconic(window) || !IsForeground(window) ||
            InputDesktop() != "Default")
            throw new InvalidOperationException("La ventana de Guardian no está visible en primer plano.");

        Rect native;
        if (DwmGetWindowAttribute(window, 9, out native, Marshal.SizeOf(typeof(Rect))) != 0 && !GetWindowRect(window, out native))
            throw new InvalidOperationException("Windows no pudo medir la ventana.");

        Rectangle bounds = Rectangle.FromLTRB(native.Left, native.Top, native.Right, native.Bottom);
        bounds = Rectangle.Intersect(bounds, Screen.FromRectangle(bounds).Bounds);
        if (bounds.Width < 320 || bounds.Height < 240) throw new InvalidOperationException("Área visible insuficiente.");

        DwmFlush();
        using (var bitmap = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format24bppRgb))
        {
            using (var graphics = Graphics.FromImage(bitmap))
                graphics.CopyFromScreen(bounds.Location, Point.Empty, bounds.Size, CopyPixelOperation.SourceCopy);

            if (!IsForeground(window)) throw new InvalidOperationException("La ventana perdió el foco durante la captura.");
            var colors = new System.Collections.Generic.HashSet<int>();
            double luminosity = 0;
            int samples = 0;
            for (int y = 22; y < bitmap.Height - 12; y += 10)
            for (int x = 12; x < bitmap.Width - 12; x += 10)
            {
                var pixel = bitmap.GetPixel(x, y);
                colors.Add(pixel.ToArgb());
                luminosity += pixel.R * 0.2126 + pixel.G * 0.7152 + pixel.B * 0.0722;
                samples++;
            }
            if (colors.Count < 12) throw new InvalidOperationException("La captura no contiene una interfaz visible.");
            bitmap.Save(path, ImageFormat.Png);
            return luminosity / samples;
        }
    }
}
