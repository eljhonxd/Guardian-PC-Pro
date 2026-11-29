[CmdletBinding()]
param(
    [switch]$Installer
)
$ErrorActionPreference = 'Stop'
if (-not $IsWindows -and $PSVersionTable.PSEdition -eq 'Core') { throw 'Ejecuta este script en Windows.' }
$root = Split-Path $PSScriptRoot -Parent
Push-Location $root
try {
    $artifactRoot = Join-Path $root 'artifacts'
    $publish = Join-Path $artifactRoot 'win-x64'
    New-Item -ItemType Directory -Force $artifactRoot | Out-Null
    if (Test-Path $publish) { Remove-Item -LiteralPath $publish -Recurse -Force }
    $zip = Join-Path $artifactRoot 'GuardianPCPro-Portable-x64.zip'
    $setup = Join-Path $artifactRoot 'GuardianPCPro-Setup-x64.exe'
    foreach ($old in @($zip, $setup, (Join-Path $artifactRoot 'SHA256SUMS.txt'))) {
        if (Test-Path -LiteralPath $old) { Remove-Item -LiteralPath $old -Force }
    }

    dotnet publish src/Guardian.UI/Guardian.UI.csproj -c Release -r win-x64 --self-contained true -o $publish
    if ($LASTEXITCODE) { throw 'Falló la publicación para win-x64.' }
    if (Test-Path -LiteralPath 'tools/guardian-vault/go.mod') {
        & ./scripts/Build-VaultEngine.ps1 -Output $publish
        Copy-Item -LiteralPath 'docs/VAULT.md' -Destination $publish
    }
    Copy-Item -LiteralPath 'docs/THIRD_PARTY_LICENSES.txt','docs/WINDOWS_DESKTOP_GUIDE.html' -Destination $publish
    Compress-Archive -Path (Join-Path $publish '*') -DestinationPath $zip
    $deliverables = @($zip)
    if ($Installer) {
        $compiler = (Get-Command ISCC.exe -ErrorAction SilentlyContinue).Source
        if (-not $compiler) {
            $default = Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6/ISCC.exe'
            if (Test-Path -LiteralPath $default) { $compiler = $default }
        }
        if ($compiler) {
            & $compiler (Join-Path $root 'installer/GuardianPCPro.iss')
            if ($LASTEXITCODE -or -not (Test-Path -LiteralPath $setup)) { throw 'Falló la compilación del instalador.' }
            $deliverables += $setup
        } else {
            throw 'ISCC.exe no está disponible. Instala Inno Setup 6.4 o posterior desde jrsoftware.org.'
        }
    }
    $deliverables | ForEach-Object {
        $hash = Get-FileHash -LiteralPath $_ -Algorithm SHA256
        '{0}  {1}' -f $hash.Hash.ToLowerInvariant(), (Split-Path $_ -Leaf)
    } | Set-Content -LiteralPath (Join-Path $artifactRoot 'SHA256SUMS.txt') -Encoding ascii
} finally {
    Pop-Location
}
