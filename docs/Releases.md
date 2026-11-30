# Releases

The package script builds Windows x64 output for the independently installed Microsoft .NET 10 Desktop Runtime. For an unsigned local test build, run `pwsh -File scripts/build/Package.ps1` with the Inno Setup 6 compiler available, or pass its path with `-InnoCompiler`.

GitHub release automation is manually triggered. Configure a protected `signed-release` environment with `VORTEX_RELEASE_PRIVATE_KEY_PEM` scoped as a secret and the corresponding RSA 3072-bit or stronger `VORTEX_RELEASE_PUBLIC_KEY_PEM` as a variable. Keep the signing key outside Git. Restrict access to the release environment and review the draft assets before releasing them.

The signed JSON binds exact artifact filenames, sizes, checksums, release notes, version and channel. Local unsigned packages omit the release feed. The updater accepts signed assets only from the configured GitHub Releases origin and requires confirmation before opening a verified installer. A prior signed installer can be selected for an application downgrade. Its settings and operations journal are independent of application files.

A public release feed requires the project's public release assets. The alpha source repository can remain private while the release mechanism is under development. No personal GitHub credential belongs in VORTEX's updater.
