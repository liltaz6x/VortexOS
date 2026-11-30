# Windows compatibility

VORTEX packages Windows x64 and ARM64. Candidate optimisation targets include Windows 11 24H2, 25H2, 26H1, and 26H2, Windows 10 22H2 legacy, and relevant Enterprise LTSC editions. System-setting changes require recorded VM validation for the exact build, edition, architecture, and update revision; candidates without that evidence remain diagnostic-only.

Window minimise/maximise animation, the standard Balanced power plan and selected VORTEX wallpaper are reversible current-user preferences with runtime checks. Setup still requires preview and confirmation; Balanced must be available, and wallpaper requires a static Picture background and accessible original images for each active display. Multi-display recovery saves each monitor separately and refuses restoration if the display layout changed. Higher-impact changes remain VM-gated. If a configuration also contains blocked changes, Setup explicitly asks whether to apply only supported selections; skipped selections remain saved.

Microsoft tracks support separately for each Windows release and edition. Windows 10 22H2 reached the end of regular servicing on 14 October 2025. Extended Security Updates can affect an individual device. See [Microsoft Windows client release information](https://learn.microsoft.com/windows/release-health/supported-versions-windows-client).
