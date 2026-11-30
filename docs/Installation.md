# Installation

For a disposable Windows guest, follow the [virtual machine walkthrough](VirtualMachine.md).

New packages include the .NET runtime. Run `VortexOS-Setup.exe` on x64 or `VortexOS-Setup-arm64.exe` on ARM64. Select Gaming, Developer, or Hybrid and review the configuration before applying it. Existing-installation mode leaves installed applications, personal files, and drivers in place during supported playbook operations.

Clean installation starts with the backup wizard. Save a verified backup and export the VORTEX configuration to storage that will remain accessible after reinstalling. Keep your BitLocker recovery key in a separate secure place. Obtain [official Windows installation media](https://www.microsoft.com/software-download/windows11) and follow [Microsoft's installation media instructions](https://support.microsoft.com/windows/create-installation-media-for-windows-99a58364-8c02-206f-aa6f-40c3b507420d). Use your device manufacturer's boot menu to start Windows Setup. Make all target-drive choices in Windows Setup.

After Windows is installed, install device drivers and Windows updates, run the official VORTEX Setup package, open the saved configuration, review its selections for the new machine, and apply compatible choices. Keep the external backup until health verification and file recovery are complete.

## Optional custom Windows ISO

The ISO builder adds the matching VORTEX installer and Microsoft-signed .NET Desktop Runtime to user-provided official Windows media. It does not redistribute Windows, add OEM drivers, select an edition, create accounts, or configure disk partitions. Windows Setup remains interactive; the VORTEX installer opens for the first user after Windows setup. A clean Windows installation can still erase data if you choose to format or replace a drive.

Install the Windows ADK Deployment Tools to obtain `oscdimg.exe`. Download an official Windows ISO and the matching .NET 10 Desktop Runtime installer for the same architecture. Build the matching VORTEX installer with `scripts/build/Package.ps1 -Architecture x64` or `-Architecture arm64`, then run:

```powershell
pwsh -File scripts/build/New-VortexWindowsIso.ps1 `
  -WindowsIso C:\Media\Windows-arm64.iso `
  -VortexSetup C:\VORTEX\VortexOS-Setup-arm64.exe `
  -DesktopRuntimeInstaller C:\Media\windowsdesktop-runtime-10.0.x-win-arm64.exe `
  -Architecture arm64 `
  -Oscdimg "C:\Program Files (x86)\Windows Kits\10\Assessment and Deployment Kit\Deployment Tools\amd64\Oscdimg\oscdimg.exe" `
  -OutputIso C:\Media\VORTEX-Windows-arm64.iso
```

Use the corresponding x64 files and `-Architecture x64` for x64 media. The builder checks the Windows image architecture and runtime signature, refuses existing answer files and output files, and only writes to a new ISO. Test the resulting media in a disposable VM before using it on a physical device. No ISO is included in VORTEX releases.

### First sign-in and recovery

The media copies `FirstLogon.ps1` and the installers into `C:\VortexOS`. At first sign-in it requests elevation for the Microsoft Desktop Runtime, waits for installation, installs VORTEX for the signed-in account, and opens edition selection and optimisation preview. Settings are applied only after the user confirms them. Disk selection and Windows account creation remain in Windows Setup.

If elevation is cancelled or deployment fails, inspect `%LOCALAPPDATA%\VortexOS\Deployment\first-logon.log` and retry `C:\VortexOS\FirstLogon.ps1` from the intended user's session. Do not run the entire bootstrap under a different administrator account: VORTEX is installed per user. A requested runtime restart should be completed after configuration.

This path does not rely on SetupComplete.cmd, which is unavailable in some OEM installation scenarios. Clean installation and first-sign-in execution must still be tested using real Microsoft media in disposable x64 and ARM64 guests.

## Launch Windows Setup from VORTEX

In the redesigned VORTEX Setup, choose **Prepare fresh installation**, review readiness, and complete the backup acknowledgements. Continue to the media step, export your configuration, then choose **Start Windows reinstall from ISO**. Select the VORTEX ISO and confirm. VORTEX mounts it and opens Microsoft's Windows Setup; it does not select drives, accept installation terms, or restart the computer automatically. The ISO stays mounted while Setup uses it.

For a booted clean installation with partition selection, attach the ISO to a disposable VM or create USB installation media and boot from it. Running Setup inside the current Windows session has different installation choices. The in-Windows launcher and first-sign-in deployment still require a complete disposable-guest installation test.
