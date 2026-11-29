param([Parameter(Mandatory)][string]$Base, [Parameter(Mandatory)][string]$Candidate,
    [Parameter(Mandatory)][string]$Output)
$ErrorActionPreference = 'Stop'
function Find-UniqueFile($Root, $Name) {
    $items = @(Get-ChildItem -LiteralPath $Root -Recurse -File -Filter $Name)
    if ($items.Count -ne 1) { throw "Se esperaba un archivo $Name en $Root." }
    $items[0].FullName
}
$baseRows = Import-Csv -LiteralPath (Find-UniqueFile $Base 'consumo-por-escenario.csv')
$candidateRows = Import-Csv -LiteralPath (Find-UniqueFile $Candidate 'consumo-por-escenario.csv')
$baseVersion = Get-Content (Find-UniqueFile $Base 'paquete-corregido.json') -Raw | ConvertFrom-Json
$candidateVersion = Get-Content (Find-UniqueFile $Candidate 'paquete-corregido.json') -Raw | ConvertFrom-Json
if ($baseVersion.commitAplicacion -ne '12f1f4972611c761e87aaedead3ed6ee4d3ae4f7' -or
    $candidateVersion.commitAplicacion -ne $env:GITHUB_SHA) {
    throw 'Los paquetes no corresponden con la base y el candidato esperados.'
}
$scenarios = 'optimizer-abierto', 'optimizer-cerrado', 'minimizada', 'analisis-repetidos'
$metricCaption = [ordered]@{
    ramMediaMiB='RAM media · MiB'; ramPicoMiB='Pico de RAM · MiB'
    privadaMediaMiB='Memoria privada media · MiB'; cpuMediaPonderadaPct='CPU media · % del equipo'
}
$culture = [Globalization.CultureInfo]::InvariantCulture
$rows = foreach ($scenario in $scenarios) {
    $old = @($baseRows | Where-Object escenario -eq $scenario)
    $new = @($candidateRows | Where-Object escenario -eq $scenario)
    if ($old.Count -ne 1 -or $new.Count -ne 1) { throw "Falta el escenario $scenario." }
    foreach ($metric in $metricCaption.Keys) {
        $a = [double]::Parse($old[0].$metric, $culture)
        $b = [double]::Parse($new[0].$metric, $culture)
        [pscustomobject]@{ escenario=$scenario; metrica=$metric; base=$a; fase2=$b; diferencia=[Math]::Round($b-$a,3) }
    }
}
[void](New-Item -ItemType Directory -Path $Output -Force)
$rows | Export-Csv -Encoding utf8 -NoTypeInformation (Join-Path $Output 'comparacion.csv')
foreach ($source in @(@{Path=$Base; Prefix='base'}, @{Path=$Candidate; Prefix='fase2'})) {
    foreach ($file in 'entorno.json','rendimiento.csv','consumo-por-escenario.csv','consumo-ram-cpu.png','paquete-corregido.json','inicio-y-cierre.json','errores.json') {
        Copy-Item -LiteralPath (Find-UniqueFile $source.Path $file) -Destination (Join-Path $Output "$($source.Prefix)-$file")
    }
}
$panels = foreach ($metric in $metricCaption.Keys) {
    $series = @($rows | Where-Object metrica -eq $metric)
    $maximum = ($series | ForEach-Object { [Math]::Max($_.base,$_.fase2) } | Measure-Object -Maximum).Maximum
    if ($maximum -le 0) { $maximum = 1 }
    $bars = foreach ($item in $series) {
        $old = (100 * $item.base / $maximum).ToString('0.##', $culture)
        $new = (100 * $item.fase2 / $maximum).ToString('0.##', $culture)
        "<div class='group'><strong>$($item.escenario)</strong><div><meter class='base' value='$old' min='0' max='100'></meter> Base $($item.base)</div><div><meter class='new' value='$new' min='0' max='100'></meter> Fase 2 $($item.fase2)</div></div>"
    }
    "<section><h2>$($metricCaption[$metric])</h2>$($bars -join [Environment]::NewLine)</section>"
}
@"
<!doctype html>
<html lang="es"><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
<title>Comparación de rendimiento de Guardian Optimizer</title>
<style>
body{font:16px system-ui,sans-serif;background:#f3f6fb;color:#192945;max-width:1160px;margin:2rem auto;padding:0 1rem}
main{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(340px,100%),1fr));gap:1rem}
section{background:white;padding:1.1rem 1.3rem;border-radius:12px;border:1px solid #cad6ea}
h2{margin-top:0}meter{width:67%;height:1rem;margin:.15rem 0;color:#234989;vertical-align:middle}.group{margin:.7rem 0}
.base::-webkit-meter-optimum-value{background:#234989}.new::-webkit-meter-optimum-value{background:#2b8066}
</style>
<h1>Guardian Optimizer · Comparación de rendimiento</h1>
<p>Base $($baseVersion.commitAplicacion). Fase 2 $($candidateVersion.commitAplicacion).</p>
<p>Dos sesiones de 20 minutos en máquinas virtuales independientes. Los archivos sintéticos y las cuatro fases son equivalentes. La base inició el análisis con el selector nativo y la fase 2 usó el campo de ruta. La variabilidad del entorno y una sola serie por versión impiden atribuir diferencias al código. Los CSV y las curvas temporales están en este paquete.</p>
<main>$($panels -join [Environment]::NewLine)</main></html>
"@ | Set-Content -Encoding utf8 (Join-Path $Output 'comparacion.html')
