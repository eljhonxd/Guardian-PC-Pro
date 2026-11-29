function Optimizer-Element([string]$Id, $Type) {
    Wait-Until { Find-Control $script:main '' $Type $Id -Visible } "No apareció el control $Id."
}

function Open-OptimizerTab([string]$Id) {
    $tab = Optimizer-Element $Id $controlType::TabItem
    $selection = $tab.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern)
    $selection.Select()
    [void](Wait-Until { $selection.Current.IsSelected } "No se seleccionó $Id.")
}

function Invoke-OptimizerButton([string]$Id) {
    $button = Optimizer-Element $Id $controlType::Button
    $button.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
}

function Assert-OptimizerStatus([string]$Text, [int]$Seconds = 20) {
    try {
        [void](Wait-Until {
            $field = Find-Control $script:main '' $controlType::Text 'OptimizerStatus' -Visible
            $field -and $field.Current.Name.Contains($Text)
        } "Optimizer no informó: $Text" $Seconds)
    }
    catch {
        $field = Find-Control $script:main '' $controlType::Text 'OptimizerStatus'
        $actual = if ($field) { $field.Current.Name } else { '(control ausente)' }
        throw "Optimizer no informó: $Text Estado final: $actual"
    }
}

function Select-OptimizerRow([string]$Id, [string]$Name) {
    $row = Wait-Until {
        $grid = Find-Control $script:main '' $controlType::DataGrid $Id -Visible
        if ($grid) { Find-Cell $grid $Name }
    } "No se encontró $Name en $Id."
    Select-GridRow $row
}

function Invoke-OptimizerDesktop {
    $root = Join-Path $env:LOCALAPPDATA 'GuardianPCPro'
    $synthetic = Join-Path $root '.guardian-1234567890abcdef1234567890abcdef.tmp'
    $excluded = Join-Path $root 'optimizer-demo.safetensors'
    $fixtureOptimizer = Join-Path $env:RUNNER_TEMP 'GuardianOptimizer-Storage'
    $programDirectory = Join-Path $env:LOCALAPPDATA 'Programs\OptimizerFixture'
    $program = Join-Path $programDirectory 'OptimizerFixture.exe'
    $valueName = 'OptimizerFixture-OneOff'
    $registry = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
    [void](New-Item -ItemType Directory -Path $fixtureOptimizer, $programDirectory -Force)
    $code = @'
using System;
using System.Windows.Forms;
public static class OptimizerFixture
{
    [STAThread]
    public static void Main() {
        Application.Run(new Form { Text = "OptimizerFixture", Width = 260, Height = 125 });
    }
}
'@
    Add-Type -TypeDefinition $code -ReferencedAssemblies System.Windows.Forms.dll -OutputType WindowsApplication -OutputAssembly $program
    foreach ($name in 'same-a.dat','same-b.dat','not-same.dat') {
        [IO.File]::WriteAllText((Join-Path $fixtureOptimizer $name), $(if ($name -eq 'not-same.dat') {'xyz'} else {'abc'}))
    }
    Set-Content -LiteralPath $synthetic -Value 'Temporal sintético inocuo'
    Set-Content -LiteralPath $excluded -Value 'Archivo sintético excluido'
    [IO.File]::SetLastWriteTimeUtc($synthetic, [DateTime]::UtcNow.AddDays(-3))
    [IO.File]::SetLastWriteTimeUtc($excluded, [DateTime]::UtcNow.AddDays(-3))
    $helper = $null
    $startupCommand = '"' + $program + '"'
    try {
        Run-Case 'Optimizer abre el panel y analiza mediciones de Windows' {
            Open-Section 'Optimización'
            [void](Assert-Visible $script:main 'Guardian Optimizer' $controlType::Text)
            [void](Wait-Until { Find-Cell $script:main 'GetPerformanceInfo' } 'No se mostraron los valores de memoria.' 35)
            Invoke-OptimizerButton 'OptimizerAnalyze'
            Assert-OptimizerStatus 'Análisis actualizado.'
            [void](Save-Png $script:main 'optimizer-01-resumen')
        }
        Run-Case 'Optimizer guarda y restaura únicamente el archivo elegido' {
            Open-OptimizerTab 'OptimizerCleanup'
            Invoke-OptimizerButton 'OptimizerRefreshCleanup'
            Assert-OptimizerStatus 'temporales propios incluidos'
            Select-OptimizerRow 'OptimizerCleanupRows' ([IO.Path]::GetFileName($synthetic))
            [void](Save-Png $script:main 'optimizer-02-limpieza')
            Invoke-OptimizerButton 'OptimizerPlanFile'
            Invoke-OptimizerButton 'OptimizerAnalyze'
            Send-AuditConfirmation 'Confirmar optimización' 7
            if (-not (Test-Path -LiteralPath $synthetic)) { throw 'La respuesta negativa movió un archivo.' }
            Invoke-OptimizerButton 'OptimizerAnalyze'
            Send-AuditConfirmation 'Confirmar optimización' 6
            Assert-OptimizerStatus 'Optimización finalizada.'
            if (Test-Path -LiteralPath $synthetic) { throw 'El temporal no pasó al área recuperable.' }
            if (-not (Test-Path -LiteralPath $excluded)) { throw 'El archivo excluido cambió.' }
            Open-OptimizerTab 'OptimizerHistory'
            Select-OptimizerRow 'OptimizerHistoryRows' 'Apartar temporal'
            [void](Save-Png $script:main 'optimizer-03-historial')
            Invoke-OptimizerButton 'OptimizerRestore'
            Send-AuditConfirmation 'Confirmar restauración' 6
            Assert-OptimizerStatus 'Restauración completada.'
            if (-not (Test-Path -LiteralPath $synthetic)) { throw 'No se restauró el temporal.' }
        }
        Run-Case 'Optimizer conserva el análisis si se cancela el selector de carpetas' {
            Open-OptimizerTab 'OptimizerStorage'
            Invoke-OptimizerButton 'OptimizerScan'
            $handle = Wait-Until { Window-DialogHandle $script:mainHandle } 'No se abrió el selector de carpetas.'
            [Windows.Forms.SendKeys]::SendWait('{ESC}')
            [void](Wait-Until { -not [GuardianDesktopNative]::IsForeground($handle) } 'No se canceló el selector.')
            if (Find-Cell $script:main 'Analizando la carpeta seleccionada.') {
                throw 'Cancelar el selector inició un análisis.'
            }
        }
        Run-Case 'Optimizer compara duplicados reales dentro de una carpeta propia' {
            Open-OptimizerTab 'OptimizerStorage'
            Toggle-Ui $script:main 'Comprobar duplicados con SHA-256' 'On'
            Choose-Folder $fixtureOptimizer 'Elegir carpeta y analizar'
            Assert-OptimizerStatus 'Examinadas 3 entradas.'
            [void](Save-Png $script:main 'optimizer-04-almacenamiento')
            $duplicateGrid = Find-Control $script:main '' $controlType::DataGrid 'OptimizerDuplicateRows'
            if (-not $duplicateGrid) { throw 'No existe la tabla de duplicados.' }
            $pattern = $duplicateGrid.GetCurrentPattern([Windows.Automation.GridPattern]::Pattern)
            if ($pattern.Current.RowCount -ne 2) { throw "Windows mostró $($pattern.Current.RowCount) filas de duplicados." }
            $parent = [Windows.Automation.TreeWalker]::RawViewWalker.GetParent($duplicateGrid)
            while ($parent) {
                $scroll = $null
                if ($parent.TryGetCurrentPattern([Windows.Automation.ScrollPattern]::Pattern, [ref]$scroll) -and
                    $scroll.Current.VerticallyScrollable) {
                    $scroll.SetScrollPercent([Windows.Automation.ScrollPattern]::NoScroll, 100.0)
                    break
                }
                $parent = [Windows.Automation.TreeWalker]::RawViewWalker.GetParent($parent)
            }
            if (-not $parent) { throw 'No se pudo desplazar la vista hasta mostrar los duplicados.' }
            [void](Wait-Until { Find-Cell $duplicateGrid 'same-b.dat' } 'La fila del duplicado no se mostró.')
            [void](Save-Png $script:main 'optimizer-12-duplicados')
            $digest = (Get-FileHash -LiteralPath (Join-Path $fixtureOptimizer 'same-a.dat')).Hash
            "Dos archivos repetidos, digest $digest. El tercero tiene el mismo tamaño y contenido distinto."
        }
        Run-Case 'Optimizer retira y restaura una entrada del usuario' {
            [void](New-Item -Path $registry -Force)
            Set-ItemProperty -Path $registry -Name $valueName -Value $startupCommand
            Open-OptimizerTab 'OptimizerStartup'
            Invoke-OptimizerButton 'OptimizerRefreshStartup'
            Assert-OptimizerStatus 'entradas de inicio visibles.'
            Select-OptimizerRow 'OptimizerStartupRows' $valueName
            [void](Save-Png $script:main 'optimizer-05-inicio')
            Invoke-OptimizerButton 'OptimizerPlanStartup'
            Invoke-OptimizerButton 'OptimizerAnalyze'
            Send-AuditConfirmation 'Confirmar optimización' 6
            Assert-OptimizerStatus 'Optimización finalizada.'
            if ($null -ne (Get-Item -LiteralPath $registry).GetValue($valueName, $null)) {
                throw 'La entrada de prueba permaneció en el registro.'
            }
            Open-OptimizerTab 'OptimizerHistory'
            Select-OptimizerRow 'OptimizerHistoryRows' 'Retirar entrada de inicio'
            Invoke-OptimizerButton 'OptimizerRestore'
            Send-AuditConfirmation 'Confirmar restauración' 6
            Assert-OptimizerStatus 'Restauración completada.'
            if ((Get-ItemPropertyValue -Path $registry -Name $valueName) -ne $startupCommand) {
                throw 'La restauración no recuperó el dato original.'
            }
        }
        Run-Case 'Optimizer solicita cierre normal a una aplicación inofensiva' {
            $helper = Start-Process -FilePath $program -PassThru
            Open-OptimizerTab 'OptimizerMemory'
            Set-Filter $script:main 'Buscar procesos de Optimizer' 'OptimizerFixture'
            $row = Wait-Until {
                $grid = Find-Control $script:main '' $controlType::DataGrid 'OptimizerProcesses' -Visible
                if ($grid) { Find-Cell $grid 'OptimizerFixture' }
            } 'No apareció el proceso sintético.' 30
            Select-GridRow $row
            [void](Save-Png $script:main 'optimizer-06-memoria')
            Invoke-OptimizerButton 'OptimizerPlanClose'
            Invoke-OptimizerButton 'OptimizerAnalyze'
            Send-AuditConfirmation 'Confirmar optimización' 6
            Assert-OptimizerStatus 'Optimización finalizada.'
            if (-not $helper.WaitForExit(5000)) { throw 'La aplicación sintética no salió.' }
            Open-OptimizerTab 'OptimizerOverview'
            'El ejecutable sintético respondió a la solicitud de cierre de su ventana.'
        }
        Run-Case 'Optimizer consulta aplicaciones instaladas' {
            Open-OptimizerTab 'OptimizerInstalled'
            Invoke-OptimizerButton 'OptimizerRefreshInstalled'
            Assert-OptimizerStatus 'aplicaciones informadas por el registro'
            [void](Save-Png $script:main 'optimizer-07-aplicaciones')
        }
        Run-Case 'Optimizer activa los perfiles Gaming e IA con un ejecutable elegido' {
            $profileFixture = Start-Process -FilePath $program -PassThru
            try {
                foreach ($profile in @(
                    @{ tab='OptimizerGaming'; activate='OptimizerActivateGaming'; select='OptimizerChooseGame'; name='Gaming'; capture='optimizer-08-gaming' },
                    @{ tab='OptimizerProductivity'; activate='OptimizerActivateAi'; select='OptimizerChooseProductivity'; name='IA y productividad'; capture='optimizer-09-ia' }
                )) {
                    Open-OptimizerTab $profile.tab
                    Invoke-OptimizerButton $profile.activate
                    [void](Assert-Visible $script:main "Perfil activo · $($profile.name)" $controlType::Text)
                    Invoke-OptimizerButton $profile.select
                    Set-LocalFileDialog $program
                    [void](Wait-Until {
                        $grid = Find-Control $script:main '' $controlType::DataGrid 'OptimizerWorkloadRows' -Visible
                        if ($grid) { Find-Cell $grid 'OptimizerFixture' }
                    } "No apareció la aplicación en $($profile.name)." 30)
                    [void](Save-Png $script:main $profile.capture)
                }
            }
            finally {
                if (-not $profileFixture.HasExited) { [void]$profileFixture.CloseMainWindow() }
                $profileFixture.Dispose()
            }
        }
        Run-Case 'Optimizer informa la disponibilidad de los sensores de hardware' {
            Open-OptimizerTab 'OptimizerHardware'
            Invoke-OptimizerButton 'OptimizerRefreshHardware'
            [void](Wait-Until {
                $element = Find-Control $script:main '' $controlType::Text 'OptimizerStatus' -Visible
                $element -and $element.Current.Name -match 'Consulta local de hardware completada|no expuso datos de hardware'
            } 'La consulta de hardware no devolvió un estado.' 30)
            [void](Save-Png $script:main 'optimizer-10-hardware')
        }
        Run-Case 'Optimizer conserva ambas paletas de Guardian' {
            Open-Section 'Configuración'
            Toggle-Ui $script:main 'Usar Liquid Glass Light' 'On'
            try {
                Open-Section 'Optimización'
                Open-OptimizerTab 'OptimizerOverview'
                $light = Save-Png $script:main 'optimizer-11-tema-claro'
                if ($light -lt 100) { throw 'La captura de Optimizer no muestra un tema claro.' }
            }
            finally {
                Open-Section 'Configuración'
                Toggle-Ui $script:main 'Usar Liquid Glass Light' 'Off'
            }
        }
    }
    finally {
        Remove-ItemProperty -Path $registry -Name $valueName -ErrorAction SilentlyContinue
        Get-Process OptimizerFixture -ErrorAction SilentlyContinue | Stop-Process -ErrorAction SilentlyContinue
    }
}
