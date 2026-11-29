param([Parameter(Mandatory)][string]$Output)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$repo = Split-Path $PSScriptRoot -Parent
$destination = [IO.Path]::GetFullPath($Output)
[void](New-Item -ItemType Directory -Force $destination)
Push-Location $repo
try {
    python ./scripts/New-GuardianSbom.py --publish artifacts/win-x64 --assets src/Guardian.UI/obj/project.assets.json `
        --output (Join-Path $destination 'GuardianPCPro-win-x64.cdx.json') --nuget-signatures (Join-Path $destination 'nuget-firmas.txt')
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
    $installCode = $LASTEXITCODE
    $goCode = $null
    $sourceCode = $null
    if ($installCode -eq 0) {
        $scan = Join-Path $env:GOBIN 'govulncheck.exe'
        & $scan -mode=binary -json (Resolve-Path 'artifacts/win-x64/GuardianVaultEngine.exe').Path 1> (Join-Path $destination 'govulncheck-binary.jsonstream') 2> (Join-Path $destination 'govulncheck-binary-stderr.txt')
        $goCode = $LASTEXITCODE
        Push-Location 'tools/guardian-vault'
        try {
            & $scan -mode=source -json ./... 1> (Join-Path $destination 'govulncheck-source.jsonstream') 2> (Join-Path $destination 'govulncheck-source-stderr.txt')
            $sourceCode = $LASTEXITCODE
        }
        finally { Pop-Location }
    }
    [ordered]@{ commit=$env:GITHUB_SHA; nugetExitCode=$nugetCode; goInstallExitCode=$installCode; goExitCode=$goCode
        goSourceExitCode=$sourceCode; goFuente='https://vuln.go.dev'
        nota='Comprueba los errores y cuenta los objetos finding. El código 0 en modo JSON no descarta hallazgos.' } |
        ConvertTo-Json | Set-Content -Encoding UTF8 (Join-Path $destination 'estado.json')
}
finally { Pop-Location }
