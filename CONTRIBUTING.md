# Contributing

Use the .NET 10 SDK on Windows x64. Run `pwsh -File scripts/build/Build.ps1` before proposing a change. Keep dependency changes, Windows operations, and documentation changes reviewable in separate commits.

Each proposed optimisation needs a detection method, precise compatibility scope, a preview that describes the change, verified rollback, and an isolated Windows VM test. Add the tested edition, build, and update revision to the compatibility record only after the test passes. Use synthetic data for reports and tests.
