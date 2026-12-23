; ZerkiWatch 8 installer (Inno Setup 6) - the C# / WinUI 3 version. Built by .github/workflows/build-app.yml:
;   ISCC.exe /DAppVer=8.0.0 /DPublishDir=<folder made by dotnet publish> tools\installer\ZerkiWatchApp.iss  ->  dist-setup\ZerkiWatch-8-Setup.exe
; It copies the published folder (self-contained: nothing else has to be installed), makes the shortcuts and registers the uninstaller.
; Another AppId and another folder than the installer of the PowerShell version, so that both can be installed side by side while the new one is tried.
#ifndef AppVer
  #define AppVer "0.0.0"
#endif
#ifndef PublishDir
  #define PublishDir "..\..\publish"
#endif

[Setup]
AppId={{1BFA22AC-E561-49B7-8946-655FFB0FEC1B}
AppName=ZerkiWatch 8
AppVersion={#AppVer}
AppPublisher=zerkino
AppPublisherURL=https://github.com/zerkino/ZerkiWatch
AppSupportURL=https://github.com/zerkino/ZerkiWatch/issues
AppUpdatesURL=https://github.com/zerkino/ZerkiWatch/releases
DefaultDirName={autopf}\ZerkiWatch 8
DefaultGroupName=ZerkiWatch 8
DisableProgramGroupPage=yes
PrivilegesRequired=admin
MinVersion=10.0.17763
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\..\dist-setup
OutputBaseFilename=ZerkiWatch-8-Setup
SetupIconFile=..\..\ZerkiWatch.ico
UninstallDisplayIcon={app}\ZerkiWatch.exe
LicenseFile=..\..\LICENSE
Compression=lzma2/max
SolidCompression=yes
LZMAUseSeparateProcess=yes
LZMANumBlockThreads=4
WizardStyle=modern
; the language of Windows is used when Setup has it (no question to answer first); the language box only shows up for another language
ShowLanguageDialog=auto
; a running ZerkiWatch is closed by PrepareToInstall below (it stays near the clock when its window is closed, so the usual "close the applications" would not reach it)
CloseApplications=no

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "fr"; MessagesFile: "compiler:Languages\French.isl"
Name: "es"; MessagesFile: "compiler:Languages\Spanish.isl"
Name: "de"; MessagesFile: "compiler:Languages\German.isl"
Name: "it"; MessagesFile: "compiler:Languages\Italian.isl"
Name: "pt"; MessagesFile: "compiler:Languages\Portuguese.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Excludes: "*.pdb"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\..\LICENSE"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\..\README.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\..\README.fr.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "cleanup-app.ps1"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\ZerkiWatch 8"; Filename: "{app}\ZerkiWatch.exe"
Name: "{autodesktop}\ZerkiWatch 8"; Filename: "{app}\ZerkiWatch.exe"; Tasks: desktopicon

[Run]
; runascurrentuser: Setup is administrator already and the program asks for that too (its manifest says requireAdministrator). Without this flag the box of the last page starts the program
; with the rights of the person who double-clicked Setup (no administrator rights) and Windows refuses it: "CreateProcess failed; code 740".
; The silent test passes /LAUNCH=1 (and /APPARGS="--demo ..." for the program), see LaunchAfterInstall below.
Filename: "{app}\ZerkiWatch.exe"; Parameters: "{param:APPARGS|}"; Description: "{cm:LaunchProgram,ZerkiWatch 8}"; Flags: nowait postinstall runascurrentuser; Check: LaunchAfterInstall

[Code]
// The box of the last page decides. A silent install (an update, a deployment) never opens a window by itself, unless /LAUNCH=1 is given (the automatic test does).
function LaunchAfterInstall: Boolean;
begin
  Result := (not WizardSilent) or (ExpandConstant('{param:LAUNCH|0}') = '1');
end;

// True when the PowerShell version of ZerkiWatch is installed too (its installer has another AppId): what both versions share is then left alone.
function OldVersionInstalled: Boolean;
begin
  Result := RegKeyExists(HKLM, 'SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{6F1D2B7A-3C54-4E0B-9B35-5A2E7C9D1F40}_is1');
end;

// Close the ZerkiWatch that runs from the folder we are about to fill (and only that one: the PowerShell version has a ZerkiWatch.exe too, in its own folder).
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  rc: Integer;
begin
  Exec('powershell.exe', '-NoProfile -ExecutionPolicy Bypass -Command "Get-Process -Name ZerkiWatch -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq ''' + ExpandConstant('{app}\ZerkiWatch.exe') + ''' } | Stop-Process -Force; Start-Sleep -Milliseconds 700"', '', SW_HIDE, ewWaitUntilTerminated, rc);
  Result := '';
end;

// Before the files are removed: put Internet back and remove what the program added to Windows (rules of the firewall, start-up task, certificates).
// What the person recorded (history, settings, log in %APPDATA%\ZerkiWatch) is kept.
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  rc: Integer;
  args: String;
begin
  if CurUninstallStep = usUninstall then
  begin
    args := '-NoProfile -ExecutionPolicy Bypass -File "' + ExpandConstant('{app}\cleanup-app.ps1') + '" -AppDir "' + ExpandConstant('{app}') + '"';
    if OldVersionInstalled then args := args + ' -KeepShared';
    Exec('powershell.exe', args, '', SW_HIDE, ewWaitUntilTerminated, rc);
  end;
end;
