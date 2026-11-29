function Invoke-VaultExportFixture([string]$Name, [string]$Destination) {
    Open-OptimizerTab 'VaultListTab'
    $grid = Optimizer-Element 'VaultFiles' $controlType::DataGrid
    $file = Wait-Until { Find-Cell $grid $Name } 'Vault no expuso el elemento sintético para exportar.'
    Select-GridRow $file
    Set-Filter $script:main 'Destino local de exportación' $Destination
    Invoke-OptimizerButton 'VaultExport'
    $dialog = Wait-Until { Window-DialogHandle $script:mainHandle } 'No apareció la confirmación de exportación.'
    Confirm-Dialog $dialog @('OK','Aceptar')
}

function Invoke-VaultIntegralDesktop {
    Run-Case 'Guardian Vault bloquea la bóveda al minimizar y permite revisar exportaciones' {
        Reopen-VaultFixture
        [GuardianDesktopNative]::Show($script:mainHandle, 6)
        [void](Wait-Until { [GuardianDesktopNative]::IsIconic($script:mainHandle) } 'Guardian no se minimizó.')
        [GuardianDesktopNative]::Show($script:mainHandle, 9)
        Focus-Window $script:mainHandle
        Open-Section 'Guardian Vault'
        [void](Assert-Visible $script:main 'Bóveda bloqueada' $controlType::Text)
        if (Find-Cell $script:main 'Muestra-ñ.txt') { throw 'El nombre siguió visible al restaurar la ventana.' }
        Open-OptimizerTab 'VaultRecoveryTab'
        Invoke-OptimizerButton 'VaultInterruptedExports'
        Wait-VaultStatus 'No hay exportaciones interrumpidas registradas.'
        [void](Save-Png $script:main 'vault-12-revision-de-exportaciones')
        [GuardianDesktopNative]::Close($script:mainHandle)
        if (-not $script:appProcess.WaitForExit(12000) -or $script:appProcess.ExitCode -ne 0) {
            throw 'Guardian no cerró normalmente tras minimizar.'
        }
        'La ventana restaurada mostró la bóveda bloqueada y el panel de recuperación estuvo accesible.'
    }
}

function Invoke-VaultIntegralTransfers {
    . (Join-Path $PSScriptRoot 'Invoke-OptimizerDesktop.ps1')
    Open-Section 'Guardian Vault'
    Open-OptimizerTab 'VaultListTab'
    Invoke-OptimizerButton 'VaultUnlock'
    $dialog = Wait-Until { Find-Window 'Contraseña de la bóveda' } 'Vault no mostró la confirmación de acceso.'
    Focus-Window (Get-Handle $dialog)
    Send-VaultSyntheticSecret $dialog 'VaultSecret'
    Press-UiButton $dialog 'Continuar'
    Wait-VaultStatus 'Bóveda desbloqueada.'
    $root = Join-Path $env:RUNNER_TEMP 'GuardianVault-integral-fixture'
    [void](New-Item -ItemType Directory -Path $root -Force)
    $stopFile = Join-Path $OutputDirectory 'vault-sampler.stop'
    $readyFile = Join-Path $OutputDirectory 'vault-sampler.ready'
    $timeline = Join-Path $OutputDirectory 'vault-procesos.csv'
    $job = Start-Job -ArgumentList @($script:appProcess.Id,$stopFile,$readyFile,$timeline,$PSScriptRoot) -ScriptBlock {
        param($appId,$stop,$ready,$output,$scripts)
        $ErrorActionPreference = 'Stop'
        Add-Type -Path (Join-Path $scripts 'GuardianDesktopNative.cs') -ReferencedAssemblies System.Drawing.dll,System.Windows.Forms.dll
        $rows = [Collections.Generic.List[object]]::new()
        $parents = @{}
        Set-Content -LiteralPath $ready -Value 'listo'
        try {
            while (-not (Test-Path -LiteralPath $stop)) {
                $root = Get-Process -Id $appId -ErrorAction SilentlyContinue
                if (-not $root) { break }
                $engines = @(Get-Process -Name GuardianVaultEngine -ErrorAction SilentlyContinue | Where-Object {
                    if (-not $parents.ContainsKey($_.Id)) {
                        $metadata = Get-CimInstance Win32_Process -Filter ("ProcessId=" + $_.Id) -ErrorAction SilentlyContinue
                        if ($metadata) { $parents[$_.Id] = [int]$metadata.ParentProcessId }
                    }
                    $parents[$_.Id] -eq $appId
                })
                $stamp = [DateTime]::UtcNow.ToString('o')
                foreach ($process in @($root) + $engines) {
                    try {
                        $process.Refresh()
                        $io = [GuardianDesktopNative]::ReadProcessIo($process.Handle)
                        $cpu = $process.TotalProcessorTime
                        if ($null -eq $cpu -or !$io) { continue }
                        $rows.Add([pscustomobject]@{
                            utc=$stamp; pid=$process.Id; nombre=$process.ProcessName; inicioUtc=$process.StartTime.ToUniversalTime().ToString('o')
                            ramBytes=$process.WorkingSet64; privadaBytes=$process.PrivateMemorySize64
                            hilos=$process.Threads.Count; cpuSegundos=$cpu.TotalSeconds
                            ioLecturaBytes=$io[0]; ioEscrituraBytes=$io[1]; responde=$process.Responding
                        })
                    }
                    catch { }
                    finally { $process.Dispose() }
                }
                Start-Sleep -Milliseconds 65
            }
        }
        finally { $rows | Export-Csv -Encoding UTF8 -NoTypeInformation -LiteralPath $output }
    }
    try {
        [void](Wait-Until { Test-Path -LiteralPath $readyFile } 'No se inició el muestreador de procesos.')
        $metrics = foreach ($size in 4,128,384) {
            $name = "vault-prueba-$size.bin"
            $file = Join-Path $root $name
            $out = Join-Path $root "salida-$size"
            [void](New-Item -ItemType Directory -Path $out)
            $stream = [IO.File]::Create($file)
            $data = [byte[]]::new(1MB)
            [Random]::new($size).NextBytes($data)
            try { for ($i = 0; $i -lt $size; $i++) { $stream.Write($data,0,$data.Length) } }
            finally { $stream.Dispose() }
            $expected = (Get-FileHash -LiteralPath $file).Hash
            $timer = [Diagnostics.Stopwatch]::StartNew()
            $begin = [DateTime]::UtcNow.ToString('o')
            Invoke-VaultImportFixture $file
            $endImport = [DateTime]::UtcNow.ToString('o')
            $import = $timer.Elapsed.TotalSeconds
            $timer.Restart()
            Invoke-VaultExportFixture $name $out
            Wait-VaultStatus 'Copia descifrada verificada en' 90
            $end = [DateTime]::UtcNow.ToString('o')
            $export = $timer.Elapsed.TotalSeconds
            $result = @(Get-ChildItem -LiteralPath $out -File -Recurse -Filter $name)
            if ($result.Count -ne 1 -or (Get-FileHash -LiteralPath $result[0].FullName).Hash -ne $expected -or
                (Get-FileHash -LiteralPath $file).Hash -ne $expected) { throw "No coincidió el SHA-256 de $name." }
            [ordered]@{ bytes=$size * 1MB; inicioUtc=$begin; finImportacionUtc=$endImport; finExportacionUtc=$end
                segundosImportacion=$import; segundosExportacion=$export; sha256=$expected; coincide=$true }
        }
        ConvertTo-Json -InputObject @($metrics) | Set-Content -Encoding UTF8 (Join-Path $OutputDirectory 'vault-transferencias.json')
        [void](Save-Png $script:main 'vault-13-exportacion-verificada')
    }
    finally {
        Set-Content -LiteralPath $stopFile -Value 'fin'
        [void](Wait-Job $job -Timeout 20)
        try { Receive-Job $job }
        finally { Remove-Job $job -Force }
        Remove-Item -LiteralPath $stopFile,$readyFile -ErrorAction SilentlyContinue
    }
    $samples = @(Import-Csv -LiteralPath $timeline)
    if (-not ($samples | Where-Object nombre -eq 'GuardianVaultEngine')) { throw 'El muestreador no observó el motor age.' }
    'Importación y exportación verificadas con SHA-256 para 4, 128 y 384 MiB. Se muestrearon Guardian y sus procesos del motor.'
}
