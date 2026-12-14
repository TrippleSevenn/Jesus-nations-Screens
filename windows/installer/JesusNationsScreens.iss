; The Windows installer: Inno Setup 6.3 or later (https://jrsoftware.org/isinfo.php). One installer per kind of PC.
; windows/installer/build.ps1 runs it after the app is published; by hand:
;   iscc /DAppVersion=0.2.0 /DArch=x64 /DSourceDir=..\..\out\win-x64 /DOutputDir=..\..\out JesusNationsScreens.iss
; Arch is x64 (Intel and AMD PCs) or arm64 (Arm PCs such as Snapdragon laptops).
; The library (Documents\Jesus Nations Screens) is the church's own: installing, updating and uninstalling leave it.

#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#ifndef Arch
  #define Arch "x64"
#endif
#ifndef SourceDir
  #define SourceDir "..\..\out\win-" + Arch
#endif
#ifndef OutputDir
  #define OutputDir "..\..\out"
#endif

#define AppName "Jesus Nations Screens"
#define AppExe "JesusNationsScreens.exe"

[Setup]
; The same AppId for every version and both kinds of PC, so a new version installs over the old one.
AppId={{49C807BA-84C6-4520-848D-506297CCB2BD}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=Jesus Nations
VersionInfoVersion={#AppVersion}
VersionInfoProductName={#AppName}
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
; Installs for everyone (Program Files) or, without an administrator, for this user alone.
PrivilegesRequired=admin
PrivilegesRequiredOverridesAllowed=dialog
#if Arch == "arm64"
ArchitecturesAllowed=arm64
ArchitecturesInstallIn64BitMode=arm64
#else
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
#endif
; Windows 10 1809 or later.
MinVersion=10.0.17763
LicenseFile=..\..\LICENSE
SetupIconFile=..\..\Resources\AppIcon.ico
UninstallDisplayIcon={app}\{#AppExe}
OutputDir={#OutputDir}
OutputBaseFilename=Jesus-Nations-Screens-{#AppVersion}-Windows-{#Arch}-Setup
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
; Closes a running copy before replacing it, and opens it again afterwards.
CloseApplications=yes
RestartApplications=yes

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#SourceDir}\JesusNationsScreens.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\JesusNationsScreensConnector.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\LICENSE.txt"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\NOTICE.txt"; DestDir: "{app}"; Flags: ignoreversion
; Anything else the publish step put next to the app (native libraries it could not fold into the .exe).
Source: "{#SourceDir}\*"; DestDir: "{app}"; Excludes: "*.pdb,JesusNationsScreens.exe,JesusNationsScreensConnector.exe,LICENSE.txt,NOTICE.txt"; Flags: ignoreversion recursesubdirs createallsubdirs skipifsourcedoesntexist

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent
