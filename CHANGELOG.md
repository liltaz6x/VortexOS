# Changelog

## 0.1.4

- Support reversible static wallpaper changes across multiple active displays, saving each display image and restoring partial writes on failure. Ignore disconnected remembered displays.
- Correct native monitor-ID string handling and show actionable wallpaper preview reasons with a shortcut to Windows background settings.
- Display Already active for settings that need no changes. Windows Spotlight, slideshows and solid-colour modes require choosing Picture before wallpaper changes.
- Full Windows reinstallation and physical multi-display apply/rollback remain unverified; tests cover synthetic multi-display recovery.


## 0.1.3

- Publish x64 and ARM64 setup executables and portable packages for every release, with SHA-256 checksums.
- When release signing credentials are unavailable, provide clearly labelled unsigned manual-install packages with no automatic-update feed instead of source archives alone.
- Retains the minimal interface, branding-only angel and confirmed ISO reinstall launcher from 0.1.2. Full Windows reinstall validation remains pending.


## 0.1.2

This release retains preview-quality functionality. Full Windows reinstallation, first-sign-in deployment and UEFI/Secure Boot validation remain pending.

- Redesigned Setup and Control Centre with minimal near-black surfaces and muted purple accents. The angel mascot is reserved for branding and is absent from app interfaces.
- Added an ISO selection and Windows Setup launcher after backup acknowledgements and confirmation. Complete reinstall and first-sign-in validation remain pending.
- Published applications now include their .NET runtime.
- Enabled reversible window animation preferences through runtime checks, preview, verification and rollback.
- Added first-sign-in deployment logging and retry support without relying on SetupComplete.cmd.

## 0.1.1-alpha

- Added runtime-guarded Balanced power and wallpaper changes with preview, confirmation, and rollback.
- Added x64 and ARM64 installers and portable diagnostics, with architecture-specific runtime checks.
- Added a Windows ISO bootstrap builder for official media, the matching Microsoft-signed Desktop Runtime, and the VORTEX installer. Windows Setup remains interactive; no ISO is bundled.
- Added an x64 disposable Windows VM Lab package for preview, apply, repeat-apply, and rollback testing.
- Added architecture-aware signed update manifests and installer selection for x64 and ARM64.
- Updated Setup and Control Centre to apply supported selections while retaining and reporting unsupported selections.

## 0.1.0-alpha

- Added Control Centre, a graphical Setup wizard, and a CLI for live Windows diagnostics and edition configuration.
- Added Gaming, Developer, and Hybrid playbooks with preview, a durable recovery journal, and revision-scoped compatibility.
- Added local verified backups, official Windows media guidance, and configuration transfer.
- Added the original VORTEX branding, wallpapers, Inno Setup packaging, and portable diagnostics.
- Added GitHub Releases verification, optional update alerts, Windows CI, and automated tests.
