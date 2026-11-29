function Scroll-Optimizer([bool]$End) {
    $children = $script:main.FindAll($scope::Descendants, [Windows.Automation.Condition]::TrueCondition)
    foreach ($element in $children) {
        if ($element.Current.IsOffscreen -or $element.Current.ControlType -ne $controlType::Pane) { continue }
        $pattern = $null
        if ($element.TryGetCurrentPattern([Windows.Automation.ScrollPattern]::Pattern, [ref]$pattern) -and
            $pattern.Current.VerticallyScrollable) {
            $pattern.SetScrollPercent([Windows.Automation.ScrollPattern]::NoScroll, $(if ($End) { 100.0 } else { 0.0 }))
            return
        }
    }
    throw 'La vista de Optimizer no ofreció un desplazamiento vertical activo.'
}

function Invoke-OptimizerPhase2 {
    Run-Case 'Optimizer fase 2 acepta la ruta propia completa y rechaza una relativa' {
        Open-Section 'Optimización'
        Open-OptimizerTab 'OptimizerStorage'
        Set-Filter $script:main 'Ruta local de la carpeta' 'relativa'
        Invoke-OptimizerButton 'OptimizerScanEntered'
        Assert-OptimizerStatus 'Escribe la ruta local y completa'
        $folder = Join-Path $env:RUNNER_TEMP 'GuardianOptimizer-Storage'
        Set-Filter $script:main 'Ruta local de la carpeta' $folder
        Invoke-OptimizerButton 'OptimizerScanEntered'
        Assert-OptimizerStatus 'Examinadas 3 entradas.'
        [void](Save-Png $script:main 'optimizer-fase2-ruta')
    }
    Run-Case 'Optimizer fase 2 muestra las estimaciones de limpieza y respeta la negativa' {
        Open-Section 'Optimización'
        Open-OptimizerTab 'OptimizerCleanup'
        $tempRoot = Join-Path $env:LOCALAPPDATA 'Temp'
        [void](New-Item -ItemType Directory -Path $tempRoot -Force)
        $temp = Join-Path $tempRoot ('Guardian-Phase2-' + [Guid]::NewGuid().ToString('N') + '.tmp')
        $excluded = [IO.Path]::ChangeExtension($temp, '.safetensors')
        try {
            [IO.File]::WriteAllBytes($temp, [byte[]]::new(157))
            [IO.File]::WriteAllBytes($excluded, [byte[]]::new(91))
            [IO.File]::SetLastWriteTimeUtc($temp, [DateTime]::UtcNow.AddDays(-36))
            [IO.File]::SetLastWriteTimeUtc($excluded, [DateTime]::UtcNow.AddDays(-36))
            Scroll-Optimizer $true
            Invoke-OptimizerButton 'OptimizerPreviewWindowsCleanup'
            Assert-OptimizerStatus 'Vista previa de Windows actualizada'
            Select-OptimizerRow 'OptimizerWindowsCleanupRows' 'Temporales antiguos del usuario'
            [void](Wait-Until { Find-Cell $script:main 'puede seguir necesitando temporales' } 'No se mostró el motivo de precaución.')
            [void](Save-Png $script:main 'optimizer-fase2-limpieza')
            Invoke-OptimizerButton 'OptimizerReviewWindowsCleanup'
            Send-AuditConfirmation 'Revisar limpieza de Windows' 7
            if ((Get-Item -LiteralPath $temp).Length -ne 157 -or (Get-Item -LiteralPath $excluded).Length -ne 91) {
                throw 'Un archivo sintético fue modificado.'
            }
            'El usuario rechazó abrir la revisión de Windows. Ambos archivos se conservaron íntegros.'
        }
        finally { Remove-Item -LiteralPath $temp, $excluded -ErrorAction SilentlyContinue }
    }
    Run-Case 'Optimizer fase 2 prepara la lista Gaming y confirma el cierre de una app prescindible' {
        $source = Join-Path $env:LOCALAPPDATA 'Programs/OptimizerFixture/OptimizerFixture.exe'
        $path = Join-Path $env:LOCALAPPDATA 'Programs/OptimizerFixture/Phase2OptionalFixture.exe'
        Copy-Item -LiteralPath $source -Destination $path
        $demo = Start-Process -FilePath $path -PassThru
        try {
            Open-OptimizerTab 'OptimizerMemory'
            Set-Filter $script:main 'Buscar procesos de Optimizer' 'Phase2OptionalFixture'
            $row = Wait-Until {
                $grid = Find-Control $script:main '' $controlType::DataGrid 'OptimizerProcesses' -Visible
                if ($grid) { Find-Cell $grid 'Phase2OptionalFixture' }
            } 'No apareció el proceso opcional.' 35
            Select-GridRow $row
            Open-OptimizerTab 'OptimizerGaming'
            Invoke-OptimizerButton 'OptimizerActivateGaming'
            Scroll-Optimizer $true
            Invoke-OptimizerButton 'OptimizerGamingAdd'
            Assert-OptimizerStatus 'Añadida a la lista de Gaming'
            [void](Wait-Until {
                $item = Find-Control $script:main '' $controlType::Text 'OptimizerGamingList'
                if ($item -and $item.Current.Name -match 'Phase2OptionalFixture') { $item }
            } 'La lista no contiene la aplicación sintética.')
            [void](Save-Png $script:main 'optimizer-fase2-gaming')
            Open-OptimizerTab 'OptimizerProductivity'
            Invoke-OptimizerButton 'OptimizerActivateAi'
            Scroll-Optimizer $true
            $ai = Optimizer-Element 'OptimizerAiList' $controlType::Text
            if ($ai.Current.Name -ne 'Sin aplicaciones en la lista.') { throw 'La lista Gaming apareció en el perfil IA.' }
            Invoke-OptimizerButton 'OptimizerAiAdd'
            Assert-OptimizerStatus 'Añadida a la lista de IA'
            [void](Save-Png $script:main 'optimizer-fase2-ia')
            Open-OptimizerTab 'OptimizerGaming'
            Invoke-OptimizerButton 'OptimizerActivateGaming'
            Scroll-Optimizer $true
            $ready = [Diagnostics.Stopwatch]::StartNew()
            do {
                Invoke-OptimizerButton 'OptimizerGamingPlan'
                Start-Sleep -Milliseconds 400
                $item = Find-Control $script:main '' $controlType::Text 'OptimizerStatus'
                if ($item -and $item.Current.Name.StartsWith('1 cierre preparado')) { break }
                Start-Sleep -Seconds 3
            } while ($ready.Elapsed.TotalSeconds -lt 45)
            Assert-OptimizerStatus '1 cierre preparado' 2
            Invoke-OptimizerButton 'OptimizerAnalyze'
            Send-AuditConfirmation 'Confirmar optimización' 7
            if ($demo.HasExited) { throw 'La aplicación se cerró tras rechazar el plan.' }
            Invoke-OptimizerButton 'OptimizerAnalyze'
            Send-AuditConfirmation 'Confirmar optimización' 6
            Assert-OptimizerStatus 'Optimización finalizada.'
            if (-not $demo.WaitForExit(5000)) { throw 'La aplicación sintética sigue abierta.' }
            'La aplicación siguió abierta tras la negativa y terminó por cierre de ventana tras confirmar.'
        }
        finally {
            if (-not $demo.HasExited) { [void]$demo.CloseMainWindow() }
            $demo.Dispose()
        }
    }
}
