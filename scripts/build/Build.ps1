[CmdletBinding()]
param(
    [string]$Dotnet = 'dotnet',
    [ValidateSet('Debug','Release')][string]$Configuration = 'Release',
    [switch]$SkipTests
)

$ErrorActionPreference = 'Stop'
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
Push-Location $root
try {
    & $Dotnet restore VortexOS.slnx --configfile NuGet.Config
    if ($LASTEXITCODE -ne 0) { throw "Restore failed ($LASTEXITCODE)." }
    & $Dotnet build VortexOS.slnx -c $Configuration --no-restore --nologo
    if ($LASTEXITCODE -ne 0) { throw "Build failed ($LASTEXITCODE)." }
    if (!$SkipTests) {
        & $Dotnet test VortexOS.slnx -c $Configuration --no-build --no-restore --nologo
        if ($LASTEXITCODE -ne 0) { throw "xUnit checks failed ($LASTEXITCODE)." }
        Import-Module Pester -MinimumVersion 5.7.1 -ErrorAction Stop
        [IO.Directory]::CreateDirectory((Join-Path $root 'TestResults')) | Out-Null
        $pester = New-PesterConfiguration
        $pester.Run.Path = 'tests/PowerShell'
        $pester.Run.PassThru = $true
        $pester.TestResult.Enabled = $true
        $pester.TestResult.OutputPath = Join-Path $root 'TestResults/Pester.xml'
        $result = Invoke-Pester -Configuration $pester
        if ($result.TotalCount -eq 0 -or $result.FailedCount -gt 0) { throw 'Pester checks did not pass.' }
    }
} finally { Pop-Location }
