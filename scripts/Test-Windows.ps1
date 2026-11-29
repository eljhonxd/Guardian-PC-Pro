[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
if (-not $IsWindows -and $PSVersionTable.PSEdition -eq 'Core') { throw 'Ejecuta este script en Windows.' }
$root = Split-Path $PSScriptRoot -Parent
Push-Location $root
try {
    dotnet restore Guardian.sln
    if ($LASTEXITCODE) { throw 'Falló la restauración.' }
    dotnet build Guardian.sln --configuration Release --no-restore
    if ($LASTEXITCODE) { throw 'Falló la compilación.' }
    if (Test-Path -LiteralPath 'tools/guardian-vault/go.mod') {
        $engine = Join-Path $root 'artifacts/vault-engine-tests'
        & ./scripts/Build-VaultEngine.ps1 -Output $engine -Test
        $env:GUARDIAN_VAULT_ENGINE = Join-Path $engine 'GuardianVaultEngine.exe'
    }
    dotnet test Guardian.sln --configuration Release --no-restore --no-build --logger trx --results-directory TestResults
    if ($LASTEXITCODE) { throw 'Fallaron las pruebas.' }
} finally {
    Pop-Location
}
