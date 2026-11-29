param([Parameter(Mandatory)][string]$Output)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$repo = Split-Path $PSScriptRoot -Parent
$destination = [IO.Path]::GetFullPath($Output)
[void](New-Item -ItemType Directory -Force $destination)
Push-Location $repo
try {
    python ./scripts/New-GuardianSbom.py --publish artifacts/win-x64 --assets src/Guardian.UI/obj/project.assets.json --output (Join-Path $destination 'GuardianPCPro-win-x64.cdx.json')
    if ($LASTEXITCODE) { throw 'No se pudo generar el SBOM.' }
    dotnet --info | Set-Content -Encoding UTF8 (Join-Path $destination 'dotnet-sdk.txt')
    Get-Content -LiteralPath 'artifacts/win-x64/GuardianPCPro.runtimeconfig.json' |
        Set-Content -Encoding UTF8 (Join-Path $destination 'runtimeconfig.json')
    $native = foreach ($name in 'coreclr.dll','PresentationFramework.dll','GuardianPCPro.exe','GuardianVaultEngine.exe') {
        $item = Get-Item -LiteralPath "artifacts/win-x64/$name"
        [ordered]@{ nombre=$name; versionProducto=$item.VersionInfo.ProductVersion; versionArchivo=$item.VersionInfo.FileVersion
            sha256=(Get-FileHash -LiteralPath $item.FullName).Hash.ToLowerInvariant() }
    }
    ConvertTo-Json -InputObject @($native) | Set-Content -Encoding UTF8 (Join-Path $destination 'binarios.json')
    Copy-Item -LiteralPath 'artifacts/SHA256SUMS.txt','artifacts/win-x64/VAULT-THIRD-PARTY-LICENSES.txt','artifacts/win-x64/THIRD_PARTY_LICENSES.txt' -Destination $destination

    $nugetOut = Join-Path $destination 'nuget.json'
    $nugetErrors = Join-Path $destination 'nuget-stderr.txt'
    dotnet package list --project Guardian.sln --vulnerable --include-transitive --format json --no-restore 1> $nugetOut 2> $nugetErrors
    $nugetCode = $LASTEXITCODE

    $env:GOBIN = Join-Path $env:RUNNER_TEMP 'guardian-go-audit'
    $env:GOTELEMETRY = 'off'
    go install golang.org/x/vuln/cmd/govulncheck@v1.10.0 2> (Join-Path $destination 'govulncheck-install.log')
    $goCode = $LASTEXITCODE
    if ($goCode -eq 0) {
        & (Join-Path $env:GOBIN 'govulncheck.exe') -mode=binary -json (Resolve-Path 'artifacts/win-x64/GuardianVaultEngine.exe').Path 1> (Join-Path $destination 'govulncheck-binary.jsonl') 2> (Join-Path $destination 'govulncheck-binary-stderr.txt')
        $goCode = $LASTEXITCODE
    }
    [ordered]@{ commit=$env:GITHUB_SHA; nugetExitCode=$nugetCode; goExitCode=$goCode
        goFuente='https://vuln.go.dev'; nota='Verifica archivos de errores y hallazgos antes de interpretar un código o informe vacío.' } |
        ConvertTo-Json | Set-Content -Encoding UTF8 (Join-Path $destination 'estado.json')
}
finally { Pop-Location }
