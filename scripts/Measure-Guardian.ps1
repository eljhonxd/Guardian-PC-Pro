[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateRange(1, [int]::MaxValue)][int]$ProcessId,
    [ValidateRange(10, 28800)][int]$Seconds = 60,
    [ValidateSet('15m','1h','8h')][string]$Duration,
    [ValidateRange(1, 30)][int]$Interval = 2,
    [ValidateNotNullOrEmpty()][string]$Scenario = 'equilibrado-ventana-visible'
)
$ErrorActionPreference = 'Stop'
if (-not $IsWindows -and $PSVersionTable.PSEdition -eq 'Core') { throw 'Ejecuta este script en Windows.' }
if ($Duration) { $Seconds = @{ '15m' = 900; '1h' = 3600; '8h' = 28800 }[$Duration] }
if ($Interval -ge $Seconds) { throw 'El intervalo debe ser menor que la duración.' }

$process = Get-Process -Id $ProcessId
$database = Join-Path $env:LOCALAPPDATA 'GuardianPCPro/guardian.db'
function Get-LocalBytes([string]$Path) {
    $entry = Get-Item -LiteralPath $Path -ErrorAction SilentlyContinue
    if ($entry -is [IO.FileInfo]) { return $entry.Length }
    return 0
}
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
            DatabaseBytes = Get-LocalBytes $database
            WalBytes = Get-LocalBytes "$database-wal"
            ShmBytes = Get-LocalBytes "$database-shm"
        }
        $previousCpu = $cpu
        $previousTime = $elapsed
    }
} finally {
    $process.Dispose()
}
