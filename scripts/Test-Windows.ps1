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
    dotnet test Guardian.sln --configuration Release --no-restore --no-build --logger trx --results-directory TestResults
    if ($LASTEXITCODE) { throw 'Fallaron las pruebas.' }
} finally {
    Pop-Location
}
