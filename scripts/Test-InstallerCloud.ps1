param([Parameter(Mandatory)][string]$Original, [Parameter(Mandatory)][string]$Updated, [Parameter(Mandatory)][string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
[void](New-Item -ItemType Directory -Path $OutputDirectory -Force)
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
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
    if (-not $diagnostics) { throw 'El protocolo no abrió Diagnóstico.' }
    Guardian-Database 'verify'
    Record 'Arranque desde el protocolo y migración a 6' 'El ejecutable instalado abrió Diagnóstico. Se conservaron un evento y preferencias del esquema anterior.'
    [void]$app.CloseMainWindow()
    if (-not $app.WaitForExit(15000) -or $app.ExitCode -ne 0) { throw 'El instalado no se cerró normalmente.' }
    Record 'Cierre completo' 'El proceso terminó con código 0.'
    Uninstall-Package
    if (-not (Test-Path -LiteralPath $db)) { throw 'La desinstalación silenciosa perdió el historial.' }
    Guardian-Database 'verify'
    Record 'Desinstalación conservando historial' 'Persisten las preferencias y la fila. Se retiraron ejecutable, acceso directo y URI.'
}
catch {
    $checks.Add([pscustomobject]@{ prueba='Ciclo de instalación'; resultado='FALLA'; evidencia=$_.Exception.Message })
    throw
}
finally {
    if ($app -and -not $app.HasExited) { [void]$app.CloseMainWindow() }
    $checks | Export-Csv -Encoding UTF8 -NoTypeInformation (Join-Path $OutputDirectory 'instalacion.csv')
}
