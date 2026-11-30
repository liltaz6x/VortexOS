# Releases

The package script builds Windows x64 output by default. Pass `-Architecture arm64` for the native ARM64 installer and portable package, or `-Architecture all` to produce both architectures in one release. Release packages also include the x64 VM Lab ZIP. New packages are self-contained and include the matching .NET runtime. For an unsigned local test build, run `pwsh -File scripts/build/Package.ps1` with a current Inno Setup release that supports ARM64 architecture identifiers, or pass its path with `-InnoCompiler`. The optional Windows ISO bootstrap workflow is documented in [Installation](Installation.md).

For local signing on Windows, run `pwsh -File scripts/build/Package-LocalSigned.ps1 -Repository owner/VortexOS`. The script generates the signing pair only when none exists. It encrypts private key bytes for the current Windows account and stores the encrypted file and public key in the ignored `.tools/signing` directory by default. Keep access to that Windows account and protect the signing files when maintaining the update feed.

GitHub release automation is manually triggered. Configure a protected `signed-release` environment with `VORTEX_RELEASE_PRIVATE_KEY_PEM` scoped as a secret and the corresponding RSA 3072-bit or stronger `VORTEX_RELEASE_PUBLIC_KEY_PEM` as a variable. Keep the signing key outside Git. Restrict access to the release environment and review the draft assets before releasing them.

The signed JSON binds exact artifact filenames, sizes, checksums, release notes, version and channel. Local unsigned packages omit the release feed. The updater accepts signed assets only from the configured GitHub Releases origin and requires confirmation before opening a verified installer. A prior signed installer can be selected for an application downgrade. Its settings and operations journal are independent of application files.

A public release feed requires the project's public release assets. Signed private drafts can be downloaded manually by authorised repository users. The alpha source repository can remain private while the release mechanism is under development. No personal GitHub credential belongs in VORTEX's updater.

## Latest releases

`publish-latest.yml` validates changes pushed to main, reads the regular version from Directory.Build.props, and publishes that version with GitHub's Latest flag. Increment the application version and add a matching changelog section for every completed update; existing releases are not overwritten. The signed-release environment supplies the existing signing secret and public-key variable. If either is unavailable, the workflow publishes explicitly labelled unsigned installers and portable packages for manual installation, with SHA-256 checksums and no signed updater feed. Both x64 and ARM64 setup files must exist before publication. Latest is a GitHub release designation, not a claim that all Windows deployment scenarios are validated.
