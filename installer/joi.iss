; J.O.I — Inno Setup 6 script
; Build (on Windows, after `dotnet publish src/JOI.App -c Release -r win-x64 --self-contained true`):
;   iscc installer\joi.iss
;
; Per-user install (no admin required), data preserved on uninstall by default.

#define AppName "J.O.I"
#define AppVersion "1.0.0"
#define AppExe "JOI.exe"
#define PublishDir "..\src\JOI.App\bin\Release\net10.0-windows\win-x64\publish"

[Setup]
AppId={{7C4A1E33-6B52-4E7A-9C11-2F9B0D5E8A10}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher=J.O.I Project
DefaultDirName={localappdata}\Programs\{#AppName}
DefaultGroupName={#AppName}
PrivilegesRequired=lowest
OutputBaseFilename=J.O.I-Setup-{#AppVersion}
OutputDir=..\dist
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
DisableProgramGroupPage=yes
UninstallDisplayIcon={app}\{#AppExe}
ArchitecturesInstallIn64BitMode=x64compatible
ArchitecturesAllowed=x64compatible
CloseApplications=force
SetupIconFile=..\assets\joi.ico

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\assets\joi-avatar.png"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
; Type: filesandordirs; Name: "{localappdata}\JOI\logs"   ; intentionally NOT removed —
; user data (database, backups, logs) is never deleted by the uninstaller.
; The user can remove %LOCALAPPDATA%\JOI manually if they want a full cleanup.

[Code]
// Offer (never force) data removal on uninstall.
function InitializeUninstall(): Boolean;
begin
  Result := True;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usPostUninstall then
  begin
    if MsgBox('Also delete your J.O.I data (chats, memories, settings) from %LOCALAPPDATA%\JOI?',
              mbConfirmation, MB_YESNO) = IDYES then
    begin
      DelTree(ExpandConstant('{localappdata}\JOI'), True, True, True);
    end;
  end;
end;
