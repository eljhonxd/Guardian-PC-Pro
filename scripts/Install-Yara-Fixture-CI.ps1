[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
if (-not $IsWindows -or -not $env:GITHUB_ENV -or -not $env:RUNNER_TEMP) {
    throw 'Esta prueba requiere un runner Windows de GitHub Actions.'
}
$uri = 'https://github.com/VirusTotal/yara/releases/download/v4.6.0/yara-4.6.0-2443-win64.zip'
$hash = '5e7124f173ed442458429ac0f79a4db2c024cc183c595737d477a7575d81e6dc'
$archive = Join-Path $env:RUNNER_TEMP 'guardian-yara-fixture.zip'
$folder = Join-Path $env:RUNNER_TEMP 'guardian-yara-fixture'
Invoke-WebRequest -Uri $uri -OutFile $archive
if ((Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash -ne $hash) {
    throw 'El SHA-256 del archivo oficial de YARA no coincide.'
}
Expand-Archive -LiteralPath $archive -DestinationPath $folder
$engine = @(Get-ChildItem -LiteralPath $folder -Recurse -File | Where-Object Name -In 'yara64.exe','yara.exe')
if ($engine.Count -ne 1) { throw 'No se encontró un único ejecutable YARA en el archivo oficial.' }
"GUARDIAN_YARA_FIXTURE=$($engine[0].FullName)" | Out-File -FilePath $env:GITHUB_ENV -Encoding utf8 -Append
"GUARDIAN_YARA_SHA256=$((Get-FileHash -LiteralPath $engine[0].FullName -Algorithm SHA256).Hash)" |
    Out-File -FilePath $env:GITHUB_ENV -Encoding utf8 -Append
