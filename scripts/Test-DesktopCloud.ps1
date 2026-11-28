param([Parameter(Mandatory)][string]$Portable, [Parameter(Mandatory)][string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing, System.Windows.Forms
Add-Type @'
using System;
using System.Runtime.InteropServices;
using System.Text;
public static class GuardianProbe {
    [DllImport("user32.dll", SetLastError=true)] public static extern IntPtr OpenInputDesktop(uint flags, bool inherit, uint access);
    [DllImport("user32.dll")] public static extern bool CloseDesktop(IntPtr handle);
    [DllImport("user32.dll", CharSet=CharSet.Unicode, SetLastError=true)] public static extern bool GetUserObjectInformation(IntPtr handle, int index, StringBuilder result, uint size, out uint needed);
}
'@
$desktop = [GuardianProbe]::OpenInputDesktop(0, $false, 1)
$desktopName = [Text.StringBuilder]::new(128)
[uint32]$needed = 0
if ($desktop -ne [IntPtr]::Zero) {
    [void][GuardianProbe]::GetUserObjectInformation($desktop, 2, $desktopName, 256, [ref]$needed)
    [void][GuardianProbe]::CloseDesktop($desktop)
}
$process = $null
$checks = [ordered]@{
    producto = (Get-CimInstance Win32_OperatingSystem).Caption
    version = (Get-CimInstance Win32_OperatingSystem).Version
    sessionId = (Get-Process -Id $PID).SessionId
    usuarioInteractivo = [Environment]::UserInteractive
    escritorioDeEntrada = $desktopName.ToString()
    pantallas = @([Windows.Forms.Screen]::AllScreens | ForEach-Object { "$($_.Bounds.Width)x$($_.Bounds.Height)" })
    formulario = $null
    ventana = $false
    inicioMs = $null
    vivaDurante20s = $false
    error = $null
}
if (Test-Path (Join-Path $env:LOCALAPPDATA 'GuardianPCPro\guardian.db')) {
    throw 'Este runner ya contiene datos de Guardian. Se requiere un perfil efímero limpio.'
}
$launchTime = Get-Date
$started = [Diagnostics.Stopwatch]::StartNew()
try {
    $process = Start-Process -FilePath (Join-Path $Portable 'GuardianPCPro.exe') -WorkingDirectory $Portable -PassThru `
        -RedirectStandardOutput (Join-Path $OutputDirectory 'guardian-stdout.log') `
        -RedirectStandardError (Join-Path $OutputDirectory 'guardian-stderr.log')
    $processId = [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ProcessIdProperty, $process.Id)
    $title = [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty, 'Configurar Guardian PC Pro')
    $dialog = [Windows.Automation.AndCondition]::new($processId, $title)
    do {
        $process.Refresh()
        if ($process.HasExited) { throw "Guardian terminó durante el arranque. Código: $($process.ExitCode)." }
        $form = [Windows.Automation.AutomationElement]::RootElement.FindFirst([Windows.Automation.TreeScope]::Children, $dialog)
        if ($form) {
            $checks.formulario = $form.Current.Name
            $checks.ventana = $true
            $checks.inicioMs = $started.ElapsedMilliseconds
            break
        }
        Start-Sleep -Milliseconds 250
    } while ($started.Elapsed.TotalSeconds -lt 40)
    Start-Sleep -Seconds 20
    $process.Refresh()
    if ($process.HasExited) { throw "Guardian terminó inesperadamente. Código: $($process.ExitCode)." }
    $checks.vivaDurante20s = $true
    $checks.responde = $process.Responding
}
catch { $checks.error = $_.Exception.Message; throw }
finally {
    if ($process -and -not $process.HasExited) {
        [void]$process.CloseMainWindow()
        if (-not $process.WaitForExit(3000)) { $process.Kill() }
    }
    Start-Sleep -Seconds 3
    $events = @(Get-WinEvent -FilterHashtable @{ LogName='Application'; StartTime=$launchTime; Id=1000,1001,1002,1026 } -ErrorAction SilentlyContinue |
        Where-Object { $_.Message -match 'GuardianPCPro\.exe' -and $_.ProviderName -ne 'Windows Error Reporting' } |
        ForEach-Object { [ordered]@{ id=$_.Id; proveedor=$_.ProviderName; horaUtc=$_.TimeCreated.ToUniversalTime(); mensaje=$_.Message } })
    ConvertTo-Json -InputObject $events -Depth 5 | Set-Content -Encoding UTF8 (Join-Path $OutputDirectory 'errores.json')
    $stderr = Join-Path $OutputDirectory 'guardian-stderr.log'
    if (Test-Path $stderr) { Get-Content -LiteralPath $stderr }
    $events | ForEach-Object { Write-Output $_.mensaje }
    $checks | ConvertTo-Json -Depth 4 | Tee-Object -FilePath (Join-Path $OutputDirectory 'sondeo.json')
}
