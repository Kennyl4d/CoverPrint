; CoverPrint Windows installer (Inno Setup 6).
; The AppId is unchanged from earlier releases, so installing over an existing
; CoverPrint upgrades it in place instead of creating a second copy.
#ifndef AppVersion
  #define AppVersion "2.0.0"
#endif

[Setup]
AppId={{D5312747-FF1B-46A1-9BA3-92E1D1A2F550}
AppName=CoverPrint
AppVersion={#AppVersion}
AppVerName=CoverPrint {#AppVersion}
AppPublisher=Kennyl4d
AppPublisherURL=https://github.com/Kennyl4d/CoverPrint
AppSupportURL=https://github.com/Kennyl4d/CoverPrint/issues
DefaultDirName={localappdata}\Programs\CoverPrint
DisableProgramGroupPage=yes
DisableDirPage=auto
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
OutputDir=..\..\release
OutputBaseFilename=CoverPrint-{#AppVersion}-Windows-Setup
SetupIconFile=..\..\assets\icon\coverprint.ico
UninstallDisplayIcon={app}\CoverPrint.exe
UninstallDisplayName=CoverPrint
LicenseFile=..\..\LICENSE
WizardStyle=modern
Compression=lzma2/ultra64
SolidCompression=yes
CloseApplications=yes
RestartApplications=no

[InstallDelete]
; Remove the Python/Qt runtime folder left by versions 1.x.
Type: filesandordirs; Name: "{app}\_internal"

[Registry]
; Version 1.x stored its preferences in the registry; 2.0 uses %LOCALAPPDATA%\CoverPrint\settings.json.
Root: HKCU; Subkey: "Software\Kennyl4d\CoverPrint"; Flags: deletekey dontcreatekey

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "..\..\dist\windows\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\..\LICENSE"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\CoverPrint"; Filename: "{app}\CoverPrint.exe"
Name: "{autodesktop}\CoverPrint"; Filename: "{app}\CoverPrint.exe"; Tasks: desktopicon

[Run]
; Also runs after a silent in-app update, so CoverPrint starts again by itself,
; except when the update is installed on exit (/NOLAUNCH).
Filename: "{app}\CoverPrint.exe"; Description: "{cm:LaunchProgram,CoverPrint}"; Flags: nowait postinstall; Check: ShouldLaunch

[UninstallDelete]
Type: filesandordirs; Name: "{localappdata}\CoverPrint"

[Code]
function ShouldLaunch: Boolean;
begin
  Result := Pos('/NOLAUNCH', UpperCase(GetCmdTail)) = 0;
end;
