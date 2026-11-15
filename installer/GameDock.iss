; Installer di GameDock (Inno Setup 6).
; Viene compilato da build-release.ps1, che passa la versione con /DAppVersion=x.y.z

#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif
#define AppName "GameDock"
#define AppExe "GameDock.exe"
#define AppUrl "https://github.com/fabioferrero90/GameDock"

[Setup]
AppId={{6C1E9A52-3B7F-4E2D-9A41-7F2C5D8E0B13}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=Fabio Ferrero
AppPublisherURL={#AppUrl}
AppSupportURL={#AppUrl}/issues
AppUpdatesURL={#AppUrl}/releases
VersionInfoVersion={#AppVersion}
LicenseFile=..\LICENSE
; Installazione per l'utente corrente, senza permessi di amministratore
PrivilegesRequired=lowest
DefaultDirName={localappdata}\Programs\{#AppName}
DisableDirPage=auto
DisableProgramGroupPage=yes
OutputDir=..\dist
OutputBaseFilename=GameDock-Setup-{#AppVersion}
SetupIconFile=..\Assets\GameDock.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
WizardStyle=modern
Compression=lzma2/ultra64
SolidCompression=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
ShowLanguageDialog=auto
LanguageDetectionMethod=uilanguage

[Languages]
Name: "italian"; MessagesFile: "compiler:Languages\Italian.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[CustomMessages]
italian.DesktopIcon=Crea un collegamento sul desktop
english.DesktopIcon=Create a desktop shortcut
italian.DeleteData=Vuoi eliminare anche le impostazioni di GameDock (dock, giochi aggiunti e icone scaricate)?%n%nCartella: %1
english.DeleteData=Do you also want to delete GameDock settings (dock items, added games and downloaded icons)?%n%nFolder: %1

[Tasks]
Name: "desktopicon"; Description: "{cm:DesktopIcon}"; Flags: unchecked

[InstallDelete]
; File lasciati da versioni non autonome (eseguibile + dll): non servono più
Type: files; Name: "{app}\GameDock.dll"
Type: files; Name: "{app}\GameDock.pdb"
Type: files; Name: "{app}\GameDock.deps.json"
Type: files; Name: "{app}\GameDock.runtimeconfig.json"

[Files]
Source: "..\dist\publish\{#AppExe}"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{userprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"; WorkingDir: "{app}"
Name: "{userdesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
; Al primo avvio GameDock mostra la configurazione guidata (posizione, giochi, avvio con Windows)
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent
; Aggiornamento automatico da GameDock (installazione silenziosa con /RESTART=1): riapre la dock
Filename: "{app}\{#AppExe}"; Flags: nowait runasoriginaluser; Check: RestartAfterUpdate

[UninstallRun]
Filename: "{sys}\taskkill.exe"; Parameters: "/f /im {#AppExe}"; Flags: runhidden; RunOnceId: "StopGameDock"

[Code]
const
  RunKey = 'Software\Microsoft\Windows\CurrentVersion\Run';

function RestartAfterUpdate: Boolean;
begin
  Result := WizardSilent and (ExpandConstant('{param:RESTART|0}') = '1');
end;

{ Chiude la dock in esecuzione prima di sostituirne l'eseguibile (le impostazioni sono già salvate a ogni modifica). }
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  ResultCode: Integer;
begin
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/f /im {#AppExe}', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Sleep(500);
  Result := '';
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Value, DataDir: String;
begin
  if CurUninstallStep = usPostUninstall then
  begin
    { Toglie l'avvio automatico solo se punta a questa installazione }
    if RegQueryStringValue(HKCU, RunKey, 'GameDock', Value) then
      if Pos(Lowercase(ExpandConstant('{app}')), Lowercase(Value)) > 0 then
        RegDeleteValue(HKCU, RunKey, 'GameDock');

    DataDir := ExpandConstant('{userdocs}\GameDock');
    if (not UninstallSilent) and DirExists(DataDir) then
      if MsgBox(FmtMessage(CustomMessage('DeleteData'), [DataDir]), mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES then
        DelTree(DataDir, True, True, True);
  end;
end;
