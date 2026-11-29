function Wait-VaultStatus([string]$Text, [int]$Seconds = 30) {
    [void](Wait-Until {
        $status = Find-Control $script:main '' $controlType::Text 'VaultStatus' -Visible
        $status -and $status.Current.Name.Contains($Text)
    } "Vault no mostró el resultado esperado: $Text" $Seconds)
}

function Send-VaultSyntheticSecret($Window, [string]$Id) {
    $field = Wait-Until { Find-Control $Window '' $controlType::Edit $Id -Visible } 'No apareció el campo de contraseña del entorno de prueba.'
    $field.SetFocus()
    [Windows.Forms.SendKeys]::SendWait('^a')
    [Windows.Forms.SendKeys]::SendWait('Guardian Vault fixture 650184')
}

function Initialize-VaultFixture([switch]$Capture) {
    Open-Section 'Guardian Vault'
    Open-OptimizerTab 'VaultCreateTab'
    if ($Capture) { [void](Save-Png $script:main 'vault-08-creacion') }
    Set-Filter $script:main 'Nombre de bóveda' 'Bóveda de prueba'
    Focus-Window $script:mainHandle
    Send-VaultSyntheticSecret $script:main 'VaultNewPassword'
    Send-VaultSyntheticSecret $script:main 'VaultRepeatPassword'
    Invoke-OptimizerButton 'VaultCreate'
    Wait-VaultStatus 'Bóveda creada y verificada.'
    Open-OptimizerTab 'VaultListTab'
    Invoke-OptimizerButton 'VaultUnlock'
    $dialog = Wait-Until { Find-Window 'Contraseña de la bóveda' } 'Vault no mostró la confirmación de acceso.'
    Focus-Window (Get-Handle $dialog)
    Send-VaultSyntheticSecret $dialog 'VaultSecret'
    Press-UiButton $dialog 'Continuar'
    Wait-VaultStatus 'Bóveda desbloqueada.'
}

function Invoke-VaultImportFixture([string]$Path) {
    Open-OptimizerTab 'VaultImportTab'
    Set-Filter $script:main 'Ruta completa para importar' $Path
    Press-UiButton $script:main 'Seleccionar ruta'
    Invoke-OptimizerButton 'VaultImport'
    Wait-VaultStatus 'Copias cifradas verificadas.' 70
}

function Invoke-VaultDesktop {
    Run-Case 'Guardian Vault cifra una copia, conserva el original y bloquea el listado' {
        $root = Join-Path $env:RUNNER_TEMP 'GuardianVault-Desktop'
        [void](New-Item -ItemType Directory -Path $root -Force)
        $file = Join-Path $root 'Muestra-ñ.txt'
        [IO.File]::WriteAllText($file, 'Archivo sintético de prueba local.')
        $original = (Get-FileHash -LiteralPath $file).Hash
        Initialize-VaultFixture -Capture
        Open-OptimizerTab 'VaultImportTab'
        [void](Save-Png $script:main 'vault-09-importar')
        Invoke-VaultImportFixture $file
        Open-OptimizerTab 'VaultListTab'
        [void](Wait-Until { Find-Cell $script:main 'Muestra-ñ.txt' } 'No apareció el archivo cifrado.')
        [void](Save-Png $script:main 'vault-01-abierta')
        if ((Get-FileHash -LiteralPath $file).Hash -ne $original) { throw 'Cambió el archivo original.' }
        Invoke-OptimizerButton 'VaultLock'
        Wait-VaultStatus 'Bóveda bloqueada.'
        [void](Assert-Visible $script:main 'Bóveda bloqueada' $controlType::Text)
        if (Find-Cell $script:main 'Muestra-ñ.txt') { throw 'El archivo siguió visible tras bloquear.' }
        if (Find-Control $script:main 'Progreso de la operación' $controlType::ProgressBar -Visible) {
            throw 'La barra de progreso seguía visible después del bloqueo.'
        }
        [void](Save-Png $script:main 'vault-02-bloqueada')
        'La copia apareció tras importarse y su nombre desapareció al bloquear. No cambió el SHA-256 del original.'
    }
    Run-Case 'Guardian Vault abre recuperación, respaldos y ajustes de sesión' {
        Open-Section 'Guardian Vault'
        Open-OptimizerTab 'VaultBackupTab'
        [void](Assert-Visible $script:main 'Respaldos locales' $controlType::Text)
        [void](Save-Png $script:main 'vault-03-respaldos')
        Open-OptimizerTab 'VaultRecoveryTab'
        [void](Assert-Visible $script:main 'Recuperar acceso' $controlType::Text)
        [void](Save-Png $script:main 'vault-04-recuperacion')
        Open-OptimizerTab 'VaultSettingsTab'
        [void](Assert-Visible $script:main 'Bloqueo y contraseña' $controlType::Text)
        [void](Save-Png $script:main 'vault-05-bloqueo')
        Open-Section 'Configuración'
        Toggle-Ui $script:main 'Usar Liquid Glass Light' 'On'
        try {
            Open-Section 'Guardian Vault'
            Open-OptimizerTab 'VaultCreateTab'
            [void](Save-Png $script:main 'vault-11-claro')
        }
        finally {
            Open-Section 'Configuración'
            Toggle-Ui $script:main 'Usar Liquid Glass Light' 'Off'
        }
    }
}

function Invoke-VaultMeasurement {
    . (Join-Path $PSScriptRoot 'Invoke-OptimizerDesktop.ps1')
    Initialize-VaultFixture
    Open-OptimizerTab 'VaultSettingsTab'
    $slider = Optimizer-Element 'VaultTimeout' $controlType::Slider
    $slider.GetCurrentPattern([Windows.Automation.RangeValuePattern]::Pattern).SetValue(1.0)
    $file = Join-Path $env:RUNNER_TEMP 'GuardianVault-carga-sintetica.bin'
    $content = [byte[]]::new(1MB)
    [Random]::new(41).NextBytes($content)
    $stream = [IO.File]::Create($file)
    try { for ($i = 0; $i -lt 128; $i++) { $stream.Write($content, 0, $content.Length) } }
    finally { $stream.Dispose() }
    $digest = (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash
    $script:appProcess.Refresh()
    $before = [ordered]@{ ramMiB=[Math]::Round($script:appProcess.WorkingSet64 / 1MB, 2); cpuSeg=$script:appProcess.TotalProcessorTime.TotalSeconds }
    $clock = [Diagnostics.Stopwatch]::StartNew()
    Invoke-VaultImportFixture $file
    $clock.Stop()
    $script:appProcess.Refresh()
    [ordered]@{
        cargaBytes=(Get-Item -LiteralPath $file).Length
        segundosImportacionYVerificacion=$clock.Elapsed.TotalSeconds
        sha256OriginalSintetico=$digest
        originalConservado=((Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -eq $digest)
        inicio=$before
        final=@{ ramMiB=[Math]::Round($script:appProcess.WorkingSet64 / 1MB, 2); cpuSeg=$script:appProcess.TotalProcessorTime.TotalSeconds }
        alcance='Proceso principal antes y después. El motor age se ejecuta en un proceso secundario.'
    } | ConvertTo-Json -Depth 3 | Set-Content -Encoding UTF8 (Join-Path $OutputDirectory 'vault-importacion.json')
    [void](Save-Png $script:main 'vault-06-importacion')
    Wait-VaultStatus 'Bóveda bloqueada por inactividad.' 80
    Open-OptimizerTab 'VaultListTab'
    if (Find-Cell $script:main 'GuardianVault-carga-sintetica.bin') { throw 'La inactividad dejó visible el nombre del archivo.' }
    [void](Save-Png $script:main 'vault-07-inactividad')
    'Archivo sintético de 128 MiB importado y verificado. El listado se bloqueó inactivo con el umbral de un minuto.'
}

function Reopen-VaultFixture {
    $script:appProcess = Start-Process -FilePath (Join-Path $Portable 'GuardianPCPro.exe') -WorkingDirectory $Portable -PassThru
    $script:main = Wait-Until { Find-Window 'Guardian PC Pro' } 'Guardian no reabrió después de cerrar.' 30
    $script:mainHandle = Get-Handle $script:main
    [GuardianDesktopNative]::Show($script:mainHandle, 3)
    Focus-Window $script:mainHandle
    Open-Section 'Guardian Vault'
    Open-OptimizerTab 'VaultListTab'
    Invoke-OptimizerButton 'VaultRefresh'
    Wait-VaultStatus 'Bóvedas visibles: 1.'
    Invoke-OptimizerButton 'VaultUnlock'
    $dialog = Wait-Until { Find-Window 'Contraseña de la bóveda' } 'No reapareció el diálogo de acceso.'
    Focus-Window (Get-Handle $dialog)
    Send-VaultSyntheticSecret $dialog 'VaultSecret'
    Press-UiButton $dialog 'Continuar'
    Wait-VaultStatus 'Bóveda desbloqueada.'
}

function Invoke-VaultAbruptRecovery {
    $vaultRoot = Join-Path $env:LOCALAPPDATA 'GuardianPCPro/Vaults'
    $vault = @(Get-ChildItem -LiteralPath $vaultRoot -Directory -Filter '*.guardianvault')
    if ($vault.Count -ne 1) { throw 'La prueba de recuperación esperaba una bóveda sintética.' }
    $fixturePath = Join-Path $env:RUNNER_TEMP 'GuardianVault-interrumpido.bin'
    $fixture = [IO.File]::Create($fixturePath)
    try { $fixture.SetLength(512MB) }
    finally { $fixture.Dispose() }

    Reopen-VaultFixture
    Open-OptimizerTab 'VaultImportTab'
    Set-Filter $script:main 'Ruta completa para importar' $fixturePath
    Press-UiButton $script:main 'Seleccionar ruta'
    Invoke-OptimizerButton 'VaultImport'
    $watch = [Diagnostics.Stopwatch]::StartNew()
    do {
        $pending = @([IO.Directory]::EnumerateDirectories($vault[0].FullName, '.stage-*.guardianvault'))
        if ($pending.Count -gt 0) { break }
        if ($script:appProcess.HasExited) { throw 'Guardian terminó antes del cierre de prueba.' }
        Start-Sleep -Milliseconds 15
    } while ($watch.Elapsed.TotalSeconds -lt 10)
    if ($pending.Count -ne 1) { throw 'No se observó un lote en preparación para la prueba de cierre.' }
    $closed = $script:appProcess.Id
    $script:appProcess.Kill()
    if (-not $script:appProcess.WaitForExit(8000)) { throw 'El cierre forzado de prueba no terminó.' }

    Reopen-VaultFixture
    try {
        [void](Wait-Until { Find-Cell $script:main 'Muestra-ñ.txt' } 'No se recuperó la entrada publicada.')
        if (Find-Cell $script:main 'GuardianVault-interrumpido.bin') { throw 'El archivo incompleto apareció en el catálogo.' }
        if ((Get-Item -LiteralPath $fixturePath).Length -ne 512MB) { throw 'El original sintético cambió tras el cierre.' }
        [void](Save-Png $script:main 'vault-10-recuperada')
        [ordered]@{ procesoInterrumpido=$closed; procesoRecuperado=$script:appProcess.Id; loteDetectado=$true
            originalConservado=$true; archivoConfirmadoVisible=$true; archivoIncompletoVisible=$false } |
            ConvertTo-Json | Set-Content -Encoding UTF8 (Join-Path $OutputDirectory 'vault-cierre-interrumpido.json')
    }
    finally {
        [GuardianDesktopNative]::Close($script:mainHandle)
        if (-not $script:appProcess.WaitForExit(12000) -or $script:appProcess.ExitCode -ne 0) {
            throw 'Guardian no cerró correctamente después de recuperar la bóveda.'
        }
        Remove-Item -LiteralPath $fixturePath
    }
    'Se observó un lote en preparación y se terminó el proceso de prueba. Al reabrir, el contenido confirmado seguía visible y el lote incompleto quedó fuera del catálogo.'
}
