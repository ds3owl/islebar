; IsleBar installer (Inno Setup 6). Build with scripts\build-installer.ps1, which publishes the app and CLI first.
; Per-user install — no admin rights: the app lives in %LOCALAPPDATA%\IsleBar\app, the CLI that hooks call in ...\IsleBar\bin.
; Settings, logs and state in %LOCALAPPDATA%\IsleBar are kept on uninstall (reinstalling picks them up again).

#ifndef AppVersion
  #define AppVersion "0.3.4"
#endif
#ifndef PublishDir
  #define PublishDir "..\build\app"
#endif
#ifndef CliDir
  #define CliDir "..\build\bin"
#endif

[Setup]
LicenseFile=license-page.txt
AppId={{6F1C2B7E-5A3D-4E8B-9C21-1B7E0D4A9F63}
AppName=IsleBar
AppVersion={#AppVersion}
AppPublisher=IsleBar
AppComments=Unofficial taskbar island for Windows 11. Not affiliated with Anthropic or OpenAI.
DefaultDirName={localappdata}\IsleBar\app
DisableDirPage=yes
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
OutputDir=..\dist
OutputBaseFilename=IsleBar-Setup-{#AppVersion}
SetupIconFile=..\src\IsleBar.App\Assets\islebar.ico
UninstallDisplayIcon={app}\IsleBar.App.exe
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.22000
CloseApplications=force
RestartApplications=no

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "ko"; MessagesFile: "compiler:Languages\Korean.isl"
Name: "ja"; MessagesFile: "compiler:Languages\Japanese.isl"
Name: "fr"; MessagesFile: "compiler:Languages\French.isl"
Name: "de"; MessagesFile: "compiler:Languages\German.isl"
Name: "it"; MessagesFile: "compiler:Languages\Italian.isl"
Name: "pt"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"
Name: "es"; MessagesFile: "compiler:Languages\Spanish.isl"

[CustomMessages]
en.TaskHooks=Connect Claude Code / Codex / Antigravity notifications (working · done · needs an answer)
ko.TaskHooks=Claude Code / Codex / Antigravity 알림 연결 (작업 중 · 완료 · 확인 필요)
ja.TaskHooks=Claude Code / Codex / Antigravity の通知を接続（作業中・完了・確認が必要）
fr.TaskHooks=Connecter les notifications Claude Code / Codex / Antigravity
de.TaskHooks=Claude Code / Codex / Antigravity-Benachrichtigungen verbinden
it.TaskHooks=Collega le notifiche di Claude Code / Codex / Antigravity
pt.TaskHooks=Conectar notificações do Claude Code / Codex / Antigravity
es.TaskHooks=Conectar notificaciones de Claude Code / Codex / Antigravity
en.TaskStartup=Start IsleBar when I sign in
ko.TaskStartup=로그인할 때 IsleBar 시작
ja.TaskStartup=サインイン時に IsleBar を起動
fr.TaskStartup=Démarrer IsleBar à l'ouverture de session
de.TaskStartup=IsleBar bei der Anmeldung starten
it.TaskStartup=Avvia IsleBar all'accesso
pt.TaskStartup=Iniciar o IsleBar ao entrar
es.TaskStartup=Iniciar IsleBar al iniciar sesión
en.TaskCrash=Send crash reports (the error, app and Windows version, basic device info — no files, titles or questions)
ko.TaskCrash=오류 보고 보내기 (오류 내용·앱/Windows 버전·기본 기기 정보만 — 파일·창 제목·질문은 보내지 않음)
ja.TaskCrash=クラッシュレポートを送信(エラー・アプリと Windows のバージョン・基本的な機器情報のみ — ファイル・タイトル・質問は送りません)
fr.TaskCrash=Envoyer les rapports de plantage (erreur, versions de l’app et de Windows, infos de base sur l’appareil — ni fichiers, ni titres, ni questions)
de.TaskCrash=Absturzberichte senden (Fehler, App- und Windows-Version, Basisdaten zum Gerät – keine Dateien, Titel oder Fragen)
it.TaskCrash=Invia segnalazioni di arresto anomalo (errore, versione app e Windows, dati base del dispositivo — niente file, titoli o domande)
pt.TaskCrash=Enviar relatórios de falha (erro, versão do app e do Windows, dados básicos do aparelho — sem arquivos, títulos ou perguntas)
es.TaskCrash=Enviar informes de errores (error, versión de la app y de Windows, datos básicos del equipo — sin archivos, títulos ni preguntas)

[Tasks]
Name: "startup"; Description: "{cm:TaskStartup}"
; not offered after the person disconnected in IsleBar's settings (reconnect there) — a reinstall used to undo that (review 10-03)
Name: "hooks"; Description: "{cm:TaskHooks}"; Check: not HooksTurnedOff
; opt-in, unticked by default — the same switch is in IsleBar's settings (10-01)
Name: "crashreports"; Description: "{cm:TaskCrash}"; Flags: unchecked

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "{#CliDir}\islebar.exe"; DestDir: "{localappdata}\IsleBar\bin"; Flags: ignoreversion
Source: "hooks.ps1"; DestDir: "{app}\setup"; Flags: ignoreversion
Source: "restore-banners.ps1"; DestDir: "{app}\setup"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"; DestName: "LICENSE.txt"; Flags: ignoreversion
Source: "..\THIRD-PARTY-NOTICES.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\licenses\*"; DestDir: "{app}\licenses"; Flags: ignoreversion

[InstallDelete]
; files earlier builds shipped and this one no longer does (the OpenAI logo was dropped 10-01 — trademark)
Type: files; Name: "{app}\Assets\codex-blossom-*.svg"
; left by an update that failed (DeinitializeSetup) when no bar has read it since: this setup makes it untrue
Type: files; Name: "{localappdata}\IsleBar\update_failed.txt"

[Registry]
; A silent setup writes this only on the first install: Inno re-applies the remembered tasks on every update (the one-click update runs
; setup silently), which used to switch crash reports back on after the user had turned them off in settings (code review 10-02).
Root: HKCU; Subkey: "Software\IsleBar"; ValueType: dword; ValueName: "CrashReports"; ValueData: 1; Flags: uninsdeletekey createvalueifdoesntexist; Tasks: crashreports; Check: WizardSilent
Root: HKCU; Subkey: "Software\IsleBar"; ValueType: dword; ValueName: "CrashReports"; ValueData: 0; Flags: uninsdeletekey createvalueifdoesntexist; Tasks: not crashreports; Check: WizardSilent
; A setup the person clicks through shows the choice in force (CurPageChanged) and keeps what they leave ticked: unticking it in a
; second run used to change nothing, and reports went on being sent (review 12-25).
Root: HKCU; Subkey: "Software\IsleBar"; ValueType: dword; ValueName: "CrashReports"; ValueData: 1; Flags: uninsdeletekey; Tasks: crashreports; Check: not WizardSilent
Root: HKCU; Subkey: "Software\IsleBar"; ValueType: dword; ValueName: "CrashReports"; ValueData: 0; Flags: uninsdeletekey; Tasks: not crashreports; Check: not WizardSilent
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "IsleBar"; \
  ValueData: """{app}\IsleBar.App.exe"""; Flags: uninsdeletevalue; Tasks: startup
; unticked when setup is run again: stop starting it (the value used to stay — review 12-25)
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "IsleBar"; Flags: deletevalue; \
  Tasks: not startup; Check: not WizardSilent
; "connect" unticked here: that is the newest choice, not an earlier "on" from IsleBar's settings (which would tick the box next time)
Root: HKCU; Subkey: "Software\IsleBar"; ValueType: none; ValueName: "HooksOff"; Flags: deletevalue; Tasks: not hooks; Check: not WizardSilent and not HooksTurnedOff

[Run]
; a one-click update (silent, /RELAUNCH=1) must not reconnect hooks the user disconnected in settings (code review 10-02)
Filename: "powershell.exe"; Parameters: "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File ""{app}\setup\hooks.ps1"" -Apply"; \
  Flags: runhidden waituntilterminated; Tasks: hooks; Check: not IsRelaunch
; "connect" unticked when setup is run again: take this copy's hooks out (they used to stay — review 12-25)
Filename: "powershell.exe"; Parameters: "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File ""{app}\setup\hooks.ps1"" -Revert -OnlyThisExe"; \
  Flags: runhidden waituntilterminated skipifsilent; Tasks: not hooks; Check: not HooksTurnedOff
Filename: "{app}\IsleBar.App.exe"; Flags: nowait postinstall skipifsilent; Description: "{cm:LaunchProgram,IsleBar}"
; Without a person at the wizard the bar is handed to Explorer, which starts it like a double click does. As a child of setup it kept
; a script waiting that had run setup with "Start-Process -Wait" (that waits for everything setup started), and after winget in an
; administrator terminal it would be elevated like setup (runasoriginaluser can't help when setup itself was started elevated).
; one-click update runs setup silently with /RELAUNCH=1 — start the bar again afterwards (10-01)
Filename: "{win}\explorer.exe"; Parameters: """{app}\IsleBar.App.exe"""; Flags: nowait; Check: IsRelaunch and BarIsThere
; any other silent setup (winget): the bar it stopped used to stay away until the next sign-in (review 12-25)
Filename: "{win}\explorer.exe"; Parameters: """{app}\IsleBar.App.exe"""; Flags: nowait skipifnotsilent; Check: StartsAfterSilent and BarIsThere

[UninstallRun]
; stop the bar first (the supervisor and the bar both run as IsleBar.App.exe), then undo what it changed outside its folder.
; Keep the id "StopBar": the newest entry with an id is the one that runs, so this one takes the place of the "taskkill /IM" that
; earlier versions left in the uninstall log — it ended a Store copy's bar too (review 12-25).
Filename: "{sys}\WindowsPowerShell\v1.0\powershell.exe"; Parameters: "{code:StopBarParams}"; Flags: runhidden; RunOnceId: "StopBar"
Filename: "powershell.exe"; Parameters: "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File ""{app}\setup\restore-banners.ps1"""; \
  Flags: runhidden waituntilterminated; RunOnceId: "RestoreBanners"
Filename: "powershell.exe"; Parameters: "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File ""{app}\setup\hooks.ps1"" -Revert -OnlyThisExe"; \
  Flags: runhidden waituntilterminated; RunOnceId: "RemoveHooks"

[UninstallDelete]
Type: files; Name: "{localappdata}\IsleBar\bin\islebar.exe"

[Code]
var
  BarFile: String;         // this copy's IsleBar.App.exe, known once the installation is about to start
  BarStopped: Boolean;     // it was running and setup stopped it
  FirstInstall: Boolean;   // there was none before
  Finished: Boolean;       // everything is in place
  TasksShown: Boolean;

function HooksTurnedOff: Boolean;
var
  Value: Cardinal;
begin
  Result := RegQueryDWordValue(HKCU, 'Software\IsleBar', 'HooksOff', Value) and (Value = 1);
end;

function IsRelaunch: Boolean;
begin
  Result := ExpandConstant('{param:RELAUNCH|0}') = '1';
end;

// Whether a silent setup without /RELAUNCH=1 starts the bar: when it stopped it, and after a first install (there is no Start menu
// entry to start it from). Not after a first install by an administrator's tool, which may not even run as the person who signs in.
function StartsAfterSilent: Boolean;
begin
  Result := WizardSilent and not IsRelaunch and (BarStopped or (FirstInstall and not IsAdmin));
end;

// Handed a file that is gone (a virus scanner took it away), Explorer may open a window nobody asked for.
function BarIsThere: Boolean;
begin
  Result := FileExists(ExpandConstant('{app}\IsleBar.App.exe'));
end;

// PowerShell's arguments to stop the bar that runs from {app} (supervisor first, so it can't start another) — and only that one: a
// Store copy's processes have the same name (review 12-25). Exit code 10 = there was one.
function StopBarParams(Param: String): String;
var
  FileName: String;
begin
  FileName := ExpandConstant('{app}\IsleBar.App.exe');
  StringChangeEx(FileName, '''', '''''', True);
  // PowerShell takes the typographic apostrophes for quotes too (a profile folder like O’Neil): the command did not parse,
  // and uninstall, which has no other way to stop the bar, left the pill running (review 12-26)
  StringChangeEx(FileName, #$2018, #$2018#$2018, True);
  StringChangeEx(FileName, #$2019, #$2019#$2019, True);
  StringChangeEx(FileName, #$201A, #$201A#$201A, True);
  StringChangeEx(FileName, #$201B, #$201B#$201B, True);
  Result := '-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -Command "' +
    '$bars = @(Get-Process -Name IsleBar.App -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq ''' + FileName + ''' } | Sort-Object StartTime); ' +
    'if ($bars.Count -gt 0) { $bars | Stop-Process -Force -ErrorAction SilentlyContinue; ' +
    '$bars | Wait-Process -Timeout 5 -ErrorAction SilentlyContinue; exit 10 }"';
end;

// Upgrades: stop the running bar first. Its supervisor would otherwise relaunch the bar from half-copied files while setup
// replaces them (Restart Manager alone can't hold it back) — code review 10-01.
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Code: Integer;
begin
  BarFile := ExpandConstant('{app}\IsleBar.App.exe');
  FirstInstall := not FileExists(BarFile);
  if not FirstInstall then begin
    if not Exec(ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe'), StopBarParams(''), '', SW_HIDE, ewWaitUntilTerminated, Code) then
      Code := -1;
    if Code = 10 then
      BarStopped := True
    else if Code <> 0 then
      // PowerShell is blocked here (a company's policy): stop the bar by its name, as versions before 0.3.4 did. That ends a Store
      // copy's bar too, but one left running would start again from half-copied files, and nobody would start it afterwards.
      if Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM IsleBar.App.exe', '', SW_HIDE, ewWaitUntilTerminated, Code) then
        if Code = 0 then
          BarStopped := True;
  end;
  Result := '';
end;

// The boxes show the choice in force — it may have been changed in IsleBar's settings since setup last ran.
procedure CurPageChanged(CurPageID: Integer);
var
  Value: Cardinal;
begin
  if (CurPageID = wpSelectTasks) and not TasksShown and not WizardSilent then begin
    TasksShown := True;   // once: going back to this page keeps what the person ticked
    if RegQueryDWordValue(HKCU, 'Software\IsleBar', 'CrashReports', Value) then begin
      if Value = 1 then
        WizardSelectTasks('crashreports')
      else
        WizardSelectTasks('!crashreports');
    end;
    // connected in settings after unticking it here: clicking through must not disconnect it (0 = connected there, 1 = the box is hidden)
    if RegQueryDWordValue(HKCU, 'Software\IsleBar', 'HooksOff', Value) and (Value = 0) then
      WizardSelectTasks('hooks');
  end;
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then
    Finished := True;
end;

// Setup stopped the bar and then gave up (disk full, a locked file, cancelled): start it again. After a one-click update nobody sees
// setup's own message, so the bar is told by a file and shows its "update failed" card (Updater.TellIfSetupFailed) — review 12-25.
procedure DeinitializeSetup;
var
  Code: Integer;
begin
  if BarStopped and not Finished then begin
    if IsRelaunch then
      SaveStringToFile(ExpandConstant('{localappdata}\IsleBar\update_failed.txt'), '{#AppVersion}', False);
    // through Explorer, like in [Run]: never as a child of setup, and not elevated
    if FileExists(BarFile) then
      Exec(ExpandConstant('{win}\explorer.exe'), '"' + BarFile + '"', '', SW_SHOWNORMAL, ewNoWait, Code);
  end;
end;
