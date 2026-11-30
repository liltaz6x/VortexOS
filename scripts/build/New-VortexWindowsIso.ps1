[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$WindowsIso,
    [Parameter(Mandatory)][string]$VortexSetup,
    [Parameter(Mandatory)][string]$DesktopRuntimeInstaller,
    [Parameter(Mandatory)][ValidateSet('x64','arm64')][string]$Architecture,
    [Parameter(Mandatory)][string]$Oscdimg,
    [Parameter(Mandatory)][string]$OutputIso
)

$ErrorActionPreference = 'Stop'
$WindowsIso = [IO.Path]::GetFullPath($WindowsIso)
$VortexSetup = [IO.Path]::GetFullPath($VortexSetup)
$DesktopRuntimeInstaller = [IO.Path]::GetFullPath($DesktopRuntimeInstaller)
$Oscdimg = [IO.Path]::GetFullPath($Oscdimg)
$OutputIso = [IO.Path]::GetFullPath($OutputIso)

foreach ($file in @(
    @{ Path = $WindowsIso; Name = 'Windows ISO' },
    @{ Path = $VortexSetup; Name = 'VORTEX installer' },
    @{ Path = $DesktopRuntimeInstaller; Name = '.NET Desktop Runtime installer' },
    @{ Path = $Oscdimg; Name = 'Windows ADK oscdimg.exe' }
)) {
    if (!(Test-Path -LiteralPath $file.Path -PathType Leaf)) {
        throw "$($file.Name) was not found: $($file.Path)"
    }
}
$expectedSetupName = if ($Architecture -eq 'x64') { 'VortexOS-Setup.exe' } else { 'VortexOS-Setup-arm64.exe' }
if (![string]::Equals([IO.Path]::GetFileName($VortexSetup), $expectedSetupName, [StringComparison]::OrdinalIgnoreCase)) {
    throw "Select the $Architecture package installer named $expectedSetupName."
}
if ([IO.Path]::GetExtension($WindowsIso) -ine '.iso' -or [IO.Path]::GetExtension($OutputIso) -ine '.iso') {
    throw 'The Windows source and output must both be ISO files.'
}
if ([string]::Equals($WindowsIso, $OutputIso, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'The output ISO must not overwrite the source Windows media.'
}
if (Test-Path -LiteralPath $OutputIso) {
    throw "Output already exists; choose a new path: $OutputIso"
}
$expectedRuntimeName = "windowsdesktop-runtime-10.\d+\.\d+-win-$Architecture\.exe"
$runtimeSignature = Get-AuthenticodeSignature -FilePath $DesktopRuntimeInstaller
if ($runtimeSignature.Status -ne [System.Management.Automation.SignatureStatus]::Valid -or
    $runtimeSignature.SignerCertificate.Subject -notmatch 'Microsoft Corporation' -or
    [IO.Path]::GetFileName($DesktopRuntimeInstaller) -notmatch "(?i)^$expectedRuntimeName$") {
    throw "Provide a validly signed Microsoft .NET Desktop Runtime installer for $Architecture."
}
[IO.Directory]::CreateDirectory((Split-Path -Parent $OutputIso)) | Out-Null

$mounted = $null
$stage = Join-Path ([IO.Path]::GetTempPath()) "VortexIso-$([Guid]::NewGuid().ToString('N'))"
try {
    $existingImage = Get-DiskImage -ImagePath $WindowsIso -ErrorAction SilentlyContinue
    if ($existingImage -and $existingImage.Attached) {
        throw 'The source ISO is already mounted. Eject it before building so VORTEX does not disturb an existing mount.'
    }

    $mounted = Mount-DiskImage -ImagePath $WindowsIso -PassThru
    $volume = $mounted | Get-Volume | Where-Object DriveLetter | Select-Object -First 1
    if (!$volume) { throw 'Windows could not assign a drive letter to the source ISO.' }
    $media = "$($volume.DriveLetter):\"
    $image = @('install.wim','install.esd') |
        ForEach-Object { Join-Path $media "sources\$_" } |
        Where-Object { Test-Path -LiteralPath $_ -PathType Leaf } |
        Select-Object -First 1
    if (!$image) { throw 'The source ISO has no sources\install.wim or sources\install.esd image.' }

    $dism = Join-Path $env:WINDIR 'System32\dism.exe'
    $imageInfo = & $dism /English /Get-WimInfo "/WimFile:$image" /Index:1 2>&1
    if ($LASTEXITCODE -ne 0) { throw "DISM could not read the Windows image: $($imageInfo -join ' ')" }
    $architectureLine = $imageInfo | Where-Object { $_ -match '^\s*Architecture\s*:' } | Select-Object -First 1
    $expectedImageArchitecture = if ($Architecture -eq 'x64') { 'x64' } else { 'arm64' }
    if (!$architectureLine -or $architectureLine -notmatch ":\s*$expectedImageArchitecture\s*$") {
        throw "The Windows image architecture does not match the requested $Architecture installer."
    }

    $uefiBoot = Join-Path $media 'efi\microsoft\boot\efisys.bin'
    if (!(Test-Path -LiteralPath $uefiBoot -PathType Leaf)) {
        throw 'The source media is missing the standard UEFI boot image required by oscdimg.'
    }
    if ($Architecture -eq 'x64') {
        $biosBoot = Join-Path $media 'boot\etfsboot.com'
        if (!(Test-Path -LiteralPath $biosBoot -PathType Leaf)) {
            throw 'The x64 source media is missing its BIOS boot image.'
        }
    }
    if (Test-Path -LiteralPath (Join-Path $media 'Autounattend.xml')) {
        throw 'The source ISO already contains Autounattend.xml. Use unmodified official media to avoid changing its setup instructions.'
    }
    if (Test-Path -LiteralPath (Join-Path $media 'sources\$OEM$')) {
        throw 'The source ISO already contains an OEM payload. Use unmodified official media so VORTEX does not overwrite existing setup files.'
    }

    [IO.Directory]::CreateDirectory($stage) | Out-Null
    Copy-Item -Path (Join-Path $media '*') -Destination $stage -Recurse -Force
    $oem = Join-Path $stage 'sources\$OEM$\$1\VortexOS'
    [IO.Directory]::CreateDirectory($oem) | Out-Null
    Copy-Item -LiteralPath $VortexSetup -Destination (Join-Path $oem 'VortexOS-Setup.exe')
    Copy-Item -LiteralPath $DesktopRuntimeInstaller -Destination (Join-Path $oem 'dotnet-desktop-runtime.exe')
    $setupScripts = Join-Path $stage 'sources\$OEM$\$$\Setup\Scripts'
    [IO.Directory]::CreateDirectory($setupScripts) | Out-Null
    $setupComplete = @'
@echo off
setlocal
"%SystemDrive%\VortexOS\dotnet-desktop-runtime.exe" /install /quiet /norestart
if errorlevel 1 echo .NET Desktop Runtime installation failed. Run the signed VORTEX installer after installing the matching runtime. > "%ProgramData%\VortexOS-runtime-install-failed.txt"
exit /b 0
'@
    [IO.File]::WriteAllText((Join-Path $setupScripts 'SetupComplete.cmd'), $setupComplete, [Text.Encoding]::ASCII)

    $processorArchitecture = if ($Architecture -eq 'x64') { 'amd64' } else { 'arm64' }
    $answerFile = @"
<?xml version="1.0" encoding="utf-8"?>
<unattend xmlns="urn:schemas-microsoft-com:unattend" xmlns:wcm="http://schemas.microsoft.com/WMIConfig/2002/State">
  <settings pass="oobeSystem">
    <component name="Microsoft-Windows-Shell-Setup" processorArchitecture="$processorArchitecture" publicKeyToken="31bf3856ad364e35" language="neutral" versionScope="nonSxS">
      <FirstLogonCommands>
        <SynchronousCommand wcm:action="add">
          <Order>1</Order>
          <Description>Open VORTEX Setup</Description>
          <CommandLine>%SystemDrive%\VortexOS\VortexOS-Setup.exe</CommandLine>
        </SynchronousCommand>
      </FirstLogonCommands>
    </component>
  </settings>
</unattend>
"@
    [IO.File]::WriteAllText((Join-Path $stage 'Autounattend.xml'), $answerFile, [Text.Encoding]::UTF8)

    $label = if ($Architecture -eq 'x64') { 'VORTEX_X64' } else { 'VORTEX_ARM64' }
    $bootData = if ($Architecture -eq 'x64') {
        "-bootdata:2#p0,e,b$biosBoot#pEF,e,b$uefiBoot"
    } else {
        "-bootdata:1#pEF,e,b$uefiBoot"
    }
    & $Oscdimg -m -o -u2 -udfver102 $bootData "-l$label" $stage $OutputIso
    if ($LASTEXITCODE -ne 0) { throw "oscdimg failed with exit code $LASTEXITCODE." }
    if (!(Test-Path -LiteralPath $OutputIso -PathType Leaf)) { throw 'oscdimg reported success but did not create the output ISO.' }

    Write-Host "Created interactive $Architecture Windows media with the .NET runtime and VORTEX first-logon setup: $OutputIso"
} catch {
    if (Test-Path -LiteralPath $OutputIso -PathType Leaf) { Remove-Item -LiteralPath $OutputIso -Force }
    throw
} finally {
    if (Test-Path -LiteralPath $stage -PathType Container) {
        Remove-Item -LiteralPath $stage -Recurse -Force
    }
    if ($mounted) {
        Dismount-DiskImage -ImagePath $WindowsIso -ErrorAction Stop | Out-Null
    }
}
