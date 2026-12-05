; Inno Setup script for Library Display. Built by tools\package.ps1 -Installer, which passes
; /DAppVersion=<x.y.z> and /DSourceDir=<exported dist\LibraryDisplay folder>.
; Per-user install (no admin rights): %LOCALAPPDATA%\Programs\LibraryDisplay.

#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\dist\LibraryDisplay"
#endif

[Setup]
AppId={{CD0C3245-D773-4DF0-B722-996CE1FEEFF0}
AppName=Library Display
AppVersion={#AppVersion}
AppVerName=Library Display {#AppVersion}
AppPublisher=klairmonng
VersionInfoVersion={#AppVersion}
DefaultDirName={autopf}\LibraryDisplay
DefaultGroupName=Library Display
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=commandline
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
OutputDir=..\dist
OutputBaseFilename=LibraryDisplaySetup-{#AppVersion}
SetupIconFile=icon.ico
UninstallDisplayIcon={app}\LibraryDisplay.exe
UninstallDisplayName=Library Display
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[InstallDelete]
; Old .NET assemblies from an earlier version must not linger next to the new ones.
Type: filesandordirs; Name: "{app}\data_LibraryDisplay_windows_x86_64"

[Icons]
Name: "{group}\Library Display"; Filename: "{app}\LibraryDisplay.exe"; Comment: "Your books as a 3D library on your second monitor"
Name: "{group}\Library Display Manager"; Filename: "{app}\LibraryDisplay.exe"; Parameters: "-- --manager"; Comment: "Add, edit and organise books"
Name: "{autodesktop}\Library Display"; Filename: "{app}\LibraryDisplay.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\LibraryDisplay.exe"; Description: "Start Library Display"; Flags: nowait postinstall skipifsilent
Filename: "{app}\LibraryDisplay.exe"; Parameters: "-- --manager"; Description: "Open the Manager to add books"; Flags: nowait postinstall skipifsilent unchecked

[Code]
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usPostUninstall then
    { Settings -> Start with Windows; the library in %LOCALAPPDATA%\LibraryDisplay is kept on purpose. }
    RegDeleteValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'LibraryDisplay');
end;
