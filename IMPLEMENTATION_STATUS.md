# Implementation status

## VORTEX OS 0.1.0-alpha

| Phase | State | Scope |
| --- | --- | --- |
| 1. Foundation | Implemented | Git, .NET 10 solution, MIT licence, project documentation, and original branding. |
| 2. Control Centre | Implemented | Twelve WPF pages, Windows and hardware inventory, native CPU and memory sampling, process count, and a Windows Update cache query. |
| 3. Compatibility, backup, and recovery | Implemented | Revision-specific compatibility checks, the backup checklist, local verified copying, system change history, and configuration recovery. |
| 4. Core optimisation | Mocked verification | Compiled handlers for power scheme, window animation, and static wallpaper. Preview, operation locking, durable journal, verification, idempotent apply, and individual rollback. |
| 5. Editions and profiles | Mocked verification | Gaming, Developer, and Hybrid playbooks. Edition and profile selection, optional WinGet requests, developer storage inventory, and process-scoped gaming power restoration. |
| 6. Setup | Implemented | Existing-installation inventory and preview, or guided clean installation with acknowledgement, Microsoft media links, configuration export and import, and health checks. |
| 7. Packaging | Implemented | PNG and ICO variants, three wallpaper resolutions, framework-dependent Windows x64 installer and portable payload definitions. |
| 8. Updates | Local signature tests | HTTPS GitHub Releases client, semver channels, RSA-PSS and SHA-256 validation, prior release selection, Task Scheduler registration, and optional independent alerts. |
| 9. Automated tests | Implemented | xUnit, Pester, WPF startup smoke tests, CI, and documented VM testing. |
| 10. GitHub alpha | Signed packages verified | Private GitHub repository, Windows-account-encrypted local signing, and eight alpha artifacts prepared for a draft prerelease. |

## Verification and limits

- Local Windows Release build completed with zero errors and warnings. All 30 xUnit tests and all 3 Pester tests passed. Both native WPF apps passed read-only startup checks.
- Inno Setup compiled the graphical installer. The release verifier checked the RSA-PSS signature and SHA-256 checksums for all six manifest-listed files. The eight draft artifacts are the installer, portable ZIP, three edition playbooks, checksum list, release manifest and detached signature.

- Every shipped compatibility entry is diagnostic-only. The candidate matrix has no disposable VM evidence. Windows playbook writes, rollback against real Windows settings, task registration, and operating-system installation were not exercised on the development host.
- Game Mode, recording, startup management, application removal, and Windows cleanup currently use their native Windows interfaces. The VORTEX storage page estimates categories and can explicitly clear staged VORTEX installers. Broader automated cleanup, app removal, and service or task tuning remain incomplete.
- Gaming metrics cover system CPU, memory, process count, and system-drive utilisation. Game frame timings, launch-time comparisons, and compatibility with specific anti-cheat software, VR hardware, controllers, launchers, and RX 580-class physical hardware remain unverified.
- Desktop wallpaper rollback supports one display and an accessible original wallpaper path. Slideshow, Spotlight, and multi-monitor integration need separate tests. Backup verification covers file contents. Special filesystem metadata and in-use or cloud-only files may require separate backup procedures.
- Setup relies on official Microsoft tools for USB creation and Windows installation. Unattended deployment and full Windows restore-point management remain incomplete.
- The alpha GitHub repository is private. The update client expects a public GitHub Releases feed with the package's pinned public signing key and has no credential handling. Live feed, Task Scheduler, and installer lifecycle tests still require an authorised environment.
