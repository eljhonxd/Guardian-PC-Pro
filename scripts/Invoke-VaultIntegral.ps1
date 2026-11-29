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
                            hilos=$process.Threads.Count; cpuSegundos=$cpu.TotalSeconds; identificadores=$process.HandleCount
                            gdi=[GuardianDesktopNative]::GetGuiResources($process.Handle,0); user=[GuardianDesktopNative]::GetGuiResources($process.Handle,1)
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

function Invoke-VaultExplorerDrag {
    $staging = Join-Path $env:RUNNER_TEMP 'VaultDragFixture'
    [void](New-Item -ItemType Directory -Force -Path $staging)
    $extra = Join-Path $staging 'segundo-中.txt'
    $folder = Join-Path $staging 'carpeta-ú'
    [void](New-Item -ItemType Directory -Path $folder -Force)
    $nested = Join-Path $folder 'archivo-interno.txt'
    [IO.File]::WriteAllText($extra, 'Segunda muestra de Explorer.')
    [IO.File]::WriteAllText($nested, 'Muestra dentro de carpeta propia.')
    $sourceFileName = 'guardian-arrastre-ñ.txt'
    $file = Join-Path $staging $sourceFileName
    Set-Content -LiteralPath $file -Value 'Archivo inofensivo para arrastrar.'
    $hashes = @{}
    foreach ($path in $file,$extra,$nested) { $hashes[$path] = (Get-FileHash -LiteralPath $path).Hash }
    $shell = New-Object -ComObject Shell.Application
    $opened = $null
    try {
        Reopen-VaultFixture
        Open-OptimizerTab 'VaultImportTab'
        $target = Wait-Until { Find-Control $script:main '' $controlType::Text 'VaultDropLabel' -Visible } 'No aparece la zona de arrastre.'
        $bounds = $target.Current.BoundingRectangle
        $shell.Explore($staging)
        try {
            $opened = Wait-Until {
                foreach ($window in @($shell.Windows())) {
                    if ($window.FullName -like '*explorer.exe' -and $window.LocationURL -and
                        ([uri]$window.LocationURL).LocalPath.TrimEnd('\') -eq $staging.TrimEnd('\')) { return $window }
                }
            } 'La VM no expuso una ventana de Explorer para la carpeta sintética.' 6
        }
        catch {
            Add-Result 'Arrastre desde Explorador a Guardian Vault' 'PENDIENTE' $_.Exception.Message
            return
        }
        $explorer = [IntPtr]([int64]$opened.HWND)
        $explorerPid = $elementType::FromHandle($explorer).Current.ProcessId
        $sourceIntegrity = [GuardianDesktopNative]::IntegrityLevel($explorerPid)
        $targetIntegrity = [GuardianDesktopNative]::IntegrityLevel($script:appProcess.Id)
        [ordered]@{ integridadExplorer=$sourceIntegrity; integridadGuardian=$targetIntegrity } |
            ConvertTo-Json | Set-Content -Encoding UTF8 (Join-Path $OutputDirectory 'vault-explorer-integridad.json')
        if ($sourceIntegrity -ge 0 -and $targetIntegrity -gt $sourceIntegrity) {
            Add-Result 'Arrastre desde Explorador a Guardian Vault' 'PENDIENTE' "Explorer ($sourceIntegrity) y Guardian ($targetIntegrity) tienen niveles distintos. Windows restringe el arrastre hacia un proceso de mayor nivel."
            return
        }
        Run-Case 'Arrastre desde Explorador a Guardian Vault' {
            [GuardianDesktopNative]::Show($explorer, 9)
            [GuardianDesktopNative]::Resize($explorer, 398, 445)
            [GuardianDesktopNative]::Focus($explorer)
            if (-not [GuardianDesktopNative]::IsForeground($explorer)) {
                $keys = New-Object -ComObject WScript.Shell
                try { [void]$keys.AppActivate($opened.LocationName) }
                finally { [void][Runtime.InteropServices.Marshal]::ReleaseComObject($keys) }
            }
            [void](Wait-Until { [GuardianDesktopNative]::IsForeground($explorer) } 'Explorer no recuperó el foco.')
            $iconView = $opened.Document
            try { $iconView.CurrentViewMode = 1 } # FVM_ICON
            finally { [void][Runtime.InteropServices.Marshal]::ReleaseComObject($iconView) }
            [void][GuardianDesktopNative]::Capture($explorer, $explorerPid, (Join-Path $OutputDirectory 'vault-explorer-origen.png'))
            $window = $elementType::FromHandle($explorer)
            $node = Wait-Until {
                $candidate = Find-Control $window $sourceFileName $controlType::ListItem -Visible
                if (-not $candidate) { $candidate = Find-Control $window ([IO.Path]::GetFileNameWithoutExtension($sourceFileName)) $controlType::ListItem -Visible }
                $candidate
            } 'Explorer no expuso el archivo de prueba.'
            $selection = $node.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern)
            $selection.Select()
            [void](Wait-Until { $selection.Current.IsSelected } 'Explorer no seleccionó el archivo sintético.')
            $view = $opened.Document
            try {
                # IShellFolderViewDual.SelectItem changes only the confirmed fixture window.
                $entries = @($view.Folder.Items())
                if ($entries.Count -ne 3) { throw 'La carpeta sintética debe contener exactamente tres elementos.' }
                foreach ($entry in $entries) { $view.SelectItem($entry, 1) } # SVSI_SELECT
                [void](Wait-Until { $view.SelectedItems().Count -eq 3 } 'Explorer no seleccionó los tres elementos.')
            } finally { [void][Runtime.InteropServices.Marshal]::ReleaseComObject($view) }
            $icon = $node.Current.BoundingRectangle
            # Explorer's UIA row can extend past the window. Locate the displayed filename itself.
            $x = [int]($icon.Left + $icon.Width / 2)
            $y = [int]($icon.Top + [Math]::Min(22, $icon.Height / 2))
            $targetX = [int]($bounds.Left + $bounds.Width / 2)
            $targetY = [int]($bounds.Top + $bounds.Height / 2)
            $evidence = [ordered]@{ origenX=$x; origenY=$y; destinoX=$targetX; destinoY=$targetY
                ancho=$icon.Width; alto=$icon.Height; controlExterno='sin ejecutar'; seleccionGuardian='sin comprobar' }
            try {
                # Identical shell source and pointer gesture against an independent OLE receiver.
                $receiver = [GuardianDesktopNative]::ShowDropReceiverFixture()
                try {
                    [GuardianDesktopNative]::Focus($explorer)
                    $center = [GuardianDesktopNative]::ClientCenter($receiver)
                    [GuardianDesktopNative]::DragFile($explorer,$x,$y,$receiver,$center[0],$center[1])
                    Start-Sleep -Milliseconds 350
                    $evidence.controlExterno = $elementType::FromHandle($receiver).Current.Name
                } finally { [GuardianDesktopNative]::Close($receiver) }
                foreach ($requestCopy in $false,$true) {
                    [GuardianDesktopNative]::Focus($explorer)
                    $v = $opened.Document
                    try { foreach ($item in @($v.Folder.Items())) { $v.SelectItem($item,1) } }
                    finally { [void][Runtime.InteropServices.Marshal]::ReleaseComObject($v) }
                    [GuardianDesktopNative]::DragFile($explorer,$x,$y,$script:mainHandle,$targetX,$targetY,$requestCopy)
                    Start-Sleep -Milliseconds 350
                    $received = Find-Cell $script:main 'elementos por copiar'
                    if ($received) { $evidence.seleccionGuardian = $received.Current.Name }
                    if ($received -and $received.Current.Name -like '3 elementos por copiar*') { break }
                }
                if ($evidence.seleccionGuardian -notlike '3 elementos por copiar*') {
                    throw "Selección de Explorer sin confirmar en Vault. Destino independiente: $($evidence.controlExterno)."
                }
            } finally {
                $evidence | ConvertTo-Json | Set-Content -Encoding UTF8 (Join-Path $OutputDirectory 'vault-explorer-gesto.json')
            }
            $opened.Quit()
            $opened = $null
            Invoke-OptimizerButton 'VaultImport'
            Wait-VaultStatus 'Copias cifradas verificadas.'
            foreach ($path in $hashes.Keys) {
                if ((Get-FileHash -LiteralPath $path).Hash -ne $hashes[$path]) { throw 'Cambió un original tras el arrastre.' }
            }
            Open-OptimizerTab 'VaultListTab'
            foreach ($path in $hashes.Keys) {
                $leaf = [IO.Path]::GetFileName($path)
                Set-Filter $script:main 'Buscar archivos de la bóveda' $leaf
                [void](Wait-Until { Find-Cell $script:main $leaf } "El catálogo no muestra $leaf.")
            }
            [void](Save-Png $script:main 'vault-14-arrastre')
            'Explorer entregó dos archivos y una carpeta en una operación. Se verificaron los tres nombres en el catálogo y el SHA-256 de los originales.'
        }
    }
    finally {
        if ($opened) { try { $opened.Quit() } catch { } }
        if ($script:appProcess -and -not $script:appProcess.HasExited) {
            [GuardianDesktopNative]::Close($script:mainHandle)
            [void]$script:appProcess.WaitForExit(12000)
        }
        [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($shell)
    }
}

function Invoke-VaultInterruptedExportFixture {
    $exportName = 'vault-prueba-384.bin'
    $destination = Join-Path $env:RUNNER_TEMP 'GuardianVault-exportacion-interrumpida'
    [void](New-Item -ItemType Directory -Path $destination)
    Invoke-VaultExportFixture $exportName $destination
    $watch = [Diagnostics.Stopwatch]::StartNew()
    $observedBytes = 0
    do {
        $pending = @(Get-ChildItem -LiteralPath $destination -Directory -Filter '.guardian-decrypted-*' -ErrorAction SilentlyContinue)
        if ($pending.Count -eq 1) {
            $part = Get-Item -LiteralPath (Join-Path $pending[0].FullName $exportName) -ErrorAction SilentlyContinue
            if ($part -and $part.Length -gt 0 -and $part.Length -lt 384MB) {
                $observedBytes = $part.Length
                break
            }
        }
        if ($script:appProcess.HasExited) { throw 'Guardian terminó antes de preparar la exportación.' }
        Start-Sleep -Milliseconds 10
    } while ($watch.Elapsed.TotalSeconds -lt 35)
    if ($observedBytes -eq 0) { throw 'La prueba no observó bytes descifrados antes de publicarse.' }
    $script:appProcess.Kill()
    if (-not $script:appProcess.WaitForExit(8000)) { throw 'La terminación controlada de la VM no concluyó.' }
    if (Get-ChildItem -LiteralPath $destination -Directory -Filter 'Guardian-exportado-*') {
        throw 'El ensayo no interrumpió la escritura antes de la publicación.'
    }
    Reopen-VaultFixture
    Open-OptimizerTab 'VaultRecoveryTab'
    Invoke-OptimizerButton 'VaultInterruptedExports'
    Wait-VaultStatus 'Referencias para revisar: 1.'
    if (-not (Test-Path -LiteralPath $pending[0].FullName)) { throw 'La carpeta de preparación no se conservó.' }
    [void](Save-Png $script:main 'vault-15-exportacion-interrumpida')
    $rules = (Get-Acl -LiteralPath $pending[0].FullName)
    if (-not $rules.AreAccessRulesProtected) { throw 'La carpeta de preparación permite herencia.' }
    [ordered]@{ bytesParcialesObservados=$observedBytes; bytesEsperados=384MB; salidaPublicada=$false
        notificacionTrasReapertura=$true; conservaCarpeta=$true; aclSinHerencia=$true } |
        ConvertTo-Json | Set-Content -Encoding UTF8 (Join-Path $OutputDirectory 'vault-exportacion-interrumpida.json')
    'Se interrumpió la exportación antes de publicarse. Guardian volvió a abrir y mostró la ubicación de revisión.'
}

function Invoke-VaultOleDrag {
    $name = 'guardian-vault-arrastre-ole.txt'
    $file = Join-Path $env:RUNNER_TEMP $name
    Set-Content -LiteralPath $file -Value 'Archivo inofensivo para probar el destino OLE.'
    $expected = (Get-FileHash -LiteralPath $file).Hash
    $extra = Join-Path $env:RUNNER_TEMP 'múltiple-中.txt'
    $folder = Join-Path $env:RUNNER_TEMP 'carpeta-ñ'
    [void](New-Item -ItemType Directory -Path $folder -Force)
    $nested = Join-Path $folder 'interior-ü.txt'
    [IO.File]::WriteAllText($extra, 'Segundo original de prueba.')
    [IO.File]::WriteAllText($nested, 'Contenido de una carpeta sintética.')
    $otherHashes = @((Get-FileHash -LiteralPath $extra).Hash,(Get-FileHash -LiteralPath $nested).Hash)
    $source = [IntPtr]::Zero
    try {
        Reopen-VaultFixture
        Open-OptimizerTab 'VaultImportTab'
        $target = Wait-Until { Find-Control $script:main '' $controlType::Text 'VaultDropLabel' -Visible } 'No aparece la zona de arrastre.'
        $bounds = $target.Current.BoundingRectangle
        $source = [GuardianDesktopNative]::ShowFileDropFixture([string[]]@($file,$extra,$folder))
        Focus-Window $source
        $window = $elementType::FromHandle($source)
        $point = [GuardianDesktopNative]::ClientCenter($source)
        [GuardianDesktopNative]::DragFile($source, $point[0], $point[1],
            $script:mainHandle, [int]($bounds.Left + $bounds.Width / 2), [int]($bounds.Top + $bounds.Height / 2))
        [void](Wait-Until { $window.Current.Name -like '*: Copy' } 'El destino no aceptó la copia OLE.')
        [void](Wait-Until { Find-Cell $script:main '3 elementos por copiar' } 'Guardian no recibió toda la selección.')
        [void](Wait-Until { Find-Cell $script:main $name } 'Guardian no mostró el archivo recibido por OLE.')
        [GuardianDesktopNative]::Close($source)
        $source = [IntPtr]::Zero
        Invoke-OptimizerButton 'VaultImport'
        Wait-VaultStatus 'Copias cifradas verificadas.'
        Open-OptimizerTab 'VaultListTab'
        [void](Wait-Until { Find-Cell $script:main $name } 'El archivo recibido no apareció en el catálogo.')
        foreach ($original in $extra,$nested) {
            $leaf = [IO.Path]::GetFileName($original)
            Set-Filter $script:main 'Buscar archivos de la bóveda' $leaf
            [void](Wait-Until { Find-Cell $script:main $leaf } "El catálogo no muestra $leaf.")
        }
        if ((Get-FileHash -LiteralPath $extra).Hash -ne $otherHashes[0] -or
            (Get-FileHash -LiteralPath $nested).Hash -ne $otherHashes[1]) { throw 'Cambió un original de la selección múltiple.' }
        if ((Get-FileHash -LiteralPath $file).Hash -ne $expected) { throw 'Cambió el archivo original.' }
        [void](Save-Png $script:main 'vault-16-arrastre-ole')
        'WinForms entregó dos archivos y una carpeta por OLE. Los tres archivos aparecieron en el catálogo y conservaron su SHA-256 original.'
    }
    finally {
        if ($source -ne [IntPtr]::Zero) { [GuardianDesktopNative]::Close($source) }
        if ($script:appProcess -and -not $script:appProcess.HasExited) {
            [GuardianDesktopNative]::Close($script:mainHandle)
            [void]$script:appProcess.WaitForExit(12000)
        }
    }
}
