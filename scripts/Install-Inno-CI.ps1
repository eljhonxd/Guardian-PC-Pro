[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
if (-not $IsWindows -or -not $env:GITHUB_PATH -or -not $env:RUNNER_TEMP) {
    throw 'Este script requiere un runner Windows de GitHub Actions.'
}
$uri = 'https://github.com/jrsoftware/issrc/releases/download/is-6_7_0/innosetup-6.7.0.exe'
$expected = 'f45c7d68d1e660cf13877ec36738a5179ce72a33414f9959d35e99b68c52a697'
$installer = Join-Path $env:RUNNER_TEMP 'innosetup-6.7.0.exe'
$directory = Join-Path $env:RUNNER_TEMP 'guardian-inno'
Invoke-WebRequest -Uri $uri -OutFile $installer
if ((Get-FileHash -LiteralPath $installer -Algorithm SHA256).Hash -ne $expected) {
    throw 'El SHA-256 de Inno Setup 6.7.0 no coincide con el valor fijado.'
}
$process = Start-Process -FilePath $installer -Wait -PassThru -ArgumentList @(
    '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/SP-', ('/DIR="{0}"' -f $directory)
)
if ($process.ExitCode -ne 0 -or -not (Test-Path -LiteralPath (Join-Path $directory 'ISCC.exe'))) {
    throw "Inno Setup no se instaló correctamente (código $($process.ExitCode))."
}
Add-Content -LiteralPath $env:GITHUB_PATH -Value $directory -Encoding utf8
