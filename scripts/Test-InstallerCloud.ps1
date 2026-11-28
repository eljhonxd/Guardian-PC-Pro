param([Parameter(Mandatory)][string]$Original, [Parameter(Mandatory)][string]$Updated, [Parameter(Mandatory)][string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
[void](New-Item -ItemType Directory -Path $OutputDirectory -Force)
Add-Type -AssemblyName WindowsBase,UIAutomationClient,UIAutomationTypes,System.Drawing,System.Windows.Forms
Add-Type -Path (Join-Path $PSScriptRoot 'GuardianDesktopNative.cs') -ReferencedAssemblies System.Drawing.dll,System.Windows.Forms.dll
[GuardianDesktopNative]::EnablePerMonitorDpi()
$checks = [Collections.Generic.List[object]]::new()
$installDir = Join-Path $env:LOCALAPPDATA 'Programs/Guardian PC Pro'
$exe = Join-Path $installDir 'GuardianPCPro.exe'
$data = Join-Path $env:LOCALAPPDATA 'GuardianPCPro'
$db = Join-Path $data 'guardian.db'
$shortcut = Join-Path ([Environment]::GetFolderPath('Programs')) 'Guardian PC Pro/Guardian PC Pro.lnk'
$protocol = 'HKCU:\Software\Classes\guardianpcpro-local\shell\open\command'
$quiet = @('/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART')
$app = $null

function Record([string]$Test, [string]$Detail) {
    $checks.Add([pscustomobject]@{ prueba=$Test; resultado='PASA'; evidencia=$Detail })
    Write-Output "[PASA] $Test. $Detail"
}

function Install-Package([string]$Package) {
    $setup = Start-Process -FilePath $Package -ArgumentList $quiet -PassThru -Wait
    if ($setup.ExitCode -ne 0 -or -not (Test-Path -LiteralPath $exe)) { throw "El instalador devolvió $($setup.ExitCode)." }
}
function Uninstall-Package {
    $remove = Start-Process -FilePath (Join-Path $installDir 'unins000.exe') -ArgumentList $quiet -PassThru -Wait
    if ($remove.ExitCode -ne 0 -or (Test-Path -LiteralPath $exe) -or
        (Test-Path -LiteralPath $protocol) -or (Test-Path -LiteralPath $shortcut)) {
        throw 'El ejecutable, el URI, el acceso directo o el desinstalador no quedaron en el estado esperado.'
    }
}
function Wait-Window([int]$OwnerId) {
    $wait = [Diagnostics.Stopwatch]::StartNew()
    do {
        $candidate = Get-Process -Id $OwnerId -ErrorAction SilentlyContinue
        if (-not $candidate) { throw 'El proceso instalado se cerró antes de mostrar una ventana.' }
        $handle = $candidate.MainWindowHandle
        if ($handle -ne [IntPtr]::Zero) { return $handle }
        Start-Sleep -Milliseconds 200
    } while ($wait.Elapsed.TotalSeconds -lt 35)
    throw 'El instalado no abrió su ventana.'
}
function Choose-UninstallResponse([string]$ExpectedText, [switch]$Completion) {
    $root = [Windows.Automation.AutomationElement]::RootElement
    $any = [Windows.Automation.Condition]::TrueCondition
    $children = [Windows.Automation.TreeScope]::Children
    $tree = [Windows.Automation.TreeScope]::Descendants
    $timer = [Diagnostics.Stopwatch]::StartNew()
    $seen = @()
    do {
        foreach ($window in $root.FindAll($children, $any)) {
            $name = $window.Current.Name
            $class = $window.Current.ClassName
            if ($class -notin @('#32770','TNewTaskDialog','TMessageForm') -and $name -notlike '*Guardian*') { continue }
            if ($ExpectedText -eq 'Guardian PC Pro' -and $name -notlike '*Guardian*') { continue }
            $controls = $window.FindAll($tree, $any)
            $text = @($controls | ForEach-Object { $_.Current.Name }) -join ' '
            if ($text -notlike "*$ExpectedText*") {
                $description = "$class ($name): $text"
                if ($description -notin $seen) { $seen += $description }
                continue
            }
            $expectedButtons = if ($Completion) { @('OK','Aceptar') } else { @('Yes','&Yes','Sí','&Sí') }
            $yes = $controls | Where-Object {
                $_.Current.ControlType -eq [Windows.Automation.ControlType]::Button -and $_.Current.Name -in $expectedButtons
            } | Select-Object -First 1
            $handle = [IntPtr]$window.Current.NativeWindowHandle
            if (-not $yes) {
                $answer = if ($Completion) { 1 } else { 6 }
                [GuardianDesktopNative]::PressDialogCommand($handle, $window.Current.ProcessId, $answer)
                Write-Output "Confirmación nativa procesada en $($window.Current.Name)."
                return
            }
            $pattern = $null
            if ($yes.TryGetCurrentPattern([Windows.Automation.InvokePattern]::Pattern, [ref]$pattern)) {
                $pattern.Invoke()
            }
            else {
                $point = $yes.Current.BoundingRectangle
                [GuardianDesktopNative]::Click($handle,
                    [int]($point.X + $point.Width / 2), [int]($point.Y + $point.Height / 2))
            }
            return
        }
        Start-Sleep -Milliseconds 250
    } while ($timer.Elapsed.TotalSeconds -lt 22)
    throw "No se mostró la confirmación: $ExpectedText. Diálogos vistos: $($seen -join ' | ')"
}

function Guardian-Database([string]$Command) {
    $dbTool = Join-Path $PSScriptRoot 'installer-fixture.py'
    & python $dbTool $db $Command
    if ($LASTEXITCODE) { throw "No se pudo comprobar SQLite ($Command)." }
}

try {
    if (Test-Path $data) { throw 'La prueba exige un perfil efímero sin datos previos.' }
    Install-Package $Original
    if (-not (Test-Path -LiteralPath $shortcut)) { throw 'La instalación anterior no creó su acceso directo.' }
    if ([Diagnostics.FileVersionInfo]::GetVersionInfo($exe).ProductVersion -notlike '0.5.0*') { throw 'El paquete anterior no es 0.5.0.' }
    Record 'Instalación limpia de 0.5.0' 'Ejecutable y acceso directo presentes.'
    [void](New-Item -ItemType Directory -Path $data)
    Guardian-Database 'create'
    $before = (Get-FileHash -LiteralPath $db).Hash
    Install-Package $Updated
    $registered = (Get-Item -LiteralPath $protocol).GetValue('')
    if ($registered -ne ('"{0}" "%1"' -f $exe) -or -not (Test-Path -LiteralPath $shortcut)) {
        throw 'La actualización omitió el URI o el acceso directo.'
    }
    if ($before -ne (Get-FileHash -LiteralPath $db).Hash) { throw 'La instalación modificó el SQLite antes del primer arranque.' }
    Record 'Actualización por EXE conservando datos' 'El archivo SQLite sintético de esquema 5 permaneció idéntico durante la instalación.'
    Start-Process 'guardianpcpro-local://sensores'
    $watch = [Diagnostics.Stopwatch]::StartNew()
    do {
        $app = Get-Process -Name GuardianPCPro -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($app) { break }
        Start-Sleep -Milliseconds 200
    } while ($watch.Elapsed.TotalSeconds -lt 15)
    if (-not $app) { throw 'Windows no activó el protocolo instalado.' }
    [void]$app.Handle
    $handle = Wait-Window $app.Id
    $window = [Windows.Automation.AutomationElement]::FromHandle($handle)
    $condition = [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty, 'Comprobar este equipo')
    $watch.Restart()
    do {
        $diagnostics = $window.FindFirst([Windows.Automation.TreeScope]::Descendants,$condition)
        if ($diagnostics) { break }
        Start-Sleep -Milliseconds 200
    } while ($watch.Elapsed.TotalSeconds -lt 25)
    if (-not $diagnostics) {
        $actual = (Get-CimInstance Win32_Process -Filter "ProcessId = $($app.Id)").CommandLine
        $uri = [regex]::Match($actual, 'guardianpcpro-local://[^" ]+').Value
        $text = @($window.FindAll([Windows.Automation.TreeScope]::Descendants, [Windows.Automation.Condition]::TrueCondition) |
            Where-Object { -not $_.Current.IsOffscreen } | Select-Object -First 28 |
            ForEach-Object { $_.Current.Name }) -join ' | '
        throw "El protocolo no abrió Diagnóstico. URI observado '$uri'. Controles visibles: $text"
    }
    Guardian-Database 'verify'
    Record 'Arranque desde el protocolo y migración a 6' 'El ejecutable instalado abrió Diagnóstico. Se conservaron un evento y preferencias del esquema anterior.'
    [void]$app.CloseMainWindow()
    if (-not $app.WaitForExit(15000) -or $app.ExitCode -ne 0) { throw 'El instalado no se cerró normalmente.' }
    Record 'Cierre completo' 'El proceso terminó con código 0.'
    Uninstall-Package
    if (-not (Test-Path -LiteralPath $db)) { throw 'La desinstalación silenciosa perdió el historial.' }
    Guardian-Database 'verify'
    Record 'Desinstalación conservando historial' 'Persisten las preferencias y la fila. Se retiraron ejecutable, acceso directo y URI.'
    Install-Package $Updated
    $removal = Start-Process -FilePath (Join-Path $installDir 'unins000.exe') -PassThru
    Choose-UninstallResponse 'Guardian PC Pro'
    Choose-UninstallResponse 'Eliminar la base local de Guardian PC Pro'
    try { Choose-UninstallResponse 'desinstal' -Completion } catch { }
    if (-not $removal.WaitForExit(18000)) { throw 'La interfaz de desinstalación no terminó.' }
    if (Test-Path -LiteralPath $db) { throw 'Los datos sintéticos siguen presentes tras la confirmación.' }
    if ((Get-Process -Name GuardianPCPro -ErrorAction SilentlyContinue) -or
        (Test-Path -LiteralPath $shortcut) -or (Test-Path -LiteralPath $protocol)) {
        throw 'Quedaron procesos, accesos directos o URI de Guardian.'
    }
    Record 'Desinstalación con eliminación autorizada' 'Se confirmaron los datos propios y desaparecieron el SQLite, el URI y el acceso directo.'
}
catch {
    $checks.Add([pscustomobject]@{ prueba='Ciclo de instalación'; resultado='FALLA'; evidencia=$_.Exception.Message })
    throw
}
finally {
    if ($app -and -not $app.HasExited) { [void]$app.CloseMainWindow() }
    $checks | Export-Csv -Encoding UTF8 -NoTypeInformation (Join-Path $OutputDirectory 'instalacion.csv')
}
