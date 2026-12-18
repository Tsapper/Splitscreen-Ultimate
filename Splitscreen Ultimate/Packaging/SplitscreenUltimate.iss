#ifndef AppVersion
  #error AppVersion must be supplied by Build-Installer.ps1
#endif
#ifndef PublishDir
  #error PublishDir must be supplied by Build-Installer.ps1
#endif
#ifndef ReleaseDir
  #error ReleaseDir must be supplied by Build-Installer.ps1
#endif

[Setup]
AppId=SplitscreenUltimate.Inno
AppName=Splitscreen Ultimate
AppVersion={#AppVersion}
AppPublisher=Tsapper
AppPublisherURL=https://github.com/Tsapper/Splitscreen-Ultimate
DefaultDirName={localappdata}\Programs\Splitscreen Ultimate
UsePreviousAppDir=yes
DisableDirPage=auto
DisableWelcomePage=no
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
WizardStyle=modern
UninstallDisplayIcon={app}\Splitscreen Ultimate.exe
AppMutex=Local\SplitscreenUltimatePrototype
CloseApplications=no
OutputDir={#ReleaseDir}
OutputBaseFilename=SplitscreenUltimate-{#AppVersion}-Setup
Compression=lzma2
SolidCompression=yes

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Additional shortcuts:"; Flags: unchecked

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\Splitscreen Ultimate"; Filename: "{app}\Splitscreen Ultimate.exe"
Name: "{autodesktop}\Splitscreen Ultimate"; Filename: "{app}\Splitscreen Ultimate.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\Splitscreen Ultimate.exe"; Description: "Launch Splitscreen Ultimate"; Flags: nowait postinstall skipifsilent
Filename: "{app}\Splitscreen Ultimate.exe"; Flags: nowait; Check: IsAutomaticUpdate

[Code]
function IsAutomaticUpdate: Boolean;
var
  I: Integer;
begin
  Result := False;
  for I := 1 to ParamCount do
    if CompareText(ParamStr(I), '/UPDATE') = 0 then
      Result := WizardSilent;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  InstallPath, DataPath: String;
begin
  Result := '';
  InstallPath := AddBackslash(Lowercase(ExpandFileName(ExpandConstant('{app}'))));
  DataPath := AddBackslash(Lowercase(ExpandFileName(ExpandConstant('{localappdata}\SplitscreenUltimateData'))));
  if (Pos(DataPath, InstallPath) = 1) or (Pos(InstallPath, DataPath) = 1) then
    Result := 'Choose an application folder separate from the Splitscreen Ultimate user data folder.';
end;
