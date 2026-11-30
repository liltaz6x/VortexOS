# Implementation status

## VORTEX OS 0.1.1-alpha

| Phase | State | Scope |
| --- | --- | --- |
| 1. Foundation | Implemented | Git, .NET 10 solution, MIT licence, project documentation, and original branding. |
| 2. Control Centre | Implemented | Twelve WPF pages, Windows and hardware inventory, native CPU and memory sampling, process count, and a Windows Update cache query. |
| 3. Compatibility, backup, and recovery | Implemented | Revision-specific compatibility checks, the backup checklist, local verified copying, system change history, and configuration recovery. |
| 4. Core optimisation | Mocked verification | Compiled handlers for power scheme, window animation, and static wallpaper. Preview, operation locking, durable journal, verification, idempotent apply, and individual rollback. |
| 5. Editions and profiles | Mocked verification | Gaming, Developer, and Hybrid playbooks. Edition and profile selection, optional WinGet requests, developer storage inventory, and process-scoped gaming power restoration. |
| 6. Setup | Implemented | Existing-installation inventory and preview, or guided clean installation with acknowledgement, Microsoft media links, configuration export and import, and health checks. |
| 7. Packaging | Implemented; ISO media validation pending | PNG and ICO variants, three wallpaper resolutions, framework-dependent x64 and ARM64 installer/portable packages, and an interactive Windows ISO bootstrap script. The custom ISO path still needs testing against matching Microsoft media in disposable x64 and ARM64 guests. |
| 8. Updates | Local signature tests | HTTPS GitHub Releases client, semver channels, RSA-PSS and SHA-256 validation, prior release selection, Task Scheduler registration, and optional independent alerts. |
| 9. Automated tests | Implemented | xUnit, Pester, WPF startup smoke tests, CI, and documented VM testing. |
| 10. GitHub alpha | Local signed package verified | The existing v0.1.0-alpha draft remains x64-only. The v0.1.1-alpha package contains x64/ARM64 assets and the x64 VM Lab; hosted signing still needs its Actions environment configured. |

## Verification and limits

- The Windows Release solution build completed with zero warnings and errors. All 37 xUnit tests passed. Pester 5.7.1 was unavailable locally, so the PowerShell tests were not run here. Both native WPF apps passed read-only startup checks.
- The existing v0.1.0-alpha draft contains eight signed x64 artifacts. The local v0.1.1-alpha package contains 11 assets, and its RSA-PSS signature and nine manifest-listed files verified successfully. Hosted release signing still needs its Actions environment configured.
- Every shipped compatibility entry is diagnostic-only. The candidate matrix has no disposable VM evidence. VM-gated tuning, real Windows rollback, task registration, and operating-system installation were not exercised on the development host.
- Balanced power selection and VORTEX wallpaper are runtime-guarded rather than VM-gated. They still need real Windows testing; wallpaper is limited to one display with a static background.
- The separate [VM Lab](docs/VirtualMachine.md) builds and packages successfully. Its read-only probe refused the physical development host. The guest animation apply and rollback test still needs a disposable VM.
- Game Mode, recording, startup management, application removal, and Windows cleanup currently use their native Windows interfaces. The VORTEX storage page estimates categories and can explicitly clear staged VORTEX installers. Broader automated cleanup, app removal, and service or task tuning remain incomplete.
- Gaming metrics cover system CPU, memory, process count, and system-drive utilisation. Game frame timings, launch-time comparisons, and compatibility with specific anti-cheat software, VR hardware, controllers, launchers, and RX 580-class physical hardware remain unverified.
- Desktop wallpaper rollback supports one display and an accessible original wallpaper path. Slideshow, Spotlight, and multi-monitor integration need separate tests. Backup verification covers file contents. Special filesystem metadata and in-use or cloud-only files may require separate backup procedures.
- Setup relies on official Microsoft tools for USB creation and Windows installation. Unattended deployment and full Windows restore-point management remain incomplete.
- The update client uses a signed GitHub Releases feed with the package's pinned public signing key and has no credential handling. Live feed, Task Scheduler, and installer lifecycle tests still require an authorised environment.

## Current source changes (not a validated release)

- Window minimise/maximise animation now uses the low-risk current-user runtime-guarded path, with supported build checks, setting detection, preview, journal verification and rollback. This is a policy change, not newly recorded VM evidence.
- ISO first-logon deployment now installs the runtime with an elevation prompt, installs VORTEX for the signed-in user, and opens edition selection and preview directly. It logs failures and supports manual retry instead of relying on SetupComplete.cmd.
- A bootable ISO and real Windows guest installation have not yet been produced or verified for these changes. Microsoft media, a matching runtime installer, Inno Setup and ADK oscdimg are required.

Verification for these source changes: Release solution build passed with zero warnings/errors; 41 xUnit tests and all 7 Pester 5.7.1 tests passed; Control Centre and Setup read-only startup checks passed. Pester was downloaded into ignored `.tools/Pester`. First-logon sequencing is mocked; no system setting was applied and no clean guest installation was performed.

## Local x64 ISO artifact

Created `artifacts/VortexOS-0.1.1-alpha-Windows11-x64.iso` from the user-supplied Windows 11 x64 en-GB 26300.9457 ISO. The ISO mounts successfully and preserves the source Windows installation/boot images byte-for-byte. The VORTEX installer, signed Microsoft runtime and first-logon script are present and hash-verified. A QEMU BIOS software-emulation boot reached Windows 11 Setup with English (United Kingdom) language selection. Full installation, first sign-in and UEFI/Secure Boot validation remain outstanding. This is an unsigned local VORTEX package with no release update feed. See `artifacts/ISO-Verification.md` for the checksum and evidence.

## Minimal interface and reinstall launcher

Setup and Control Centre now use near-black surfaces, muted purple (#502D78), flat setting rows and lighter typography. The generated angel asset is reserved exclusively for branding and is not referenced or shipped as runtime UI content. Setup's media step can select and mount an ISO and launch Windows Setup after backup acknowledgements and explicit confirmation. No installation was launched on the development host. Packages are now self-contained; the CLI uses the same desktop framework as the WPF applications so merged runtime files agree. Full reinstall completion remains unverified.

Final redesign verification: Release source build passed with zero warnings/errors; all 41 xUnit tests passed; Setup and Control Centre smoke checks passed. Fresh screenshots confirm the angel is absent from both windows. The rebuilt self-contained portable package contains `coreclr.dll`, has no framework dependency in its runtime configuration, contains no angel assets, and its Control Centre smoke run exited successfully (0). The final x64 installer is copied to `artifacts/minimal/VortexOS-Setup.exe`. These checks do not execute Windows reinstallation.


## 0.1.4 wallpaper correction

The previous wallpaper preview rejected multiple monitors and hid the cause behind a generic message. Static Picture backgrounds now support per-monitor image snapshots and rollback, with compensation if a write fails partway through. Native monitor-ID strings use the correct Unicode marshalling and detached remembered monitors are ignored. Preview shows an actionable reason for Spotlight/slideshow/solid-colour modes and offers Windows background settings. Existing single-monitor journal paths remain readable. Read-only investigation reproduced the old multi-display block; this host also uses Spotlight, so a Picture selection is needed before applying. No host wallpaper was changed during verification. Physical multi-display apply/rollback remains unverified.
