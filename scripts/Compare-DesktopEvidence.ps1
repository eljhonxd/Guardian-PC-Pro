param([Parameter(Mandatory)][string]$Evidence)
$ErrorActionPreference = 'Stop'
$token = ConvertTo-SecureString $env:ARTIFACT_READ_TOKEN -AsPlainText -Force
function Receive-Evidence([long]$Artifact, [string]$Commit) {
    $endpoint = "$env:GITHUB_API_URL/repos/$env:GITHUB_REPOSITORY/actions/artifacts/$Artifact"
    $info = Invoke-RestMethod -Uri $endpoint -Authentication Bearer -Token $token
    if ($info.workflow_run.head_sha -notlike "$Commit*") { throw 'La comparación perdió su referencia.' }
    $archive = Join-Path $env:RUNNER_TEMP "guardian-capturas-$Artifact.zip"
    Invoke-WebRequest -Uri "$endpoint/zip" -Authentication Bearer -Token $token -OutFile $archive -MaximumRetryCount 3
    if ("sha256:$((Get-FileHash -LiteralPath $archive).Hash.ToLowerInvariant())" -ne $info.digest) {
        throw 'El SHA-256 de las capturas anteriores no coincide.'
    }
    $destination = Join-Path $env:RUNNER_TEMP "guardian-capturas-$Artifact"
    Expand-Archive -LiteralPath $archive -DestinationPath $destination
    return $destination
}
$source = Receive-Evidence 15245455790 'c467fa80325b1fd8f1d97dda462fab7bd7155e1b'
$history = Receive-Evidence 15275407814 'cbd4230'
$reference = Receive-Evidence 15284848422 '01c5d33'
$comparison = Join-Path $Evidence 'comparacion'
[void](New-Item -Type Directory -Path $comparison -Force)
$pairs = foreach ($name in '03-procesos.png','02-panel-principal.png','12-tema-claro.png','19-historial.png','26-referencia-tcp.png') {
    $origin = $source
    $label = 'c467fa8'
    if ($name -eq '19-historial.png') {
        $origin = $history
        $label = 'cbd4230'
    }
    elseif ($name -eq '26-referencia-tcp.png') {
        $origin = $reference
        $label = '01c5d33'
    }
    $before = @(Get-ChildItem -LiteralPath $origin -Recurse -File -Filter $name)
    $after = Join-Path $Evidence "capturas/$name"
    if ($before.Count -ne 1 -or -not (Test-Path -LiteralPath $after)) {
        throw "Falta una captura real para la comparación $name."
    }
    Copy-Item -LiteralPath $before[0].FullName -Destination (Join-Path $comparison "antes-$name")
    Copy-Item -LiteralPath $after -Destination (Join-Path $comparison "despues-$name")
    "<section><h2>$name</h2><div><figure><figcaption>Antes · $label</figcaption><img src='antes-$name' alt='Captura de la versión anterior'></figure><figure><figcaption>Después · $env:GITHUB_SHA</figcaption><img src='despues-$name' alt='Captura de la versión revisada'></figure></div></section>"
}
@"
<!doctype html>
<html lang="es"><meta charset="utf-8"><meta name="viewport" content="width=device-width">
<title>Comparación visual de Guardian PC Pro</title>
<style>body{margin:2rem;font:16px/1.5 system-ui;color:#152538;background:#f2f6fb}section div{display:flex;flex-wrap:wrap;gap:1rem}figure{margin:0;flex:1 1 360px}img{width:100%;height:auto}h2{font-size:1.2rem}</style>
<h1>Comparación visual de Guardian PC Pro</h1>
<p>Capturas de dos ejecuciones reales en el runner Windows. Los PIDs, horarios y medidas pertenecen a cada sesión.</p>
$($pairs -join [Environment]::NewLine)
</html>
"@ | Set-Content -Encoding utf8 (Join-Path $comparison 'index.html')
