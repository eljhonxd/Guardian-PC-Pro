using System.Runtime.InteropServices;
using System.Text;
using Guardian.Core;

namespace Guardian.Windows;

internal static class OptimizerNvidia
{
    internal static void Read(List<OptimizerHardwareReading> rows, CancellationToken token)
    {
        try
        {
            if (Init() != 0) return;
            try
            {
                if (Count(out uint adapters) != 0) return;
                for (uint index = 0; index < Math.Min(16, adapters); index++)
                {
                    token.ThrowIfCancellationRequested();
                    if (Handle(index, out nint adapter) != 0) continue;
                    var label = new StringBuilder(128);
                    string device = Name(adapter, label, (uint)label.Capacity) == 0 ? label.ToString() : $"NVIDIA {index + 1}";
                    if (Temperature(adapter, 0, out uint celsius) == 0 && celsius is > 0 and < 150)
                    {
                        double threshold = Threshold(adapter, 1, out uint slow) == 0 && slow is >= 55 and < 150 ? slow : 90;
                        rows.Add(new("NVIDIA NVML · temperatura GPU", device, $"{celsius} °C",
                            new OptimizerTemperature(device, "NVIDIA NVML", celsius, threshold)));
                    }
                    if (Utilization(adapter, out var rates) == 0)
                        rows.Add(new("NVIDIA NVML · utilización", device, $"GPU {rates.Gpu} % · memoria {rates.Memory} % de actividad"));
                    if (Clock(adapter, 0, out uint mhz) == 0)
                        rows.Add(new("NVIDIA NVML · frecuencia gráfica", device, $"{mhz} MHz"));
                }
            }
            finally { Shutdown(); }
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            // Windows can run without the optional vendor driver.
        }
    }

    private const string Nvml = "nvml.dll";

    [StructLayout(LayoutKind.Sequential)]
    private struct UtilizationValues { public uint Gpu, Memory; }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport(Nvml, EntryPoint = "nvmlInit_v2", CallingConvention = CallingConvention.Cdecl)]
    private static extern int Init();
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport(Nvml, EntryPoint = "nvmlShutdown", CallingConvention = CallingConvention.Cdecl)]
    private static extern int Shutdown();
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport(Nvml, EntryPoint = "nvmlDeviceGetCount_v2", CallingConvention = CallingConvention.Cdecl)]
    private static extern int Count(out uint count);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport(Nvml, EntryPoint = "nvmlDeviceGetHandleByIndex_v2", CallingConvention = CallingConvention.Cdecl)]
    private static extern int Handle(uint index, out nint handle);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport(Nvml, EntryPoint = "nvmlDeviceGetName", CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
    private static extern int Name(nint handle, StringBuilder label, uint length);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport(Nvml, EntryPoint = "nvmlDeviceGetTemperature", CallingConvention = CallingConvention.Cdecl)]
    private static extern int Temperature(nint handle, uint sensor, out uint celsius);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport(Nvml, EntryPoint = "nvmlDeviceGetTemperatureThreshold", CallingConvention = CallingConvention.Cdecl)]
    private static extern int Threshold(nint handle, uint type, out uint celsius);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport(Nvml, EntryPoint = "nvmlDeviceGetUtilizationRates", CallingConvention = CallingConvention.Cdecl)]
    private static extern int Utilization(nint handle, out UtilizationValues values);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport(Nvml, EntryPoint = "nvmlDeviceGetClockInfo", CallingConvention = CallingConvention.Cdecl)]
    private static extern int Clock(nint handle, uint type, out uint mhz);
}
