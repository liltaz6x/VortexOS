[CmdletBinding()]
param(
    [ValidateSet('Debug','Release')][string]$Configuration = 'Release',
    [string]$Dotnet = 'dotnet',
    [string]$CaptureDirectory = ''
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
if ($CaptureDirectory) {
    $CaptureDirectory = [IO.Path]::GetFullPath($CaptureDirectory)
    [IO.Directory]::CreateDirectory($CaptureDirectory) | Out-Null
}
foreach ($item in 'ControlCentre','Setup') {
    $application = Join-Path $root "src/Vortex.$item/bin/$Configuration/net10.0-windows/Vortex.$item.dll"
    $arguments = @($application, '--smoke-test')
    if ($CaptureDirectory) {
        $arguments += Join-Path $CaptureDirectory "Vortex-$item.png"
        if ($item -eq 'ControlCentre') { $arguments += '--capture-optimisation' }
    }
    & $Dotnet @arguments
    if ($LASTEXITCODE -ne 0) { throw "VORTEX $item startup failed ($LASTEXITCODE)." }
    Write-Host "VORTEX $item startup passed."
}
