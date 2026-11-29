using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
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

    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
    [DllImport("advapi32.dll", SetLastError = true)] private static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);
    [DllImport("advapi32.dll", SetLastError = true)] private static extern bool GetTokenInformation(IntPtr token, int information,
        IntPtr buffer, uint length, out uint required);
    [DllImport("advapi32.dll")] private static extern IntPtr GetSidSubAuthorityCount(IntPtr sid);
    [DllImport("advapi32.dll")] private static extern IntPtr GetSidSubAuthority(IntPtr sid, uint index);

    [DllImport("user32.dll")] public static extern uint GetGuiResources(IntPtr process, uint flags);

    public static int IntegrityLevel(int pid)
    {
        IntPtr process = OpenProcess(0x1000, false, pid); // PROCESS_QUERY_LIMITED_INFORMATION
        if (process == IntPtr.Zero) return -1;
        try
        {
            IntPtr token;
            if (!OpenProcessToken(process, 8, out token)) return -1;
            try
            {
                uint size;
                GetTokenInformation(token, 25, IntPtr.Zero, 0, out size); // TokenIntegrityLevel
                if (size < IntPtr.Size || size > 4096) return -1;
                IntPtr buffer = Marshal.AllocHGlobal((int)size);
                try
                {
                    if (!GetTokenInformation(token, 25, buffer, size, out size)) return -1;
                    IntPtr sid = Marshal.ReadIntPtr(buffer);
                    int count = Marshal.ReadByte(GetSidSubAuthorityCount(sid));
                    return count > 0 ? Marshal.ReadInt32(GetSidSubAuthority(sid, (uint)(count - 1))) : -1;
                }
                finally { Marshal.FreeHGlobal(buffer); }
            }
            finally { CloseHandle(token); }
        }
        finally { CloseHandle(process); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint { public int X, Y; }
    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(NativePoint point);
    [DllImport("user32.dll")] private static extern bool ClientToScreen(IntPtr window, ref NativePoint point);

    public static int[] ClientCenter(IntPtr window)
    {
        Rect client;
        if (!GetClientRect(window, out client))
            throw new InvalidOperationException("El origen OLE no tiene área cliente.");
        var point = new NativePoint { X = (client.Left + client.Right) / 2, Y = (client.Top + client.Bottom) / 2 };
        if (!ClientToScreen(window, ref point))
            throw new InvalidOperationException("No se pudo localizar el origen OLE.");
        return new[] { point.X, point.Y };
    }

    private static uint ProcessAt(int x, int y)
    {
        uint pid;
        GetWindowThreadProcessId(WindowFromPoint(new NativePoint { X = x, Y = y }), out pid);
        return pid;
    }

    [DllImport("user32.dll")] private static extern void keybd_event(byte key, byte scan, uint flags, UIntPtr extra);

    public static void DragFile(IntPtr source, int fromX, int fromY, IntPtr destination, int toX, int toY, bool requestCopy = false)
    {
        Rect a, b;
        if (!IsForeground(source) || !GetWindowRect(source, out a) || !GetWindowRect(destination, out b) ||
            fromX < a.Left || fromX >= a.Right || fromY < a.Top || fromY >= a.Bottom ||
            toX < b.Left || toX >= b.Right || toY < b.Top || toY >= b.Bottom ||
            (toX >= a.Left && toX < a.Right && toY >= a.Top && toY < a.Bottom))
            throw new InvalidOperationException("El origen o el destino no está visible.");
        uint sourcePid, targetPid;
        GetWindowThreadProcessId(source, out sourcePid);
        GetWindowThreadProcessId(destination, out targetPid);
        if (ProcessAt(fromX, fromY) != sourcePid || ProcessAt(toX, toY) != targetPid)
            throw new InvalidOperationException("Otra ventana cubre uno de los puntos de arrastre.");
        if (!SetCursorPos(fromX, fromY))
            throw new InvalidOperationException("Windows no pudo colocar el puntero.");
        var down = new[] { new Input { Mouse = new MouseInput { Flags = 2 } } };
        var up = new[] { new Input { Mouse = new MouseInput { Flags = 4 } } };
        if (SendInput(1, down, Marshal.SizeOf(typeof(Input))) != 1)
            throw new InvalidOperationException("Windows no pudo iniciar el arrastre.");
        try
        {
            System.Threading.Thread.Sleep(150);
            if (requestCopy)
            {
                // Let the shell start the drag within the file row, then request a copy.
                int distance = SystemInformation.DragSize.Width + 2;
                if (!SetCursorPos(fromX + distance, fromY))
                    throw new InvalidOperationException("No se pudo iniciar el gesto dentro de la fila.");
                System.Threading.Thread.Sleep(200);
                keybd_event(0x11, 0, 0, UIntPtr.Zero); // VK_CONTROL
            }
            for (int step = 1; step <= 16; step++)
            {
                int x = fromX + (toX - fromX) * step / 16;
                int y = fromY + (toY - fromY) * step / 16;
                var screen = SystemInformation.VirtualScreen;
                var move = new[] { new Input { Mouse = new MouseInput {
                    X = (x - screen.Left) * 65535 / Math.Max(1, screen.Width - 1),
                    Y = (y - screen.Top) * 65535 / Math.Max(1, screen.Height - 1),
                    Flags = 0xC001 // MOUSEEVENTF_ABSOLUTE | MOUSEEVENTF_VIRTUALDESK | MOUSEEVENTF_MOVE
                } } };
                if (SendInput(1, move, Marshal.SizeOf(typeof(Input))) != 1)
                    throw new InvalidOperationException("Windows no pudo desplazar el archivo.");
                System.Threading.Thread.Sleep(60);
            }
            System.Threading.Thread.Sleep(150);
        }
        finally
        {
            SendInput(1, up, Marshal.SizeOf(typeof(Input)));
            if (requestCopy) keybd_event(0x11, 0, 2, UIntPtr.Zero);
        }
    }

    public static IntPtr ShowDropReceiverFixture()
    {
        var ready = new TaskCompletionSource<IntPtr>();
        var thread = new Thread(delegate()
        {
            try
            {
                var area = Screen.PrimaryScreen.WorkingArea;
                using (var form = new Form { Text = "Destino de control", AllowDrop = true, TopMost = true,
                    StartPosition = FormStartPosition.Manual, Location = new Point(area.Right - 275, area.Top + 48),
                    Size = new Size(250, 150) })
                {
                    form.DragEnter += delegate(object sender, DragEventArgs e)
                    {
                        bool files = e.Data.GetDataPresent(DataFormats.FileDrop, false);
                        form.Text = files ? "Control: FileDrop" : "Control: otro formato";
                        e.Effect = files ? DragDropEffects.Copy : DragDropEffects.None;
                    };
                    form.DragDrop += delegate(object sender, DragEventArgs e)
                    {
                        var files = e.Data.GetData(DataFormats.FileDrop, false) as string[];
                        form.Text = "Control: recibidos " + (files == null ? 0 : files.Length);
                        e.Effect = files == null ? DragDropEffects.None : DragDropEffects.Copy;
                    };
                    form.Shown += delegate { ready.TrySetResult(form.Handle); };
                    Application.Run(form);
                }
            }
            catch (Exception error) { ready.TrySetException(error); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        if (!ready.Task.Wait(8000)) throw new InvalidOperationException("No se abrió el destino OLE de control.");
        return ready.Task.GetAwaiter().GetResult();
    }

    public static IntPtr ShowFileDropFixture(string[] paths)
    {
        var ready = new TaskCompletionSource<IntPtr>();
        var thread = new Thread(delegate()
        {
            try
            {
                using (var form = new Form { Text = "Origen OLE sintético", StartPosition = FormStartPosition.Manual,
                    Location = new Point(10, 70), Size = new Size(325, 210) })
                using (var button = new Button { Text = "Arrastrar archivo sintético", Dock = DockStyle.Fill })
                {
                    button.MouseDown += delegate(object sender, MouseEventArgs mouse)
                    {
                        if (mouse.Button != MouseButtons.Left) return;
                        var data = new DataObject(DataFormats.FileDrop, paths);
                        var effect = button.DoDragDrop(data, DragDropEffects.Copy);
                        form.Text = "Origen OLE sintético: " + effect;
                    };
                    form.Controls.Add(button);
                    form.Shown += delegate { ready.TrySetResult(form.Handle); };
                    Application.Run(form);
                }
            }
            catch (Exception error) { ready.TrySetException(error); }
        });
        thread.IsBackground = true;
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        if (!ready.Task.Wait(8000)) throw new InvalidOperationException("No se abrió el origen de arrastre OLE.");
        return ready.Task.GetAwaiter().GetResult();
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
