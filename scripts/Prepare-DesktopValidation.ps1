$ErrorActionPreference = 'Stop'
$originalCommit = '4589c2a35b7e26126ca847e2f3df9857d5c5a9f3'
$runId = 46093548233
$artifactId = 15242199109
$artifactName = 'GuardianPCPro-win-x64'
$evidence = New-Item -Type Directory -Force (Join-Path $env:RUNNER_TEMP 'guardian-desktop-evidence')
$portableFolder = Join-Path $env:RUNNER_TEMP 'guardian-desktop-portable'
$download = Join-Path $env:RUNNER_TEMP 'guardian-original.zip'
$token = ConvertTo-SecureString $env:ARTIFACT_READ_TOKEN -AsPlainText -Force
$api = "$env:GITHUB_API_URL/repos/$env:GITHUB_REPOSITORY"
$metadata = Invoke-RestMethod -Uri "$api/actions/artifacts/$artifactId" -Authentication Bearer -Token $token
if ($metadata.expired -or $metadata.name -ne $artifactName -or
    $metadata.workflow_run.head_sha -ne $originalCommit -or $metadata.workflow_run.id -ne $runId) {
    throw 'El artefacto no corresponde al commit 4589c2a.'
}
Invoke-WebRequest -Uri "$api/actions/artifacts/$artifactId/zip" -Authentication Bearer -Token $token -OutFile $download -MaximumRetryCount 3 -RetryIntervalSec 5
$archiveHash = (Get-FileHash -LiteralPath $download -Algorithm SHA256).Hash.ToLowerInvariant()
if ($metadata.digest -ne "sha256:$archiveHash") { throw 'No coincide el SHA-256 del artefacto publicado.' }
$packages = Join-Path $env:RUNNER_TEMP 'guardian-original-packages'
Expand-Archive -LiteralPath $download -DestinationPath $packages
$zipName = 'GuardianPCPro-Portable-x64.zip'
$zipFile = Join-Path $packages $zipName
$pattern = '^([a-fA-F\d]{64})  ' + [regex]::Escape($zipName) + '$'
$line = @(Get-Content -LiteralPath (Join-Path $packages 'SHA256SUMS.txt') | Where-Object { $_ -match $pattern })
$zipHash = (Get-FileHash -LiteralPath $zipFile -Algorithm SHA256).Hash.ToLowerInvariant()
if ($line.Count -ne 1 -or $zipHash -ne [regex]::Match($line[0], $pattern).Groups[1].Value) {
    throw 'No coincide el SHA-256 del ZIP portable.'
}
Expand-Archive -LiteralPath $zipFile -DestinationPath $portableFolder
@{
    commitAplicacion = $originalCommit; ejecucionOriginal = $runId; artefactoOriginal = $artifactId
    zipPortable = $zipName; sha256Portable = $zipHash; sha256Artefacto = $archiveHash
    verificacion = 'SHA-256 del artefacto y del ZIP comprobados antes de ejecutar'
} | ConvertTo-Json | Set-Content -Encoding utf8 (Join-Path $evidence.FullName 'paquete-verificado.json')
Write-Output "SHA-256 portable comprobado: $zipHash"
