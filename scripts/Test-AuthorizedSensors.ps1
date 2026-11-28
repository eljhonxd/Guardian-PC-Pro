param([Parameter(Mandatory)][string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
[void](New-Item -ItemType Directory -Path $OutputDirectory -Force)
$report = [ordered]@{ plataforma = (Get-CimInstance Win32_OperatingSystem).Caption }
$folder = Join-Path $env:RUNNER_TEMP 'Guardian-Sacl-Fixture'
try {
    foreach ($channel in 'Security','Microsoft-Windows-Sysmon/Operational','Microsoft-Windows-Windows Defender/Operational') {
        $health = try {
            $log = Get-WinEvent -ListLog $channel -ErrorAction Stop
            if ($log.IsEnabled) { 'Disponible' } else { 'Desactivado' }
        }
        catch {
            if ($_.Exception -is [UnauthorizedAccessException]) { 'Permisos insuficientes' }
            elseif ($_.FullyQualifiedErrorId -like 'NoMatchingLogsFound*') { 'No disponible' }
            else { "Error de consulta: $($_.Exception.GetType().Name)" }
        }
        $report[$channel] = $health
    }

    # File System subcategory. Read the policy in effect, leaving it intact.
    $subcategory = '{0CCE921D-69AE-11D9-BED3-505054503030}'
    $policy = @(& auditpol.exe /get "/subcategory:$subcategory" /r)
    $policyExit = $LASTEXITCODE
    $policyRows = if ($policyExit -eq 0) { @($policy | ConvertFrom-Csv) } else { @() }
    $existing = if ($policyRows) { $policyRows[0].'Inclusion Setting' }
    $report.politicaSistemaArchivos = if ($existing) { $existing } else { 'Sin comprobar' }
    if ($report.Security -ne 'Disponible' -or $existing -notlike '*Success*') {
        $report.evento4663 = 'PENDIENTE. La política de éxito o el acceso al registro no están disponibles.'
        return
    }

    [void](New-Item -ItemType Directory -Path $folder -Force)
    $path = Join-Path $folder 'lectura-inocua.txt'
    Set-Content -LiteralPath $path -Encoding Ascii -Value 'Guardian: contenido sintético.'
    try {
        $acl = Get-Acl -LiteralPath $path -Audit
        $sid = [Security.Principal.WindowsIdentity]::GetCurrent().User
        $rule = [Security.AccessControl.FileSystemAuditRule]::new($sid,
            [Security.AccessControl.FileSystemRights]::ReadData, [Security.AccessControl.AuditFlags]::Success)
        $acl.AddAuditRule($rule)
        Set-Acl -LiteralPath $path -AclObject $acl
    }
    catch {
        $report.evento4663 = "PENDIENTE. Windows no permitió la SACL del archivo sintético ($($_.Exception.GetType().Name))."
        return
    }
    $start = Get-Date
    [void][IO.File]::ReadAllText($path)
    $deadline = [Diagnostics.Stopwatch]::StartNew()
    do {
        $matches = @(Get-WinEvent -FilterHashtable @{LogName='Security';Id=4663;StartTime=$start} -ErrorAction SilentlyContinue |
            ForEach-Object {
                $xml = [xml]$_.ToXml()
                $fields = @{}
                foreach ($field in $xml.Event.EventData.Data) { $fields[$field.Name] = $field.'#text' }
                if ($fields.ObjectName -eq $path -and ($fields.AccessMask -match '^0x[0-9a-f]+$') -and
                    (([Convert]::ToInt32($fields.AccessMask.Substring(2),16) -band 1) -eq 1)) {
                    [pscustomobject]@{ horaUtc = $_.TimeCreated.ToUniversalTime(); origen = 'Microsoft-Windows-Security-Auditing'; evento = 4663 }
                }
            })
        if ($matches.Count) { break }
        Start-Sleep -Milliseconds 500
    } while ($deadline.Elapsed.TotalSeconds -lt 14)
    if ($matches.Count) {
        $report.evento4663 = 'PASA. Windows registró el derecho de lectura del archivo sintético.'
        $report.coincidenciasSinteticas = $matches.Count
    }
    else {
        $report.evento4663 = 'PENDIENTE. El registro no expuso el evento de lectura en esta sesión.'
    }
}
finally {
    if (Test-Path -LiteralPath $folder) {
        Remove-Item -LiteralPath (Join-Path $folder 'lectura-inocua.txt') -ErrorAction SilentlyContinue
        Remove-Item -LiteralPath $folder -ErrorAction SilentlyContinue
    }
    $report | ConvertTo-Json -Depth 3 | Tee-Object -FilePath (Join-Path $OutputDirectory 'canales-y-auditoria.json')
}
