#ifndef VortexVersion
  #define VortexVersion "0.1.1-alpha"
#endif
#ifndef VortexPayload
  #define VortexPayload "..\artifacts\payload"
#endif
#ifndef VortexOutput
  #define VortexOutput "..\artifacts\release"
#endif
#ifndef VortexArchitecture
  #define VortexArchitecture "x64"
#endif

#if VortexArchitecture == "arm64"
  #define VortexRuntimeArchitecture "arm64"
  #define VortexRuntimeName ".NET 10 Desktop Runtime (ARM64)"
  #define VortexInstallerName "VortexOS-Setup-arm64"
  #define VortexAllowedArchitecture "arm64"
  #define VortexArchitectureMode "arm64"
#else
  #define VortexRuntimeArchitecture "x64"
  #define VortexRuntimeName ".NET 10 Desktop Runtime (x64)"
  #define VortexInstallerName "VortexOS-Setup"
  #define VortexAllowedArchitecture "x64os"
  #define VortexArchitectureMode "x64"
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
ArchitecturesAllowed={#VortexAllowedArchitecture}
ArchitecturesInstallIn64BitMode={#VortexArchitectureMode}
MinVersion=10.0.19044
OutputDir={#VortexOutput}
OutputBaseFilename={#VortexInstallerName}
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

[Code]
function HasDesktopRuntime(Root: string): Boolean;
var
  RuntimeFind: TFindRec;
  Shared: string;
begin
  Result := False;
  if Root = '' then exit;
  Shared := AddBackslash(Root) + 'shared\Microsoft.WindowsDesktop.App\';
  if FindFirst(Shared + '10.*', RuntimeFind) then begin
    try
      repeat
        if ((RuntimeFind.Attributes and FILE_ATTRIBUTE_DIRECTORY) <> 0) and
           (Pos('-', RuntimeFind.Name) = 0) and
           FileExists(Shared + RuntimeFind.Name + '\PresentationFramework.dll') then begin
          Result := True;
          exit;
        end;
      until not FindNext(RuntimeFind);
    finally
      FindClose(RuntimeFind);
    end;
  end;
end;

function InitializeSetup(): Boolean;
var
  RuntimeRoot: string;
  BrowserError: Integer;
begin
  // Published applications carry the matching .NET runtime.
  Result := True;
end;
