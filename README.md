![VORTEX OS wordmark](assets/banners/vortex-wordmark.png)

# VORTEX OS

**Your system. Unleashed.**

VORTEX OS is a free, open-source Windows optimisation and deployment platform. Version 0.1.1-alpha adds runtime-guarded settings, x64 and ARM64 installers, and an interactive Windows ISO bootstrap workflow alongside Windows diagnostics and reversible playbooks.

| Edition | Focus |
| --- | --- |
| Gaming | Game Mode and capture settings, graphics inventory, and temporary power profiles |
| Developer | Opt-in WinGet tools, VS Code and Windows Terminal integration, and developer storage analysis |
| Hybrid | Gaming and Developer tools with Balanced, Gaming, and Development profiles |

## Screenshots

![VORTEX Control Centre showing the optimisation preview page](docs/screenshots/ControlCentre.png)

![VORTEX Setup showing installation mode and edition selection](docs/screenshots/Setup.png)

## Run VORTEX

New installer and portable builds include the .NET runtime. Older framework-dependent builds require the matching .NET 10 Desktop Runtime.

- Run `VortexOS-Setup.exe` (x64) or `VortexOS-Setup-arm64.exe` (ARM64) to install Control Centre and choose an edition. Use existing-installation mode to scan and preview first.
- Extract `VortexOS-Portable.zip` and run `Vortex.ControlCentre.exe` for portable diagnostics. The CLI is included.
- For a fresh installation, complete the backup checklist, export your VORTEX configuration, and use official Windows Setup. **A clean installation can permanently erase personal files, installed applications, and saved data.** See the [installation guide](docs/Installation.md).

Higher-impact system optimisations remain gated on recorded VM evidence. Window animation, the standard Balanced power plan and selected wallpaper are reversible, runtime-checked exceptions that still require preview and confirmation. See [compatibility](docs/Compatibility.md), [security](SECURITY.md), and [recovery](docs/Recovery.md).

## Build and test

On Windows x64, install the .NET 10 SDK and Pester 5.7.1. Clone the repository with an authorised GitHub account, then build and test it.

```powershell
git clone https://github.com/liltaz6x/VortexOS.git
cd VortexOS
pwsh -File scripts/build/Build.ps1
pwsh -File scripts/build/Test-Desktop.ps1
```

See [packaging and signing](docs/Releases.md), the [VM test procedure](docs/Testing.md), and [implementation status](IMPLEMENTATION_STATUS.md). Original project code uses the [MIT licence](LICENSE).
