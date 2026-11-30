$ErrorActionPreference = 'Stop'
# Run from the first signed-in user's session, never from SYSTEM's desktop.
$logRoot = Join-Path $env:LOCALAPPDATA 'VortexOS\Deployment'
[IO.Directory]::CreateDirectory($logRoot) | Out-Null
Start-Transcript -Path (Join-Path $logRoot 'first-logon.log') -Append
try {
    $runtime = Join-Path $PSScriptRoot 'dotnet-desktop-runtime.exe'
    $process = Start-Process -FilePath $runtime -ArgumentList '/install','/quiet','/norestart' -Verb RunAs -WindowStyle Hidden -Wait -PassThru
    if ($process.ExitCode -notin 0,1638,3010) { throw "Runtime installation failed ($($process.ExitCode))." }
    $restartRequired = $process.ExitCode -eq 3010
    $installer = Join-Path $PSScriptRoot 'VortexOS-Setup.exe'
    $process = Start-Process -FilePath $installer -ArgumentList '/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART' -WindowStyle Hidden -Wait -PassThru
    if ($process.ExitCode -ne 0) { throw "VORTEX installation failed ($($process.ExitCode))." }
    $application = Join-Path $env:LOCALAPPDATA 'Programs\VortexOS\Vortex.Setup.exe'
    if (!(Test-Path -LiteralPath $application -PathType Leaf)) { throw 'VORTEX Setup was not installed in the current account.' }
    Start-Process -FilePath $application -ArgumentList '--first-logon'
    if ($restartRequired) { Write-Host 'Restart Windows after finishing VORTEX configuration.' }
} catch {
    Write-Host "VORTEX deployment stopped: $_"
    Write-Host 'Retry by right-clicking C:\VortexOS\FirstLogon.ps1 and selecting Run with PowerShell.'
    Read-Host 'Press Enter to close'
    exit 1
} finally { Stop-Transcript }
