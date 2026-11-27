[CmdletBinding(SupportsShouldProcess)]
param(
    [Parameter(Mandatory)][string]$InstallerPath,
    [Parameter(Mandatory)][ValidatePattern('^[0-9a-fA-F]{64}$')][string]$ExpectedSha256,
    [switch]$Install
)
$ErrorActionPreference = 'Stop'
if (-not $IsWindows -and $PSVersionTable.PSEdition -eq 'Core') { throw 'Ejecuta este script en Windows.' }

$installer = Get-Item -LiteralPath $InstallerPath
if ($installer -isnot [IO.FileInfo] -or $installer.Name -ne 'GuardianPCPro-Setup-x64.exe') {
    throw 'Selecciona el instalador local GuardianPCPro-Setup-x64.exe.'
}
$root = [IO.Path]::GetPathRoot($installer.FullName)
if ($root -notmatch '^[A-Za-z]:\\$' -or ([IO.DriveInfo]::new($root)).DriveType -notin 'Fixed','Removable') {
    throw 'Selecciona un instalador en una unidad local.'
}
$current = $installer
while ($current) {
    if (($current.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
        throw 'La ruta del instalador contiene un enlace o una redirección.'
    }
    $current = if ($current -is [IO.FileInfo]) { $current.Directory } else { $current.Parent }
}

$stream = [IO.File]::Open($installer.FullName, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
try {
    $actual = (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash
    if ($actual -ne $ExpectedSha256) { throw 'El SHA-256 no coincide. Conserva la instalación actual.' }
    Write-Output "SHA-256 verificado: $actual"
    if (-not $Install) { return }
    if (Get-Process -Name GuardianPCPro -ErrorAction SilentlyContinue) {
        throw 'Cierra Guardian PC Pro desde la bandeja antes de actualizar.'
    }
    if ($PSCmdlet.ShouldProcess('Instalación actual de Guardian PC Pro', 'Abrir el instalador local verificado')) {
        $process = Start-Process -FilePath $installer.FullName -PassThru -Wait
        try {
            if ($process.ExitCode -ne 0) { throw "El instalador terminó con código $($process.ExitCode)." }
        } finally {
            $process.Dispose()
        }
    }
} finally {
    $stream.Dispose()
}
