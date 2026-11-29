# Runs only in a disposable CI profile with its own synthetic vault.
function Write-HandleTypes($process, $phase, $seconds) {
    $lines = & $env:GUARDIAN_HANDLE_TOOL -accepteula -nobanner -a -p $process.Id
    if ($LASTEXITCODE -ne 0) { throw "Handle no pudo observar el PID $($process.Id)." }
    $types = @{}
    $known = @{}
    foreach ($line in $lines) {
        if ($line -match '^\s*[0-9A-Fa-f]+:\s+(\S+)') {
            $type = $Matches[1]
            $types[$type] = 1 + [int]$types[$type]
            # Keep only coarse, recognizable classes. Never write object names or paths.
            if ($type -eq 'File') {
                $family = switch -Regex ($line) {
                    '\\guardian\.db(?:-wal|-shm|-journal)?\s*$' { 'SQLite Guardian'; break }
                    '\\Device\\NamedPipe\\GuardianPCPro-Alerts-' { 'Canal de avisos Guardian'; break }
                    '\.guardianvault(?:\\|\s*$)' { 'Archivo de bóveda'; break }
                    '\\Device\\NamedPipe\\' { 'Otra tubería'; break }
                    default { 'Otro archivo o dispositivo' }
                }
                $known[$family] = 1 + [int]$known[$family]
            }
        }
    }
    if (-not $types.Count) { throw 'Handle no devolvió tipos de objeto para Guardian.' }
    $counts = foreach ($name in $types.Keys) {
        [pscustomobject]@{ segundos=$seconds; escenario=$phase; tipo=$name; cantidad=$types[$name] }
    }
    foreach ($family in $known.Keys) {
        [pscustomobject]@{ segundos=$seconds; escenario=$phase; familia=$family; cantidad=$known[$family] } |
            Export-Csv -Encoding UTF8 -NoTypeInformation -Append -LiteralPath (Join-Path $OutputDirectory 'familias-archivo.csv')
    }
    $counts | Export-Csv -Encoding UTF8 -NoTypeInformation -Append -LiteralPath (Join-Path $OutputDirectory 'tipos-handles.csv')
}

function Set-StudyMonitoring([bool]$enabled) {
    $label = if ($enabled) { 'Reanudar' } else { 'Pausar' }
    $after = if ($enabled) { 'Pausar' } else { 'Reanudar' }
    Press-UiButton $script:main $label
    [void](Assert-Visible $script:main $after $controlType::Button)
}

function Invoke-ResourceStudy([int]$duration) {
    $process = $script:appProcess
    $phases = @('visible','minimizada','pausada','reanudada','optimizer','vault-bloqueado','vault-operacion','navegacion','ciclos-pausa','visible-final')
    $lastPhase = ''
    $meter = [Diagnostics.Stopwatch]::StartNew()
    $previousCpu = $process.TotalProcessorTime.TotalSeconds
    $previousSeconds = 0
    $db = Join-Path $env:LOCALAPPDATA 'GuardianPCPro/guardian.db'
    $nextTypes = 0
    $nextAction = 0
    $cycles = 0
    $imports = 0
    $turn = 0
    $root = Join-Path $env:RUNNER_TEMP 'guardian-resource-fixture'
    [void](New-Item -ItemType Directory -Force $root)
    $sampleFile = Join-Path $root 'muestra.bin'
    $bytes = [byte[]]::new(4MB)
    [Random]::new(142).NextBytes($bytes)
    [IO.File]::WriteAllBytes($sampleFile,$bytes)
    do {
        $seconds = $meter.Elapsed.TotalSeconds
        $index = [Math]::Min($phases.Count-1, [int][Math]::Floor($seconds * $phases.Count / $duration))
        $phase = $phases[$index]
        if ($phase -ne $lastPhase) {
            if ($lastPhase) { Write-HandleTypes $process ($lastPhase + '-fin') ([int]$seconds) }
            switch ($phase) {
                'minimizada' {
                    [GuardianDesktopNative]::Show($script:mainHandle, 6)
                    [void](Wait-Until { [GuardianDesktopNative]::IsIconic($script:mainHandle) } 'No se minimizó.')
                }
                'pausada' {
                    [GuardianDesktopNative]::Show($script:mainHandle, 9)
                    Focus-Window $script:mainHandle
                    Set-StudyMonitoring $false
                }
                'reanudada' { Set-StudyMonitoring $true }
                'optimizer' { Open-Section 'Optimización' }
                'vault-bloqueado' {
                    Open-Section 'Guardian Vault'
                    [void](Assert-Visible $script:main 'Bóveda bloqueada' $controlType::Text)
                }
                'vault-operacion' { Initialize-VaultFixture }
                'navegacion' { Open-Section 'Panel principal' }
                'ciclos-pausa' { Open-Section 'Panel principal' }
                'visible-final' { Open-Section 'Panel principal' }
            }
            $nextTypes = 0
            $nextAction = 0
            $lastPhase = $phase
        }
        if ($seconds -ge $nextAction) {
            if ($phase -eq 'vault-operacion') {
                $imports++
                $path = Join-Path $root ("muestra-{0}.bin" -f $imports)
                Copy-Item -LiteralPath $sampleFile -Destination $path
                Invoke-VaultImportFixture $path
                Open-OptimizerTab 'VaultListTab'
                $leaf = [IO.Path]::GetFileName($path)
                Set-Filter $script:main 'Buscar archivos de la bóveda' $leaf
                [void](Wait-Until { Find-Cell $script:main $leaf } "Falta la importación sintética $imports.")
                $nextAction = $seconds + 40
            }
            elseif ($phase -eq 'navegacion') {
                foreach ($section in 'Procesos','Conexiones de red','Optimización','Panel principal') { Open-Section $section }
                $turn++
            }
            elseif ($phase -eq 'ciclos-pausa') {
                Set-StudyMonitoring $false
                Set-StudyMonitoring $true
                $cycles++
            }
        }
        if ($seconds -ge $nextTypes) {
            Write-HandleTypes $process $phase ([int]$seconds)
            $nextTypes = $seconds + 90
        }
        $process.Refresh()
        if ($process.HasExited) { throw 'Guardian terminó durante la medición.' }
        $seconds = $meter.Elapsed.TotalSeconds
        $cpu = $process.TotalProcessorTime.TotalSeconds
        $io = [GuardianDesktopNative]::ReadProcessIo($process.Handle)
        $children = @(Get-CimInstance Win32_Process -Filter ("ParentProcessId=" + $process.Id) -ErrorAction Stop)
        $storage = @(foreach ($suffix in '', '-wal', '-shm') {
            $info = Get-Item -LiteralPath ($db + $suffix) -ErrorAction SilentlyContinue
            if ($info) { $info.Length } else { 0 }
        })
        $row = [pscustomobject]@{
            escenario=$phase; segundos=[Math]::Round($seconds,3); utc=[DateTime]::UtcNow.ToString('o')
            ramMiB=[Math]::Round($process.WorkingSet64/1MB,3); privadaMiB=[Math]::Round($process.PrivateMemorySize64/1MB,3)
            cpuPctEquipo=[Math]::Round(100*($cpu-$previousCpu)/[Math]::Max(0.001,$seconds-$previousSeconds)/[Environment]::ProcessorCount,3)
            cpuAcumuladaSeg=$cpu; sqliteBytes=$storage[0]; walBytes=$storage[1]; shmBytes=$storage[2]
            hilos=$process.Threads.Count; identificadores=$process.HandleCount; hijos=$children.Count
            gdi=[GuardianDesktopNative]::GetGuiResources($process.Handle,0); user=[GuardianDesktopNative]::GetGuiResources($process.Handle,1)
            lecturaProcesoBytes=$io[0]; escrituraProcesoBytes=$io[1]; responde=$process.Responding
        }
        $previousCpu=$cpu
        $previousSeconds=$seconds
        $samples.Add($row)
        $row | Export-Csv -NoTypeInformation -Append -Encoding UTF8 -LiteralPath (Join-Path $OutputDirectory 'recursos.csv')
        if (-not $row.responde) { throw 'La ventana dejó de responder.' }
        $remaining=$duration-$meter.Elapsed.TotalSeconds
        if ($remaining -gt 0) {
            $delayMs = [int][Math]::Ceiling(1000 * [Math]::Min(5.0, $remaining))
            Start-Sleep -Milliseconds $delayMs
        }
    } while ($seconds -lt $duration)
    Write-HandleTypes $process 'visible-final-fin' ([int]$seconds)
    if ($cycles -lt 2 -or $turn -lt 1 -or $imports -lt 1) { throw 'No se completaron todos los escenarios.' }
    "$($samples.Count) muestras en $seconds s con $cycles ciclos, $turn recorridos y $imports importaciones."
}
