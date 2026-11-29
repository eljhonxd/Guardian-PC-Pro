using System.Diagnostics;
using System.Text.Json;
using Guardian.Core;

namespace Guardian.Windows;

public sealed record OptimizerHardwareReading(string Sensor, string Device, string Detail, OptimizerTemperature? Temperature = null);

public static class OptimizerHardware
{
    private const string Query = """
        $ProgressPreference = 'SilentlyContinue'
        $ErrorActionPreference = 'SilentlyContinue'
        $rows = @()
        foreach ($d in Get-PhysicalDisk) {
            $rows += @{ Sensor = 'Storage · Get-PhysicalDisk'; Device = $d.FriendlyName; Detail = "$($d.MediaType) · $($d.BusType) · $($d.HealthStatus) · $($d.OperationalStatus -join ', ')" }
            $r = $d | Get-StorageReliabilityCounter
            if ($null -ne $r.Temperature -and $r.Temperature -gt 0 -and $r.Temperature -lt 150) {
                $rows += @{ Sensor = 'Storage · temperatura'; Device = $d.FriendlyName; Detail = "$($r.Temperature) °C"; Temperature = @{ Device = $d.FriendlyName; Source = "Storage · Get-StorageReliabilityCounter"; Celsius = [double]$r.Temperature; ReviewThreshold = 70 } }
            }
            if ($null -ne $r.Wear -and $r.Wear -ge 0 -and $r.Wear -le 100) {
                $rows += @{ Sensor = 'Storage · desgaste informado'; Device = $d.FriendlyName; Detail = "$($r.Wear) %" }
            }
        }
        foreach ($cpu in Get-CimInstance -ClassName Win32_Processor) {
            $rows += @{ Sensor = 'CIM · CPU'; Device = $cpu.Name; Detail = "$($cpu.NumberOfCores) núcleos · $($cpu.NumberOfLogicalProcessors) procesadores lógicos · $($cpu.MaxClockSpeed) MHz declarados" }
        }
        foreach ($memory in Get-CimInstance -ClassName Win32_PhysicalMemory) {
            $kind = switch ($memory.SMBIOSMemoryType) { 34 {'DDR5'} 26 {'DDR4'} default {'Tipo sin identificar'} }
            $rows += @{ Sensor = 'CIM · memoria física'; Device = $memory.DeviceLocator; Detail = "$kind · $([math]::Round($memory.Capacity / 1GB, 1)) GiB · $($memory.ConfiguredClockSpeed) MT/s declarados" }
        }
        foreach ($v in Get-CimInstance -ClassName Win32_VideoController) {
            $rows += @{ Sensor = 'CIM · GPU'; Device = $v.Name; Detail = "Controlador $($v.DriverVersion)" }
        }
        foreach ($t in Get-CimInstance -Namespace root/wmi -ClassName MSAcpi_ThermalZoneTemperature) {
            if ($null -ne $t.CurrentTemperature -and $t.CurrentTemperature -gt 0) {
                $c = [math]::Round($t.CurrentTemperature / 10.0 - 273.15, 1)
                if ($c -ge 0 -and $c -lt 150) {
                    $rows += @{ Sensor = 'ACPI · zona térmica'; Device = [string]$t.InstanceName; Detail = "$c °C" }
                }
            }
        }
        [Console]::OutputEncoding = [Text.Encoding]::UTF8
        ConvertTo-Json -InputObject @($rows | Select-Object -First 100) -Compress
        """;

    public static async Task<IReadOnlyList<OptimizerHardwareReading>> ReadAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        string executable = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
        var start = new ProcessStartInfo(executable)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true,
            StandardOutputEncoding = System.Text.Encoding.UTF8
        };
        start.Environment["PSModulePath"] = Path.Combine(Path.GetDirectoryName(executable)!, "Modules");
        foreach (string arg in new[] { "-NoProfile", "-NonInteractive", "-Command", Query }) start.ArgumentList.Add(arg);
        using var process = Process.Start(start) ?? throw new IOException("Windows no inició la consulta de hardware.");
        using var reader = process.StandardOutput;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(12));
        try
        {
            var output = await reader.ReadToEndAsync(timeout.Token).ConfigureAwait(false);
            await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            var rows = process.ExitCode == 0 && !string.IsNullOrWhiteSpace(output)
                ? (JsonSerializer.Deserialize<OptimizerHardwareReading[]>(output) ?? []).ToList() : [];
            OptimizerNvidia.Read(rows, token);
            return rows;
        }
        catch (OperationCanceledException)
        {
            StopOwnQuery(process);
            if (token.IsCancellationRequested) throw;
            return [];
        }
    }

    private static void StopOwnQuery(Process process)
    {
        try { if (!process.HasExited) process.Kill(); }
        catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception) { }
    }
}
