[CmdletBinding()]
param([Parameter(Mandatory)][string]$Output, [switch]$Test)
$ErrorActionPreference = 'Stop'
$Output = [IO.Path]::GetFullPath($Output)
$root = Split-Path $PSScriptRoot -Parent
if (-not (Get-Command go -ErrorAction SilentlyContinue)) {
    throw 'Instala el SDK Go indicado en docs/VAULT.md para compilar el motor local.'
}
[void](New-Item -ItemType Directory -Path $Output -Force)
Push-Location (Join-Path $root 'tools/guardian-vault')
try {
    go mod download
    if ($LASTEXITCODE) { throw 'Falló la descarga verificada de dependencias Go.' }
    go mod verify
    if ($LASTEXITCODE) { throw 'Falló la verificación de módulos del motor local.' }
    if ($Test) {
        go test -mod=readonly ./...
        if ($LASTEXITCODE) { throw 'Fallaron las pruebas del motor local.' }
    }
    $env:CGO_ENABLED = '0'
    go build -mod=readonly -trimpath -o (Join-Path $Output 'GuardianVaultEngine.exe') .
    if ($LASTEXITCODE) { throw 'Falló la compilación del motor de Guardian Vault.' }
    $disclosure = Join-Path $Output 'VAULT-THIRD-PARTY-LICENSES.txt'
    'Guardian Vault · licencias del motor local' | Set-Content -Encoding utf8 $disclosure
    $modules = @(go list -mod=readonly -deps -f '{{with .Module}}{{if not .Main}}{{.Path}}|{{.Version}}|{{.Dir}}{{end}}{{end}}' . | Where-Object { $_ } | Sort-Object -Unique)
    if ($LASTEXITCODE) { throw 'No se pudieron enumerar las dependencias del motor.' }
    foreach ($line in $modules) {
        $name, $version, $path = $line.Split('|', 3)
        $license = Join-Path $path 'LICENSE'
        Add-Content -Encoding utf8 $disclosure "`n$name $version`n"
        Get-Content -Raw -LiteralPath $license | Add-Content -Encoding utf8 $disclosure
    }
    $goRoot = (go env GOROOT).Trim()
    Add-Content -Encoding utf8 $disclosure "`nGo`n"
    Get-Content -Raw -LiteralPath (Join-Path $goRoot 'LICENSE') | Add-Content -Encoding utf8 $disclosure
}
finally { Pop-Location }
