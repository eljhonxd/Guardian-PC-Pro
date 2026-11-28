param([Parameter(Mandatory)][string]$Portable, [Parameter(Mandatory)][string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing, System.Windows.Forms
Add-Type -Path (Join-Path $PSScriptRoot 'GuardianDesktopNative.cs') -ReferencedAssemblies System.Drawing.dll,System.Windows.Forms.dll
$exe = Join-Path $Portable 'GuardianPCPro.exe'
$db = Join-Path $env:LOCALAPPDATA 'GuardianPCPro/guardian.db'
$report = [ordered]@{ reaperturas=0; cierreInesperado=$false; cierreFinal=$null; tcpNoLocalEnMuestras=$null; errores=@() }
$app = $null
function Start-Verified {
    $instance = Start-Process -FilePath $exe -WorkingDirectory $Portable -PassThru
    [void]$instance.Handle
    $timer = [Diagnostics.Stopwatch]::StartNew()
    try {
        do {
            $instance.Refresh()
            if ($instance.HasExited) { throw "Guardian terminó con código $($instance.ExitCode)." }
            $handle = [GuardianDesktopNative]::FindVisibleWindow($instance.Id, 'Guardian PC Pro')
            if ($handle -ne [IntPtr]::Zero) {
                $view = [Windows.Automation.AutomationElement]::FromHandle($handle)
                $condition = [Windows.Automation.PropertyCondition]::new(
                    [Windows.Automation.AutomationElement]::NameProperty, 'Monitorización activa')
                if ($view.FindFirst([Windows.Automation.TreeScope]::Descendants,$condition)) { return $instance }
            }
            Start-Sleep -Milliseconds 250
        } while ($timer.Elapsed.TotalSeconds -lt 35)
        $titles = [GuardianDesktopNative]::VisibleWindowTitles($instance.Id) -join ' | '
        $visible = if ($view) {
            @($view.FindAll([Windows.Automation.TreeScope]::Descendants, [Windows.Automation.Condition]::TrueCondition) |
                ForEach-Object { $_.Current.Name } | Where-Object { $_ } | Select-Object -First 22) -join ' | '
        }
        throw "La monitorización no volvió al abrir el programa. Ventanas: $titles. Interfaz: $visible"
    }
    catch {
        if (-not $instance.HasExited) { [void]$instance.CloseMainWindow() }
        throw
    }
}
try {
    if (-not (Test-Path -LiteralPath $db)) { throw 'La prueba necesita la base creada por el asistente sintético.' }
    $app = Start-Verified
    $report.reaperturas++
    $app.Kill()
    if (-not $app.WaitForExit(12000)) { throw 'El cierre inesperado no se completó.' }
    $report.cierreInesperado = $true
    $app = Start-Verified
    $report.reaperturas++
    $count = 0
    for ($i = 0; $i -lt 6; $i++) {
        $connections = @(Get-NetTCPConnection -ErrorAction Stop |
            Where-Object { $_.OwningProcess -eq $app.Id -and $_.State -eq 'Established' -and $_.RemoteAddress -notin @('127.0.0.1','::1','::ffff:127.0.0.1') })
        $count += $connections.Count
        Start-Sleep -Seconds 2
    }
    $report.tcpNoLocalEnMuestras = $count
    if ($count -ne 0) { throw 'Se observaron conexiones TCP no locales establecidas para el proceso.' }
    [void]$app.CloseMainWindow()
    if (-not $app.WaitForExit(12000) -or $app.ExitCode -ne 0) { throw 'Falló el cierre normal tras recuperar.' }
    $report.cierreFinal = $app.ExitCode
    $database = & python -c "import sqlite3,sys; print(sqlite3.connect(sys.argv[1]).execute('PRAGMA quick_check').fetchone()[0])" $db
    if ($LASTEXITCODE -ne 0 -or $database -ne 'ok') { throw 'SQLite no pasó quick_check después de la reapertura.' }
    $report.sqlite = $database
}
catch {
    $report.errores += $_.Exception.Message
    throw
}
finally {
    if ($app -and -not $app.HasExited) { [void]$app.CloseMainWindow() }
    $report | ConvertTo-Json -Depth 5 | Tee-Object -FilePath (Join-Path $OutputDirectory 'recuperacion.json')
}
