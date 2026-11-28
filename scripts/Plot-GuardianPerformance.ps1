param([Parameter(Mandatory)][string]$Directory)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$file = Join-Path $Directory 'rendimiento.csv'
if (-not (Test-Path -LiteralPath $file)) { return }
$rows = @(Import-Csv -LiteralPath $file)
if ($rows.Count -lt 2) { return }
$culture = [Globalization.CultureInfo]::InvariantCulture
function Read-Number([string]$Value) { [double]::Parse($Value, $culture) }
$bitmap = [Drawing.Bitmap]::new(1040, 630)
$graphics = [Drawing.Graphics]::FromImage($bitmap)
$font = [Drawing.Font]::new('Segoe UI', 10)
$titleFont = [Drawing.Font]::new('Segoe UI', 17, [Drawing.FontStyle]::Bold)
$border = [Drawing.Pen]::new([Drawing.Color]::LightSlateGray)
$ramPen = [Drawing.Pen]::new([Drawing.Color]::RoyalBlue, 2)
$privatePen = [Drawing.Pen]::new([Drawing.Color]::DarkGreen, 2)
$cpuPen = [Drawing.Pen]::new([Drawing.Color]::DarkOrange, 2)
try {
    $graphics.Clear([Drawing.Color]::White)
    $graphics.SmoothingMode = [Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $graphics.DrawString('Guardian PC Pro', $titleFont, [Drawing.Brushes]::Black, 45, 21)
    $seconds = Read-Number $rows[-1].segundos
    $xOrigin = 92
    $xLength = 880
    $plotHeight = 184
    function Draw-Plot([int]$Top, [string]$Label, [double]$Max, [object[]]$Series) {
        $graphics.DrawString($Label, $font, [Drawing.Brushes]::Black, $xOrigin, ($Top - 30))
        for ($i = 0; $i -le 4; $i++) {
            $y = $Top + $plotHeight * (1 - $i / 4)
            $graphics.DrawLine($border, $xOrigin, [int]$y, ($xOrigin + $xLength), [int]$y)
            $graphics.DrawString(($i * $Max / 4).ToString('0.##', $culture), $font, [Drawing.Brushes]::Black, 22, [single]($y - 9))
            $x = $xOrigin + $xLength * $i / 4
            $graphics.DrawString(($i * $seconds / 240).ToString('0.##', $culture), $font, [Drawing.Brushes]::Black, [single]$x, [single]($Top + $plotHeight + 8))
        }
        foreach ($item in $Series) {
            $points = [Collections.Generic.List[Drawing.PointF]]::new()
            foreach ($row in $rows) {
                $value = $row.($item.Column)
                if ([string]::IsNullOrWhiteSpace($value)) { continue }
                $x = $xOrigin + $xLength * (Read-Number $row.segundos) / $seconds
                $y = $Top + $plotHeight * (1 - (Read-Number $value) / $Max)
                $points.Add([Drawing.PointF]::new([single]$x, [single]$y))
            }
            if ($points.Count -gt 1) { $graphics.DrawLines($item.Pen, $points.ToArray()) }
        }
    }
    $ram = 1
    $cpu = 1
    foreach ($row in $rows) {
        $ram = [Math]::Max($ram, [Math]::Max((Read-Number $row.ramMiB),(Read-Number $row.privadaMiB)))
        if ($row.cpuPctEquipo) { $cpu = [Math]::Max($cpu, (Read-Number $row.cpuPctEquipo)) }
    }
    Draw-Plot 100 'Memoria en MiB (RAM azul, privada verde)' ([Math]::Ceiling($ram / 25) * 25) @(
        @{Column='ramMiB';Pen=$ramPen}, @{Column='privadaMiB';Pen=$privatePen})
    Draw-Plot 373 'CPU del proceso (% del equipo)' ([Math]::Ceiling($cpu)) @(@{Column='cpuPctEquipo';Pen=$cpuPen})
    $graphics.DrawString('Tiempo transcurrido (min)', $font, [Drawing.Brushes]::Black, 430, 601)
    $bitmap.Save((Join-Path $Directory 'consumo-ram-cpu.png'), [Drawing.Imaging.ImageFormat]::Png)
}
finally {
    foreach ($resource in @($cpuPen,$privatePen,$ramPen,$border,$titleFont,$font,$graphics,$bitmap)) { $resource.Dispose() }
}
