param([Parameter(Mandatory)][string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
$runId = 46173444445
$token = ConvertTo-SecureString $env:ARTIFACT_READ_TOKEN -AsPlainText -Force
$api = "$env:GITHUB_API_URL/repos/$env:GITHUB_REPOSITORY"
$run = Invoke-RestMethod -Uri "$api/actions/runs/$runId/artifacts" -Authentication Bearer -Token $token
$expected = 'e533ebc'
foreach ($profile in '1h','5h45') {
    $item = @($run.artifacts | Where-Object { $_.name -eq "Guardian-estabilidad-$profile" -and -not $_.expired })
    if ($item.Count -ne 1 -or $item[0].workflow_run.head_sha -notlike "$expected*") {
        throw "No hay un artefacto confirmado para $profile."
    }
    $profileDir = Join-Path $OutputDirectory $profile
    $zip = Join-Path $env:RUNNER_TEMP "guardian-crudo-$profile.zip"
    Invoke-WebRequest -Uri "$api/actions/artifacts/$($item[0].id)/zip" -Authentication Bearer -Token $token -OutFile $zip -MaximumRetryCount 3
    if ($item[0].digest -ne "sha256:$((Get-FileHash -LiteralPath $zip).Hash.ToLowerInvariant())") {
        throw "El SHA-256 de las muestras $profile no coincide."
    }
    Expand-Archive -LiteralPath $zip -DestinationPath $profileDir
    $trace = Join-Path $profileDir 'rendimiento.csv'
    $original = Join-Path $profileDir 'rendimiento-bruto.csv'
    Move-Item -LiteralPath $trace -Destination $original
    $rows = @(Import-Csv -LiteralPath $original)
    $seconds = if ($profile -eq '1h') { 3600 } else { 20700 }
    if ($rows.Count -lt 2 -or [double]$rows[-1].segundos -lt $seconds -or $rows.responde -contains 'False') {
        throw "La ejecución $profile carece de evidencia de estabilidad suficiente."
    }
    $environment = Get-Content -LiteralPath (Join-Path $profileDir 'entorno.json') -Raw | ConvertFrom-Json
    $close = Get-Content -LiteralPath (Join-Path $profileDir 'inicio-y-cierre.json') -Raw | ConvertFrom-Json
    if ($null -eq $close.salida -or $close.salida -ne 0 -or $close.cierreForzado) {
        throw "No se verificó el cierre normal en $profile."
    }
    $data = [Collections.Generic.List[object]]::new()
    $previous = $null
    foreach ($row in $rows) {
        if ($null -eq $previous) { $row.cpuPctEquipo = '' }
        else {
            $elapsed = [double]$row.segundos - [double]$previous.segundos
            if ($elapsed -lt 1) { continue }
            $cpu = [double]$row.cpuAcumuladaSeg - [double]$previous.cpuAcumuladaSeg
            $row.cpuPctEquipo = [Math]::Round(100 * $cpu / ($elapsed * $environment.procesadoresLogicos),3)
        }
        $data.Add($row)
        $previous = $row
    }
    $data | Export-Csv -LiteralPath $trace -NoTypeInformation -Encoding utf8
    @(
        '# Medición normalizada de Guardian PC Pro',
        '',
        "Perfil $profile. Serie de $($rows.Count) muestras brutas, $($data.Count) a intervalos de al menos un segundo.",
        "Duración bruta $($rows[-1].segundos) s. El proceso respondió en cada muestra y cerró con código 0.",
        'La gráfica y las estadísticas por estado se calculan con las muestras normalizadas. El registro original se conserva.'
    ) | Set-Content -LiteralPath (Join-Path $profileDir 'normalizacion.md') -Encoding utf8
    & powershell.exe -NoProfile -NonInteractive -File (Join-Path $PSScriptRoot 'Plot-GuardianPerformance.ps1') -Directory $profileDir
    if ($LASTEXITCODE) { throw "No se generó la gráfica para $profile." }
}
