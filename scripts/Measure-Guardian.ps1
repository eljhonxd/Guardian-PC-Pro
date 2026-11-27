[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateRange(1, [int]::MaxValue)][int]$ProcessId,
    [ValidateRange(10, 3600)][int]$Seconds = 60,
    [ValidateRange(1, 30)][int]$Interval = 2,
    [ValidateNotNullOrEmpty()][string]$Scenario = 'equilibrado-ventana-visible'
)
$ErrorActionPreference = 'Stop'
if (-not $IsWindows -and $PSVersionTable.PSEdition -eq 'Core') { throw 'Ejecuta este script en Windows.' }
if ($Interval -ge $Seconds) { throw 'El intervalo debe ser menor que la duración.' }

$process = Get-Process -Id $ProcessId
try {
    if ($process.ProcessName -ne 'GuardianPCPro') { throw 'El PID seleccionado debe pertenecer a GuardianPCPro.' }
    $watch = [Diagnostics.Stopwatch]::StartNew()
    $previousTime = 0.0
    $previousCpu = $process.TotalProcessorTime.TotalSeconds
    $logicalProcessors = [Environment]::ProcessorCount
    for ($target = $Interval; $target -le $Seconds; $target += $Interval) {
        $delay = [int][Math]::Max(0, 1000 * ($target - $watch.Elapsed.TotalSeconds))
        if ($delay -gt 0) { Start-Sleep -Milliseconds $delay }
        $process.Refresh()
        if ($process.HasExited) { throw 'Guardian terminó antes de completar la medición.' }
        $elapsed = $watch.Elapsed.TotalSeconds
        $cpu = $process.TotalProcessorTime.TotalSeconds
        [pscustomobject]@{
            Scenario = $Scenario
            ElapsedSeconds = [Math]::Round($elapsed, 3)
            CpuPercentMachine = [Math]::Round(100 * ($cpu - $previousCpu) / ($elapsed - $previousTime) / $logicalProcessors, 3)
            WorkingSetBytes = $process.WorkingSet64
            PrivateBytes = $process.PrivateMemorySize64
            Handles = $process.HandleCount
            Threads = $process.Threads.Count
        }
        $previousCpu = $cpu
        $previousTime = $elapsed
    }
} finally {
    $process.Dispose()
}
