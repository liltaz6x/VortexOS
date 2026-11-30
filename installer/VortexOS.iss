#ifndef VortexVersion
  #define VortexVersion "0.1.0-alpha"
#endif
#ifndef VortexPayload
  #define VortexPayload "..\artifacts\payload"
#endif
#ifndef VortexOutput
  #define VortexOutput "..\artifacts\release"
#endif

[Setup]
AppId={{529E430D-9A67-4F7B-98F1-90C0B546ED55}
AppName=VORTEX OS
AppVersion={#VortexVersion}
AppPublisher=VORTEX OS contributors
DefaultDirName={localappdata}\Programs\VortexOS
DefaultGroupName=VORTEX OS
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
MinVersion=10.0.19044
OutputDir={#VortexOutput}
OutputBaseFilename=VortexOS-Setup
Compression=lzma2/fast
SolidCompression=yes
WizardStyle=modern
SetupIconFile=..\assets\icons\vortex.ico
UninstallDisplayIcon={app}\Vortex.ControlCentre.exe
LicenseFile=..\LICENSE
CloseApplications=yes
RestartApplications=no

[Files]
Source: "{#VortexPayload}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\VORTEX OS Control Centre"; Filename: "{app}\Vortex.ControlCentre.exe"
Name: "{autoprograms}\VORTEX OS Setup"; Filename: "{app}\Vortex.Setup.exe"

[Run]
Filename: "{app}\Vortex.Setup.exe"; Description: "Open VORTEX Setup and choose an edition"; Flags: postinstall nowait skipifsilent

[UninstallRun]
Filename: "{app}\Vortex.ControlCentre.exe"; Parameters: "--on-uninstall"; Flags: runhidden; RunOnceId: "RemoveVortexUpdateTask"
