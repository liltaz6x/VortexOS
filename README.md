![VORTEX OS wordmark](assets/banners/vortex-wordmark.png)

# VORTEX OS

**Your system. Unleashed.**

VORTEX OS is a free, open-source Windows optimisation and deployment platform. Version 0.1.0-alpha provides Windows diagnostics, a backup and deployment wizard, and previews for reversible playbooks.

| Edition | Focus |
| --- | --- |
| Gaming | Game Mode and capture settings, graphics inventory, and temporary power profiles |
| Developer | Opt-in WinGet tools, VS Code and Windows Terminal integration, and developer storage analysis |
| Hybrid | Gaming and Developer tools with Balanced, Gaming, and Development profiles |

## Screenshots

![VORTEX Control Centre showing the optimisation preview page](docs/screenshots/ControlCentre.png)

![VORTEX Setup showing installation mode and edition selection](docs/screenshots/Setup.png)

## Run VORTEX

Install the [Microsoft .NET 10 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/10.0) if Windows does not already have it.

- Run `VortexOS-Setup.exe` to install Control Centre and choose an edition. Use existing-installation mode to scan and preview first.
- Extract `VortexOS-Portable.zip` and run `Vortex.ControlCentre.exe` for portable diagnostics. The CLI is included.
- For a fresh installation, complete the backup checklist, export your VORTEX configuration, and use official Windows Setup. **A clean installation can permanently erase personal files, installed applications, and saved data.** See the [installation guide](docs/Installation.md).

The current release allows Windows modifications on targets with recorded VM evidence. The shipped manifests enable diagnostics. VORTEX preserves Windows security and servicing, essential device services, and dependencies for games and developer software. See [compatibility](docs/Compatibility.md), [security](SECURITY.md), and [recovery](docs/Recovery.md).

## Build and test

On Windows x64, install the .NET 10 SDK and Pester 5.7.1. Clone the repository with an authorised GitHub account, then build and test it.

```powershell
git clone https://github.com/liltaz6x/VortexOS.git
cd VortexOS
pwsh -File scripts/build/Build.ps1
pwsh -File scripts/build/Test-Desktop.ps1
```

See [packaging and signing](docs/Releases.md), the [VM test procedure](docs/Testing.md), and [implementation status](IMPLEMENTATION_STATUS.md). Original project code uses the [MIT licence](LICENSE).
