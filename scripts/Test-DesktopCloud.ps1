param(
    [Parameter(Mandatory)][string]$Portable,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [ValidateRange(20,21600)][int]$StabilitySeconds = 900,
    [switch]$MixedStability,
    [switch]$ResourceStudy,
    [switch]$NotificationProbe,
    [switch]$Optimizer,
    [switch]$OptimizerPhase2,
    [switch]$OptimizerBenchmark,
    [switch]$Vault,
    [switch]$VaultMeasure,
    [switch]$VaultIntegral,
    [switch]$SkipInteractions
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName WindowsBase, UIAutomationClient, UIAutomationTypes, System.Drawing, System.Windows.Forms
Add-Type -Path (Join-Path $PSScriptRoot 'GuardianDesktopNative.cs') -ReferencedAssemblies System.Drawing.dll,System.Windows.Forms.dll
[GuardianDesktopNative]::EnablePerMonitorDpi()

$checks = [Collections.Generic.List[object]]::new()
$samples = [Collections.Generic.List[object]]::new()
$screenshots = [Collections.Generic.List[object]]::new()
$script:appProcess = $null
$script:mainHandle = [IntPtr]::Zero
$script:captureAvailable = $false
$launchTime = Get-Date
$elementType = [Windows.Automation.AutomationElement]
$controlType = [Windows.Automation.ControlType]
$scope = [Windows.Automation.TreeScope]
$os = Get-CimInstance Win32_OperatingSystem
$desktop = [GuardianDesktopNative]::InputDesktop()
$environment = [ordered]@{
    producto = $os.Caption
    version = $os.Version
    compilacionWindows = $os.BuildNumber
    sesion = (Get-Process -Id $PID).SessionId
    usuarioInteractivo = [Environment]::UserInteractive
    escritorioDeEntrada = $desktop
    pantallas = @([Windows.Forms.Screen]::AllScreens | ForEach-Object { "$($_.Bounds.Width)x$($_.Bounds.Height)" })
    procesadoresLogicos = [Environment]::ProcessorCount
    apartamento = [Threading.Thread]::CurrentThread.GetApartmentState().ToString()
    bibliotecaCentroSeguridad = Test-Path -LiteralPath (Join-Path ([Environment]::SystemDirectory) 'wscapi.dll')
}
$environment | ConvertTo-Json | Set-Content -Encoding utf8 (Join-Path $OutputDirectory 'entorno.json')
Write-Output ($environment | ConvertTo-Json -Compress)
$script:captureAvailable = $environment.usuarioInteractivo -and $environment.sesion -gt 0 -and $desktop -eq 'Default'

function Add-Result($Name, $State, $Detail) {
    $checks.Add([pscustomobject]@{ prueba=$Name; estado=$State; detalle=$Detail; horaUtc=[DateTime]::UtcNow.ToString('o') })
    Write-Output "[$State] $Name | $Detail"
}

function Run-Case($Name, [scriptblock]$Action) {
    try {
        $result = & $Action
        Add-Result $Name 'PASA' ($result -join ' ')
    }
    catch { Add-Result $Name 'FALLA' $_.Exception.Message }
}

function Wait-Until([scriptblock]$Condition, [string]$Missing, [int]$Seconds = 12) {
    $wait = [Diagnostics.Stopwatch]::StartNew()
    do {
        if ($script:appProcess -and $script:appProcess.HasExited) {
            $script:appProcess.WaitForExit()
            throw "Guardian terminó con código $($script:appProcess.ExitCode)."
        }
        try {
            $value = & $Condition
            if ($value) { return $value }
        }
        catch [Windows.Automation.ElementNotAvailableException] { }
        Start-Sleep -Milliseconds 160
    } while ($wait.Elapsed.TotalSeconds -lt $Seconds)
    throw $Missing
}

function Find-Control($Parent, [string]$Name, $Type, [string]$Id, [switch]$Visible) {
    $conditions = [Collections.Generic.List[Windows.Automation.Condition]]::new()
    if ($Name) { $conditions.Add([Windows.Automation.PropertyCondition]::new($elementType::NameProperty, $Name)) }
    if ($Type) { $conditions.Add([Windows.Automation.PropertyCondition]::new($elementType::ControlTypeProperty, $Type)) }
    if ($Id) { $conditions.Add([Windows.Automation.PropertyCondition]::new($elementType::AutomationIdProperty, $Id)) }
    if ($Visible) { $conditions.Add([Windows.Automation.PropertyCondition]::new($elementType::IsOffscreenProperty, $false)) }
    $condition = if ($conditions.Count -eq 1) { $conditions[0] } else { [Windows.Automation.AndCondition]::new($conditions.ToArray()) }
    $Parent.FindFirst($scope::Descendants, $condition)
}

function Find-Window([string]$Name) {
    $handle = [GuardianDesktopNative]::FindVisibleWindow($script:appProcess.Id, $Name)
    if ($handle -ne [IntPtr]::Zero) { return $elementType::FromHandle($handle) }
}

function Get-Handle($Element) { [IntPtr]$Element.Current.NativeWindowHandle }

function Assert-Visible($Parent, [string]$Name, $Type) {
    Wait-Until { Find-Control $Parent $Name $Type -Visible } "No se encontró el control visible «$Name»."
}

function Press-UiButton($Parent, [string]$Name) {
    $button = Assert-Visible $Parent $Name $controlType::Button
    $invoke = $button.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern)
    $invoke.Invoke()
}

function Toggle-Ui($Parent, [string]$Name, [string]$Expected) {
    $box = Assert-Visible $Parent $Name $controlType::CheckBox
    $toggle = $box.GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern)
    if ($toggle.Current.ToggleState.ToString() -ne $Expected) { $toggle.Toggle() }
    [void](Wait-Until { $toggle.Current.ToggleState.ToString() -eq $Expected } "La casilla «$Name» no cambió.")
}

function Set-Filter($Parent, [string]$Name, [string]$Value) {
    $edit = Assert-Visible $Parent $Name $controlType::Edit
    $pattern = $edit.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern)
    $pattern.SetValue($Value)
    [void](Wait-Until { $pattern.Current.Value -eq $Value } "El campo «$Name» no reflejó la edición.")
}

function Focus-Window([IntPtr]$Handle) {
    [GuardianDesktopNative]::Focus($Handle)
    if (-not [GuardianDesktopNative]::IsForeground($Handle)) {
        $keyboard = New-Object -ComObject WScript.Shell
        try {
            [void]$keyboard.AppActivate($script:appProcess.Id)
            [GuardianDesktopNative]::Focus($Handle)
        }
        finally { [void][Runtime.InteropServices.Marshal]::ReleaseComObject($keyboard) }
    }
    [void](Wait-Until { [GuardianDesktopNative]::IsForeground($Handle) } 'Windows no puso Guardian en primer plano.' 4)
}

function Open-Section([string]$Name) {
    $navigation = Wait-Until { Find-Control $script:main '' $controlType::Tab 'Navigation' -Visible } 'No se encontró la navegación principal.'
    $tab = Assert-Visible $navigation $Name $controlType::TabItem
    $select = $tab.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern)
    $select.Select()
    [void](Wait-Until { $select.Current.IsSelected } "La pestaña «$Name» no quedó seleccionada.")
    Start-Sleep -Milliseconds 260
}

function Open-Detail([string]$Name) {
    $tab = Assert-Visible $script:main $Name $controlType::TabItem
    $select = $tab.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern)
    $select.Select()
    [void](Wait-Until { $select.Current.IsSelected } "La ficha «$Name» no quedó seleccionada.")
}

function Find-Cell($Parent, [string]$Text) {
    $items = $Parent.FindAll($scope::Descendants, [Windows.Automation.Condition]::TrueCondition)
    foreach ($item in $items) {
        if ($item.Current.IsOffscreen) { continue }
        $name = $item.Current.Name
        if ($name -and $name.IndexOf($Text, [StringComparison]::OrdinalIgnoreCase) -ge 0 -and
            $item.Current.ControlType -notin @($controlType::Edit, $controlType::Window)) { return $item }
        if ($item.Current.ControlType -eq $controlType::DataItem) {
            $value = $null
            if ($item.TryGetCurrentPattern([Windows.Automation.ValuePattern]::Pattern, [ref]$value) -and
                $value.Current.Value.IndexOf($Text, [StringComparison]::OrdinalIgnoreCase) -ge 0) { return $item }
        }
    }
}

function Save-Png($Window, [string]$File) {
    $handle = Get-Handle $Window
    Focus-Window $handle
    Start-Sleep -Milliseconds 300
    $path = Join-Path $OutputDirectory ("capturas/" + $File + '.png')
    $level = [GuardianDesktopNative]::Capture($handle, $script:appProcess.Id, $path)
    $screenshots.Add([pscustomobject]@{ archivo="$File.png"; luminanciaMedia=[Math]::Round($level, 2); horaUtc=[DateTime]::UtcNow.ToString('o') })
    $level
}

function Window-DialogHandle([IntPtr]$Owner) {
    $handle = [GuardianDesktopNative]::ForegroundDialog($script:appProcess.Id, $Owner)
    if ($handle -ne [IntPtr]::Zero) { return $handle }
}

function Confirm-Dialog([IntPtr]$Handle, [string[]]$Names) {
    $dialog = $elementType::FromHandle($Handle)
    foreach ($name in $Names) {
        $accept = Find-Control $dialog $name $controlType::Button -Visible
        if ($accept) {
            $accept.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
            return
        }
    }
    [GuardianDesktopNative]::AcceptDialog($Handle, $script:appProcess.Id)
}

function Choose-Folder([string]$Path, [string]$Button = 'Seleccionar carpeta') {
    Press-UiButton $script:main $Button
    $handle = Wait-Until { Window-DialogHandle $script:mainHandle } 'El selector de carpetas de Windows no apareció.'
    try {
        # Navigate to the directory before using Select Folder, as in Explorer.
        [Windows.Forms.Clipboard]::SetText($Path)
        [Windows.Forms.SendKeys]::SendWait('^l')
        [Windows.Forms.SendKeys]::SendWait('^v')
        [Windows.Forms.SendKeys]::SendWait('{ENTER}')
        Start-Sleep -Milliseconds 500
        if (Window-DialogHandle $script:mainHandle) {
            Confirm-Dialog $handle @('Select Folder','Seleccionar carpeta','OK','Aceptar')
        }
        [void](Wait-Until { -not (Window-DialogHandle $script:mainHandle) } 'El selector no se cerró al confirmar la ruta.')
    }
    finally {
        if ([GuardianDesktopNative]::IsForeground($handle)) { [Windows.Forms.SendKeys]::SendWait('{ESC}') }
    }
}

function Select-GridRow($Cell) {
    $walker = [Windows.Automation.TreeWalker]::RawViewWalker
    $row = $Cell
    while ($row -and $row.Current.ControlType -ne $controlType::DataItem) { $row = $walker.GetParent($row) }
    $pattern = $null
    if ($row -and $row.TryGetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern, [ref]$pattern)) {
        $pattern.Select()
        return
    }

    $bounds = $Cell.Current.BoundingRectangle
    if ($bounds.IsEmpty) { throw 'La celda de la tabla carece de posición visible.' }
    Focus-Window $script:mainHandle
    [GuardianDesktopNative]::Click($script:mainHandle, [int]($bounds.X + $bounds.Width / 2), [int]($bounds.Y + $bounds.Height / 2))
}

function Observe-Stability([int]$Duration) {
    $meter = [Diagnostics.Stopwatch]::StartNew()
    $nextTypes = 0
    $lastTypesPhase = $null
    $ownWpr = $false
    $previousTime = 0.0
    $previousCpu = $null
    $phase = 'visible-activa'
    $nextScan = 0.0
    $scans = 0
    if ($OptimizerBenchmark -and $script:captureAvailable) {
        Open-Section 'Optimización'
        $phase = 'optimizer-abierto'
        [void](Save-Png $script:main 'rendimiento-optimizer-abierto')
    }
    $dataDirectory = Join-Path $env:LOCALAPPDATA 'GuardianPCPro'
    try {
    do {
        $script:appProcess.Refresh()
        if ($script:appProcess.HasExited) { throw "Guardian se cerró tras $([int]$meter.Elapsed.TotalSeconds) segundos." }
        $seconds = $meter.Elapsed.TotalSeconds
        if ($OptimizerBenchmark -and $script:captureAvailable) {
            if ($phase -eq 'optimizer-abierto' -and $seconds -ge $Duration / 4) {
                Open-Section 'Panel principal'
                $phase = 'optimizer-cerrado'
            }
            if ($phase -eq 'optimizer-cerrado' -and $seconds -ge $Duration / 2) {
                [GuardianDesktopNative]::Show($script:mainHandle, 6)
                [void](Wait-Until { [GuardianDesktopNative]::IsIconic($script:mainHandle) } 'No se minimizó.')
                $phase = 'minimizada'
            }
            if ($phase -eq 'minimizada' -and $seconds -ge 3 * $Duration / 4) {
                [GuardianDesktopNative]::Show($script:mainHandle, 9)
                Focus-Window $script:mainHandle
                Open-Section 'Optimización'
                Open-Detail 'Almacenamiento'
                Toggle-Ui $script:main 'Comprobar duplicados con SHA-256' 'On'
                $phase = 'analisis-repetidos'
                $nextScan = $seconds
            }
            if ($phase -eq 'analisis-repetidos' -and $seconds -ge $nextScan -and $seconds + 20 -lt $Duration) {
                $oldStatus = (Find-Control $script:main '' $controlType::Text 'OptimizerStatus' -Visible).Current.Name
                Set-Filter $script:main 'Ruta local de la carpeta' $script:benchmarkFolder
                Press-UiButton $script:main 'Analizar ruta'
                [void](Wait-Until {
                    $control = Find-Control $script:main '' $controlType::Text 'OptimizerStatus' -Visible
                    $control -and $control.Current.Name -ne $oldStatus -and
                        $control.Current.Name -like 'Examinadas 64 entradas.*'
                } 'No terminó un nuevo análisis sintético de 64 archivos.' 35)
                $scans++
                if ($scans -eq 1) { [void](Save-Png $script:main 'rendimiento-optimizer-analisis') }
                $nextScan = $seconds + 55
            }
        }
        elseif ($MixedStability -and $script:captureAvailable) {
            if ($phase -eq 'visible-activa' -and $seconds -ge $Duration / 3) {
                [GuardianDesktopNative]::Show($script:mainHandle, 6)
                [void](Wait-Until { [GuardianDesktopNative]::IsIconic($script:mainHandle) } 'No se minimizó.')
                $phase = 'minimizada-activa'
            }
            if ($phase -eq 'minimizada-activa' -and $seconds -ge 2 * $Duration / 3) {
                [GuardianDesktopNative]::Show($script:mainHandle, 9)
                Focus-Window $script:mainHandle
                Press-UiButton $script:main 'Pausar'
                [void](Assert-Visible $script:main 'Reanudar' $controlType::Button)
                $phase = 'visible-pausada'
                if ($env:GUARDIAN_PAUSE_CONTROL -eq 'minimizada') {
                    [GuardianDesktopNative]::Show($script:mainHandle, 6)
                    [void](Wait-Until { [GuardianDesktopNative]::IsIconic($script:mainHandle) } 'No se minimizó durante la pausa.')
                    $phase = 'minimizada-pausada'
                }
                if ($env:GUARDIAN_PAUSE_TRACE -eq '1') {
                    & wpr.exe -start Handle -filemode -instancename GuardianCiPause | Out-Host
                    if ($LASTEXITCODE) { throw "Windows no permitió iniciar el perfil Handle ($LASTEXITCODE)." }
                    $ownWpr = $true
                }
            }
        }
        $seconds = $meter.Elapsed.TotalSeconds
        $script:appProcess.Refresh()
        $cpu = $script:appProcess.TotalProcessorTime.TotalSeconds
        $io = [GuardianDesktopNative]::ReadProcessIo($script:appProcess.Handle)
        $db = Get-Item -LiteralPath (Join-Path $dataDirectory 'guardian.db') -ErrorAction SilentlyContinue
        $wal = Get-Item -LiteralPath (Join-Path $dataDirectory 'guardian.db-wal') -ErrorAction SilentlyContinue
        $shm = Get-Item -LiteralPath (Join-Path $dataDirectory 'guardian.db-shm') -ErrorAction SilentlyContinue
        $elapsedSinceSample = $seconds - $previousTime
        $cpuPct = if ($null -ne $previousCpu -and $elapsedSinceSample -ge 1 -and $cpu -ge $previousCpu) {
            [Math]::Round(100 * ($cpu - $previousCpu) / ($elapsedSinceSample * $environment.procesadoresLogicos), 3)
        }
        if ($env:GUARDIAN_HANDLE_TOOL -and ($seconds -ge $nextTypes -or $lastTypesPhase -ne $phase)) {
            Write-HandleTypes $script:appProcess $phase ([int]$seconds)
            $nextTypes = $seconds + 90
            $lastTypesPhase = $phase
        }
        $skipPing = $phase -eq 'visible-pausada' -and $env:GUARDIAN_PAUSE_CONTROL -eq 'sin-sondeo-de-ventana'
        $responds = if (-not $skipPing) { $script:appProcess.Responding }
        $samples.Add([pscustomobject]@{
            utc = [DateTime]::UtcNow.ToString('o'); segundos = [Math]::Round($seconds, 3)
            ramMiB = [Math]::Round($script:appProcess.WorkingSet64 / 1MB, 2)
            privadaMiB = [Math]::Round($script:appProcess.PrivateMemorySize64 / 1MB, 2)
            hilos = $script:appProcess.Threads.Count; cpuAcumuladaSeg = [Math]::Round($cpu, 4)
            cpuPctEquipo = $cpuPct; responde = $responds; escenario = $phase
            identificadores = $script:appProcess.HandleCount
            gdi = [GuardianDesktopNative]::GetGuiResources($script:appProcess.Handle,0)
            user = [GuardianDesktopNative]::GetGuiResources($script:appProcess.Handle,1)
            lecturaProcesoBytes = $(if ($null -ne $io) { $io[0] })
            escrituraProcesoBytes = $(if ($null -ne $io) { $io[1] })
            sqliteBytes = $(if ($db) { $db.Length } else { 0 })
            walBytes = $(if ($wal) { $wal.Length } else { 0 })
            shmBytes = $(if ($shm) { $shm.Length } else { 0 })
        })
        if ($responds -eq $false) { throw "La ventana dejó de responder tras $([int]$seconds) segundos." }
        $previousTime = $seconds
        $previousCpu = $cpu
        if ($seconds -lt $Duration) {
            # Preserve a useful CPU measurement interval at the final boundary.
            $nextDelay = [Math]::Min(10.0, [Math]::Max(1.0, $Duration - $seconds))
            Start-Sleep -Milliseconds ([int][Math]::Ceiling(1000 * $nextDelay))
        }
    } while ($seconds -lt $Duration)
    } finally {
        if ($ownWpr) {
            $trace = Join-Path $env:RUNNER_TEMP ('guardian-pause-' + [guid]::NewGuid().ToString('N') + '.etl')
            try {
                & wpr.exe -stop $trace -instancename GuardianCiPause | Out-Host
                if ($LASTEXITCODE) { throw "Windows no pudo cerrar la traza del ensayo ($LASTEXITCODE)." }
                $reader = Join-Path $PSScriptRoot 'HandleTrace/bin/Release/net10.0/HandleTrace.dll'
                & dotnet $reader $trace $script:appProcess.Id (Join-Path $OutputDirectory 'pilas-guardian.json') | Out-Host
                if ($LASTEXITCODE) { throw "El lector no pudo atribuir aperturas durante la pausa ($LASTEXITCODE)." }
            } finally {
                if (Test-Path -LiteralPath $trace) { Remove-Item -LiteralPath $trace }
            }
        }
    }
    if ($OptimizerBenchmark -and $script:captureAvailable) {
        if ($scans -lt 2) { throw 'La sesión no completó dos análisis sintéticos o más.' }
        Add-Result 'Análisis repetidos durante la sesión' 'PASA' "$scans análisis de 64 archivos sintéticos de 2 MiB." | Out-Host
    }
    elseif ($MixedStability -and $script:captureAvailable) {
        if ($env:GUARDIAN_PAUSE_CONTROL -eq 'minimizada') {
            [GuardianDesktopNative]::Show($script:mainHandle, 9)
            Focus-Window $script:mainHandle
        }
        Press-UiButton $script:main 'Reanudar'
        [void](Assert-Visible $script:main 'Pausar' $controlType::Button)
    }
    $pings = @($samples | Where-Object { $_.responde -eq $true }).Count
    "$($samples.Count) muestras durante $([Math]::Round($seconds, 1)) s. El proceso siguió vivo. Respondió en las $pings comprobaciones de ventana habilitadas."
}

$fixture = Join-Path $env:RUNNER_TEMP 'GuardianFixture-Cloud'
[void](New-Item -ItemType Directory -Path $fixture -Force)
if ($OptimizerBenchmark) {
    $script:benchmarkFolder = Join-Path $env:RUNNER_TEMP 'GuardianOptimizer-Benchmark'
    [void](New-Item -ItemType Directory -Path $script:benchmarkFolder -Force)
    $content = [byte[]]::new(2MB)
    for ($i = 0; $i -lt 64; $i++) {
        $content[0] = [byte]($i % 4)
        [IO.File]::WriteAllBytes((Join-Path $script:benchmarkFolder ("sintetico-{0:D2}.dat" -f $i)), $content)
    }
}
[void](New-Item -ItemType Directory -Path (Join-Path $OutputDirectory 'capturas') -Force)
$startup = [ordered]@{ procesoMs=$null; ventanaPrincipalMs=$null; asistenteMs=$null; salida=$null; cierreForzado=$false }
$failure = $null
$listener = $null
$loopClient = $null
$loopServer = $null
try {
    if ($env:GUARDIAN_HANDLE_TOOL) { . (Join-Path $PSScriptRoot 'Invoke-ResourceStudy.ps1') }
    if (Test-Path (Join-Path $env:LOCALAPPDATA 'GuardianPCPro\guardian.db')) {
        throw 'El perfil de prueba ya contiene historial de Guardian.'
    }
    $start = [Diagnostics.Stopwatch]::StartNew()
    $script:appProcess = Start-Process -FilePath (Join-Path $Portable 'GuardianPCPro.exe') -WorkingDirectory $Portable -PassThru `
        -RedirectStandardOutput (Join-Path $OutputDirectory 'guardian-stdout.log') `
        -RedirectStandardError (Join-Path $OutputDirectory 'guardian-stderr.log')
    [void]$script:appProcess.Handle
    $startup.procesoMs = $start.ElapsedMilliseconds
    if (-not $script:captureAvailable) {
        Add-Result 'Escritorio gráfico' 'PENDIENTE' 'No hay escritorio de entrada interactivo. No se intentó capturar ni interactuar.'
        if ($ResourceStudy) { throw 'El estudio por escenarios necesita un escritorio interactivo.' }
        Add-Result 'Supervivencia del proceso' 'PASA' (Observe-Stability $StabilitySeconds)
    }
    else {
        $script:main = Wait-Until { Find-Window 'Guardian PC Pro' } 'La ventana principal no apareció.' 40
        $startup.ventanaPrincipalMs = $start.ElapsedMilliseconds
        $script:mainHandle = Get-Handle $script:main
        Add-Result 'Arranque de WPF' 'PASA' "Ventana principal disponible para UI Automation en $($startup.ventanaPrincipalMs) ms."
        $wizard = Wait-Until {
            $initializationError = Find-Control $script:main 'Error de inicialización' $controlType::Text
            if ($initializationError) {
                $visibleText = $script:main.FindAll($scope::Descendants, [Windows.Automation.PropertyCondition]::new(
                    $elementType::ControlTypeProperty, $controlType::Text)) |
                        Where-Object { -not $_.Current.IsOffscreen } | ForEach-Object { $_.Current.Name }
                throw ('Inicialización incompleta. Textos visibles: ' + ($visibleText -join ' | '))
            }
            Find-Window 'Configurar Guardian PC Pro'
        } 'El asistente de primer inicio no apareció.' 25
        $startup.asistenteMs = $start.ElapsedMilliseconds
        if (-not $SkipInteractions) { Run-Case 'Captura del asistente de primer inicio' {
            [void](Assert-Visible $wizard 'Tu equipo, tus datos' $controlType::Text)
            [void](Save-Png $wizard '01-asistente-primer-inicio')
        } }
        Press-UiButton $wizard 'Continuar'
        [void](Assert-Visible $wizard 'Sensores y permisos' $controlType::Text)
        Press-UiButton $wizard 'Atrás'
        [void](Assert-Visible $wizard 'Tu equipo, tus datos' $controlType::Text)
        Press-UiButton $wizard 'Continuar'
        [void](Assert-Visible $wizard 'Sensores y permisos' $controlType::Text)
        Press-UiButton $wizard 'Continuar'
        [void](Assert-Visible $wizard 'Elige qué observar' $controlType::Text)
        Press-UiButton $wizard 'Continuar'
        [void](Assert-Visible $wizard 'Historial y privacidad' $controlType::Text)
        Toggle-Ui $wizard 'Iniciar la monitorización al terminar' 'On'
        Press-UiButton $wizard 'Guardar configuración'
        [void](Wait-Until { -not (Find-Window 'Configurar Guardian PC Pro') } 'El asistente no terminó.')
        Add-Result 'Navegación del asistente' 'PASA' 'Se avanzó por las cuatro páginas, se volvió atrás y se guardó.'
        [GuardianDesktopNative]::Show($script:mainHandle, 3)
        Focus-Window $script:mainHandle
        [void](Assert-Visible $script:main 'Pausar' $controlType::Button)
        if ($Optimizer -and $SkipInteractions) {
            Open-Section 'Optimización'
            [void](Assert-Visible $script:main 'Guardian Optimizer' $controlType::Text)
        }
        if (-not $SkipInteractions) {
            Run-Case 'Panel principal y captura de tema oscuro' {
                Open-Section 'Panel principal'
                $script:darkLevel = Save-Png $script:main '02-panel-principal'
                Copy-Item -LiteralPath (Join-Path $OutputDirectory 'capturas/02-panel-principal.png') -Destination (Join-Path $OutputDirectory 'capturas/11-tema-oscuro.png')
                $screenshots.Add([pscustomobject]@{archivo='11-tema-oscuro.png'; luminanciaMedia=[Math]::Round($script:darkLevel,2); horaUtc=[DateTime]::UtcNow.ToString('o'); fuente='02-panel-principal.png'})
            }
            Run-Case 'Procesos y filtro por PID de prueba' {
                Open-Section 'Procesos'
                $filter = 'Buscar por nombre, PID o ruta'
                Set-Filter $script:main $filter ([string]$script:appProcess.Id)
                [void](Wait-Until { Find-Cell $script:main 'GuardianPCPro' } 'El PID propio no apareció en la tabla.')
                [void](Save-Png $script:main '03-procesos')
                Set-Filter $script:main $filter 'GuardianFixtureNoCoincide123'
                [void](Wait-Until { -not (Find-Cell $script:main 'GuardianPCPro') } 'El filtro no retiró el proceso.')
            }
            Run-Case 'Conexión TCP y filtro de puerto de bucle local' {
                $listener = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, 0)
                $listener.Start()
                $port = $listener.LocalEndpoint.Port
                $loopClient = [Net.Sockets.TcpClient]::new()
                $loopClient.Connect([Net.IPAddress]::Loopback, $port)
                $loopServer = $listener.AcceptTcpClient()
                try {
                    Open-Section 'Conexiones de red'
                    Set-Filter $script:main 'Buscar por aplicación, IP o puerto' "127.0.0.1:$port"
                    [void](Wait-Until { Find-Cell $script:main "127.0.0.1:$port" } 'La tabla no expuso la conexión de prueba.' 20)
                    [void](Save-Png $script:main '04-conexiones')
                }
                finally { $loopServer.Dispose(); $loopClient.Dispose(); $listener.Stop() }
            }
            Run-Case 'Ficha de una aplicación vigilada' {
                Open-Section 'Procesos'
                Set-Filter $script:main 'Buscar por nombre, PID o ruta' ([string]$script:appProcess.Id)
                $own = Wait-Until {
                    $grid = Find-Control $script:main '' $controlType::DataGrid -Visible
                    if ($grid) { Find-Cell $grid 'GuardianPCPro' }
                } 'El proceso propio no apareció.'
                Select-GridRow $own
                Press-UiButton $script:main 'Vigilar proceso'
                [void](Wait-Until { Find-Cell $script:main 'Aplicación guardada:' } 'No se guardó la aplicación seleccionada.')
                Open-Section 'Aplicaciones vigiladas'
                $row = Wait-Until {
                    $grid = Find-Control $script:main '' $controlType::DataGrid -Visible
                    if ($grid) { Find-Cell $grid 'GuardianPCPro.exe' }
                } 'El ejecutable elegido no apareció.' 20
                Select-GridRow $row
                $expander = Assert-Visible $script:main 'Ficha de la aplicación seleccionada'
                $expander.GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
                Open-Detail 'Conexiones'
                [void](Assert-Visible $script:main 'Referencia de destinos habituales')
                'Se vigiló el ejecutable de Guardian desde la tabla de procesos y se abrió su ficha de conexiones.'
            }
            Run-Case 'Captura de aplicaciones vigiladas' {
                Open-Section 'Aplicaciones vigiladas'
                [void](Save-Png $script:main '05-aplicaciones-vigiladas')
            }
            Run-Case 'Monitor de archivos y carpeta sintética' {
                Open-Section 'Monitor de archivos'
                Choose-Folder $fixture
                [void](Wait-Until { Find-Cell $script:main 'GuardianFixture-Cloud' } 'La carpeta no apareció en el ámbito.' 15)
                [void](Wait-Until { Find-Cell $script:main 'Carpetas activas: 1.' } 'El monitor no activó la carpeta.' 15)
                Set-Content -LiteralPath (Join-Path $fixture 'muestra.txt') -Value 'Prueba local inofensiva de Guardian.'
                Rename-Item -LiteralPath (Join-Path $fixture 'muestra.txt') -NewName 'muestra.prueba'
                Press-UiButton $script:main 'Abrir historial'
                [void](Assert-Visible $script:main 'Buscar por aplicación o actividad' $controlType::Edit)
                [void](Wait-Until { Find-Cell $script:main 'Renombrado' } 'El historial no mostró el renombrado sintético.' 25)
            }
            Run-Case 'Captura del monitor de archivos' {
                Open-Section 'Monitor de archivos'
                [void](Save-Png $script:main '06-monitor-archivos')
            }
            Run-Case 'Pantalla de detección y control seguro' {
                Open-Section 'Detección de amenazas'
                [void](Assert-Visible $script:main 'Consultar registro' $controlType::Button)
                [void](Save-Png $script:main '07-deteccion-amenazas')
            }
            Run-Case 'Firewall, pestaña de inventario y filtro' {
                Open-Section 'Firewall'
                [void](Assert-Visible $script:main 'Actualizar perfiles' $controlType::Button)
                Press-UiButton $script:main 'Actualizar perfiles'
                Open-Detail 'Inventario de reglas'
                Set-Filter $script:main 'Buscar por regla o ruta de aplicación' 'GuardianFixtureNoCoincide123'
                Press-UiButton $script:main 'Consultar reglas'
                [void](Wait-Until { Find-Cell $script:main 'obtenidas.' } 'Faltó el resultado de la consulta del inventario.' 20)
                [void](Save-Png $script:main '08-firewall')
            }
            Run-Case 'Diagnóstico y pruebas sintéticas integradas' {
                Open-Section 'Diagnóstico de sensores'
                [void](Assert-Visible $script:main 'Comprobar este equipo' $controlType::Button)
                [void](Save-Png $script:main '09-diagnostico')
                Open-Detail 'Pruebas sintéticas'
                Press-UiButton $script:main 'Iniciar pruebas'
                $confirmation = Wait-Until { Window-DialogHandle $script:mainHandle } 'No apareció la confirmación de la prueba sintética.'
                Confirm-Dialog $confirmation @('OK','Aceptar')
                $result = Wait-Until {
                    Find-Cell $script:main 'señales sintéticas comprobadas.'
                } 'Las pruebas sintéticas no terminaron.' 45
                [void](Save-Png $script:main '13-diagnostico-sintetico')
                if ($result.Current.Name -notlike '4 de 4*') { throw $result.Current.Name }
                $result.Current.Name
            }
            Run-Case 'Configuración y conmutación de temas' {
                Open-Section 'Configuración'
                [void](Assert-Visible $script:main 'Usar Liquid Glass Light' $controlType::CheckBox)
                [void](Save-Png $script:main '10-configuracion')
                Toggle-Ui $script:main 'Usar Liquid Glass Light' 'On'
                Open-Section 'Panel principal'
                $light = Save-Png $script:main '12-tema-claro'
                if ($null -eq $script:darkLevel -or $light - $script:darkLevel -lt 35) {
                    throw 'Los píxeles de las dos capturas no acreditan un cambio de tema.'
                }
                Open-Section 'Configuración'
                Toggle-Ui $script:main 'Usar Liquid Glass Light' 'Off'
                'El control cambió y la captura del tema claro tuvo más luminancia que la del oscuro.'
            }
            Run-Case 'Navegación con animaciones activas y reducidas' {
                Open-Section 'Configuración'
                Toggle-Ui $script:main 'Reducir animaciones' 'Off'
                Open-Section 'Procesos'
                [void](Assert-Visible $script:main 'Buscar por nombre, PID o ruta' $controlType::Edit)
                Open-Section 'Configuración'
                Toggle-Ui $script:main 'Reducir animaciones' 'On'
                Open-Section 'Procesos'
                [void](Assert-Visible $script:main 'Buscar por nombre, PID o ruta' $controlType::Edit)
                'Se comprobó el cambio de opción y la navegación en ambos estados. La fluidez subjetiva queda pendiente.'
            }
            Run-Case 'Redimensionar, minimizar y restaurar' {
                $before = [GuardianDesktopNative]::Width($script:mainHandle)
                [GuardianDesktopNative]::Show($script:mainHandle, 9)
                [GuardianDesktopNative]::Resize($script:mainHandle, 830, 610)
                [void](Wait-Until { [GuardianDesktopNative]::Width($script:mainHandle) -lt $before } 'La ventana mantuvo el mismo ancho.')
                [GuardianDesktopNative]::Show($script:mainHandle, 6)
                [void](Wait-Until { [GuardianDesktopNative]::IsIconic($script:mainHandle) } 'Windows no marcó la ventana como minimizada.')
                [GuardianDesktopNative]::Show($script:mainHandle, 9)
                [void](Wait-Until { -not [GuardianDesktopNative]::IsIconic($script:mainHandle) } 'La ventana no se restauró.')
                [GuardianDesktopNative]::Show($script:mainHandle, 3)
                Focus-Window $script:mainHandle
                Open-Section 'Panel principal'
                'Se verificaron el ancho y los estados Win32.'
            }
            Run-Case 'Pausa y reanudación' {
                Press-UiButton $script:main 'Pausar'
                [void](Assert-Visible $script:main 'Reanudar' $controlType::Button)
                Press-UiButton $script:main 'Reanudar'
                [void](Assert-Visible $script:main 'Pausar' $controlType::Button)
            }
        }
        if (-not $SkipInteractions -and (Test-Path (Join-Path $PSScriptRoot 'Invoke-DesktopAudit.ps1'))) {
            . (Join-Path $PSScriptRoot 'Invoke-DesktopAudit.ps1')
            Invoke-ExtraDesktopAudit
            if ($Optimizer) {
                . (Join-Path $PSScriptRoot 'Invoke-OptimizerDesktop.ps1')
                Invoke-OptimizerDesktop
                if ($OptimizerPhase2) {
                    . (Join-Path $PSScriptRoot 'Invoke-OptimizerPhase2.ps1')
                    Invoke-OptimizerPhase2
                }
            }
        }
        if ($Vault -or $VaultMeasure) {
            . (Join-Path $PSScriptRoot 'Invoke-VaultDesktop.ps1')
            if ($Vault) { Invoke-VaultDesktop }
            if ($VaultIntegral) {
                . (Join-Path $PSScriptRoot 'Invoke-OptimizerDesktop.ps1')
                . (Join-Path $PSScriptRoot 'Invoke-VaultIntegral.ps1')
            }
            if ($VaultMeasure) {
                Run-Case 'Guardian Vault importa 128 MiB y se bloquea por inactividad' { Invoke-VaultMeasurement }
                if ($VaultIntegral) {
                    Run-Case 'Guardian Vault recupera archivos de varios tamaños y mide los procesos del motor' {
                        # The previous case has already created and locked the fixture.
                        Invoke-VaultIntegralTransfers
                    }
                    Run-Case 'Guardian Vault indica dónde quedó una exportación interrumpida' {
                        Invoke-VaultInterruptedExportFixture
                    }
                }
            }
        }
        if ($NotificationProbe) {
            . (Join-Path $PSScriptRoot 'Test-NativeNotification.ps1')
            Invoke-NativeNotificationAudit
        }
        Focus-Window $script:mainHandle
        Open-Section 'Panel principal'
        [void](Assert-Visible $script:main 'Pausar' $controlType::Button)
        if ($ResourceStudy) {
            . (Join-Path $PSScriptRoot 'Invoke-OptimizerDesktop.ps1')
            . (Join-Path $PSScriptRoot 'Invoke-VaultDesktop.ps1')
            . (Join-Path $PSScriptRoot 'Invoke-ResourceStudy.ps1')
            Add-Result 'Estabilidad y consumo real' 'PASA' (Invoke-ResourceStudy $StabilitySeconds)
        }
        else { Add-Result 'Estabilidad y consumo real' 'PASA' (Observe-Stability $StabilitySeconds) }
        if ($StabilitySeconds -ge 900) {
            [void](Assert-Visible $script:main 'Pausar' $controlType::Button)
            Add-Result 'Respuesta al terminar la sesión de estabilidad' 'PASA' 'UI Automation siguió identificando el control después de la última muestra.'
        }
        $closeWatch = [Diagnostics.Stopwatch]::StartNew()
        [GuardianDesktopNative]::Close($script:mainHandle)
        if (-not $script:appProcess.WaitForExit(12000)) { throw 'Guardian no terminó tras solicitar cierre normal.' }
        $startup.cierreMs = $closeWatch.ElapsedMilliseconds
        $startup.salida = $script:appProcess.ExitCode
        if ($startup.salida -ne 0) { throw "Guardian terminó con código $($startup.salida)." }
        Add-Result 'Cierre normal' 'PASA' 'El proceso terminó con código 0.'
        if ($Vault) {
            Run-Case 'Guardian Vault reabre tras un cierre forzado durante la importación' { Invoke-VaultAbruptRecovery }
            if ($VaultIntegral) {
                Invoke-VaultIntegralDesktop
                Invoke-VaultExplorerDrag
                Run-Case 'Arrastre OLE de archivo sintético a Guardian Vault' { Invoke-VaultOleDrag }
            }
        }
    }
}
catch {
    $failure = $_.Exception.Message
    if ($script:appProcess -and -not $script:appProcess.HasExited) {
        Write-Output ('Ventanas visibles de Guardian: ' + ([GuardianDesktopNative]::VisibleWindowTitles($script:appProcess.Id) -join ' | '))
    }
    Add-Result 'Ejecución de Guardian' 'FALLA' $failure
}
finally {
    if ($script:appProcess -and -not $script:appProcess.HasExited) {
        [void]$script:appProcess.CloseMainWindow()
        if (-not $script:appProcess.WaitForExit(3000)) {
            $startup.cierreForzado = $true
            $script:appProcess.Kill()
            [void]$script:appProcess.WaitForExit(3000)
        }
    }
    if ($script:appProcess -and $script:appProcess.HasExited -and $null -eq $startup.salida) {
        $startup.salida = $script:appProcess.ExitCode
    }
    Start-Sleep -Seconds 2
    $events = @(Get-WinEvent -FilterHashtable @{ LogName='Application'; StartTime=$launchTime; Id=1000,1002,1026 } -ErrorAction SilentlyContinue |
        Where-Object { $_.Message -match 'GuardianPCPro\.exe' } |
        ForEach-Object { [ordered]@{ id=$_.Id; proveedor=$_.ProviderName; horaUtc=$_.TimeCreated.ToUniversalTime(); mensaje=$_.Message } })
    ConvertTo-Json -InputObject $events -Depth 5 | Set-Content -Encoding UTF8 (Join-Path $OutputDirectory 'errores.json')
    $startup | ConvertTo-Json | Set-Content -Encoding UTF8 (Join-Path $OutputDirectory 'inicio-y-cierre.json')
    $checks | Export-Csv -Encoding UTF8 -NoTypeInformation (Join-Path $OutputDirectory 'pruebas-graficas.csv')
    $screenshots | Export-Csv -Encoding UTF8 -NoTypeInformation (Join-Path $OutputDirectory 'capturas.csv')
    if ($samples.Count -gt 0) {
        $samples | Export-Csv -Encoding UTF8 -NoTypeInformation (Join-Path $OutputDirectory 'rendimiento.csv')
        $samples[-1].psobject.Properties | ForEach-Object { Write-Output "Última muestra $($_.Name) $($_.Value)" }
        foreach ($metric in 'ramMiB','privadaMiB','hilos','cpuPctEquipo','identificadores','sqliteBytes','walBytes') {
            $stats = $samples | Where-Object { $null -ne $_.$metric } | Measure-Object -Property $metric -Minimum -Maximum -Average
            Write-Output "Rendimiento $metric min=$($stats.Minimum) media=$($stats.Average) max=$($stats.Maximum)"
        }
    }
    $report = @(
        '# Guardian PC Pro 0.6.0 en el runner de escritorio', '',
        "Sistema $($environment.producto), compilación $($environment.compilacionWindows). Escritorio $desktop. Resolución $($environment.pantallas -join ', ').", '',
        "Ventana principal $($startup.ventanaPrincipalMs) ms desde el lanzamiento. Asistente $($startup.asistenteMs) ms. Capturas registradas $($screenshots.Count).",
        "Eventos de error o bloqueo atribuidos al ejecutable $($events.Count).", '',
        '## Resultados', ''
    )
    $report += @($checks | ForEach-Object { "- **$($_.estado)** $($_.prueba). $($_.detalle)" })
    $report += @('', '## Alcance pendiente', '',
        '- Validación en Windows 11 físico, Narrador, DPI múltiple, Mica y Acrylic con equipo de referencia, y fluidez visual.',
        '- Notificaciones interactivas instaladas, antivirus de terceros, Sysmon, ETW optativo, RDP y auditoría de archivos con SACL.',
        '- Las muestras de RAM son el conjunto de trabajo. CPU usa el tiempo del proceso dividido entre el intervalo y todos los procesadores lógicos. La primera muestra de CPU carece de intervalo.',
        '- Las capturas PNG son recortes de la ventana visible obtenidos del escritorio con CopyFromScreen. No se rellenan capturas faltantes.',
        '- El código 0 indica que el proceso terminó normalmente. La ausencia de eventos en el registro solo cubre la ventana temporal de esta ejecución.')
    $report | Set-Content -Encoding UTF8 (Join-Path $OutputDirectory 'informe.md')
    $stderr = Join-Path $OutputDirectory 'guardian-stderr.log'
    if (Test-Path -LiteralPath $stderr) { Get-Content -LiteralPath $stderr }
    $events | ForEach-Object { Write-Output $_.mensaje }
}
if ($failure -or $events.Count -gt 0 -or @($checks | Where-Object estado -eq 'FALLA').Count -gt 0) { exit 1 }
