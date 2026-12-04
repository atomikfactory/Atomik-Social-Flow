; Atomik Social Flow - Inno Setup script (Inno Setup 6.3 or later).
;
; Normally compiled by tools/build-installer.ps1, which publishes the app first and passes the
; defines below on the ISCC command line. To compile by hand after a `dotnet publish` into
; artifacts\publish\win-x64:
;
;   ISCC.exe /DAppVersion=0.1.0 /DAppFileVersion=0.1.0.0 installer\AtomikSocialFlow.iss
;
; What the installer does:
;   - installs the self-contained, unpackaged win-x64 publish output per user (no admin rights,
;     %LOCALAPPDATA%\Programs\Atomik Social Flow); an all-users install is offered when the
;     setup is run elevated or with /ALLUSERS;
;   - creates a Start Menu shortcut (desktop shortcut optional);
;   - on upgrade, silently removes the previously installed version first so stale files never
;     linger next to the new ones (user data is untouched);
;   - on uninstall, asks whether to also delete %LOCALAPPDATA%\AtomikSocialFlow (settings, music
;     catalog, logs, diagnostics bundles). Default: keep. Silent uninstall keeps it unless
;     /REMOVEDATA=1 is passed.
;
; It never touches adb, Android SDK components, PATH, or any system setting.

#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#ifndef AppFileVersion
  #define AppFileVersion "0.0.0.0"
#endif
#ifndef PublishDir
  #define PublishDir "..\artifacts\publish\win-x64"
#endif
#ifndef OutputDir
  #define OutputDir "..\artifacts\installer"
#endif

#define AppName "Atomik Social Flow"
#define AppExeName "AtomikSocialFlow.App.exe"
#define AppPublisher "Atomik Social Flow contributors"
; Stable identity of this application for Windows' Apps list and for upgrade detection. Never
; change it, or upgrades will install side by side instead of replacing the previous version.
#define AppGuid "92CE997B-E428-45E1-8C0F-36C5D9ADAEAC"
; Must match AppDataPaths in src/AtomikSocialFlow.Infrastructure.
#define DataFolderName "AtomikSocialFlow"

[Setup]
AppId={{{#AppGuid}}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher={#AppPublisher}
AppCopyright=Copyright (c) {#AppPublisher}
VersionInfoVersion={#AppFileVersion}
VersionInfoProductTextVersion={#AppVersion}
VersionInfoDescription={#AppName} Setup
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog commandline
UsePreviousLanguage=no
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
; Windows 10 1809 (build 17763) is the app's TargetPlatformMinVersion.
MinVersion=10.0.17763
LicenseFile=..\LICENSE
OutputDir={#OutputDir}
OutputBaseFilename=AtomikSocialFlow-{#AppVersion}-win-x64-Setup
Compression=lzma2/max
SolidCompression=yes
LZMAUseSeparateProcess=yes
LZMANumBlockThreads=4
WizardStyle=modern
UninstallDisplayIcon={app}\{#AppExeName}
UninstallDisplayName={#AppName}
CloseApplications=yes
RestartApplications=no
SetupMutex=AtomikSocialFlowSetupMutex
#ifdef SignTool
SignTool={#SignTool}
SignedUninstaller=yes
#endif

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "french"; MessagesFile: "compiler:Languages\French.isl"

[CustomMessages]
english.RemoveDataPrompt=Do you also want to delete your Atomik Social Flow data?%n%n%1%n%nIt holds your settings, music catalog, logs and diagnostics bundles (which can contain screenshots of your phone). Choose No to keep it for a later reinstall.
french.RemoveDataPrompt=Voulez-vous aussi supprimer vos données Atomik Social Flow ?%n%n%1%n%nCe dossier contient vos paramètres, votre catalogue musical, les journaux et les rapports de diagnostic (qui peuvent contenir des captures d'écran de votre téléphone). Choisissez Non pour les conserver en vue d'une réinstallation.
english.PreviousUninstallFailed=The previously installed version of Atomik Social Flow could not be removed (%1).%n%nUninstall it from Settings > Apps, then run this setup again.
french.PreviousUninstallFailed=La version précédente d'Atomik Social Flow n'a pas pu être désinstallée (%1).%n%nDésinstallez-la depuis Paramètres > Applications, puis relancez cet installateur.

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
; Everything `dotnet publish` produced, minus the XML documentation files the analyzers generate
; (GenerateDocumentationFile=true); .pdb files are kept so logged stack traces carry line numbers.
Source: "{#PublishDir}\*"; DestDir: "{app}"; Excludes: "AtomikSocialFlow.*.xml"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\LICENSE"; DestDir: "{app}"; DestName: "LICENSE.txt"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExeName}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(AppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent

[Code]

const
  UninstallRegistryKey = 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{' + '{#AppGuid}' + '}_is1';

{ Finds the uninstaller of an already installed version, whether it was installed for the
  current user or for all users. }
function TryGetPreviousUninstaller(var Uninstaller: String): Boolean;
begin
  Result := RegQueryStringValue(HKCU, UninstallRegistryKey, 'UninstallString', Uninstaller)
    or RegQueryStringValue(HKLM, UninstallRegistryKey, 'UninstallString', Uninstaller);
  if Result then
    Uninstaller := RemoveQuotes(Uninstaller);
end;

{ The uninstaller copies itself to a temporary location and the original process exits before
  the removal is complete, so Exec's wait is not enough on its own: also wait (bounded) for the
  uninstaller executable to disappear. }
procedure WaitForUninstallerToFinish(const Uninstaller: String);
var
  Elapsed: Integer;
begin
  Elapsed := 0;
  while FileExists(Uninstaller) and (Elapsed < 60000) do
  begin
    Sleep(250);
    Elapsed := Elapsed + 250;
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Uninstaller: String;
  ResultCode: Integer;
begin
  Result := '';
  if not TryGetPreviousUninstaller(Uninstaller) then
    Exit;
  if not FileExists(Uninstaller) then
  begin
    Log('Previous installation registered but its uninstaller is missing: ' + Uninstaller);
    Exit;
  end;
  Log('Removing the previously installed version with ' + Uninstaller);
  if not Exec(Uninstaller, '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART', '', SW_HIDE, ewWaitUntilTerminated, ResultCode) then
    Result := FmtMessage(CustomMessage('PreviousUninstallFailed'), [SysErrorMessage(ResultCode)])
  else if ResultCode <> 0 then
    Result := FmtMessage(CustomMessage('PreviousUninstallFailed'), ['exit code ' + IntToStr(ResultCode)])
  else
    WaitForUninstallerToFinish(Uninstaller);
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  DataDir: String;
  RemoveData: Boolean;
begin
  if CurUninstallStep <> usPostUninstall then
    Exit;
  DataDir := ExpandConstant('{localappdata}\{#DataFolderName}');
  if not DirExists(DataDir) then
    Exit;
  if UninstallSilent then
    RemoveData := ExpandConstant('{param:REMOVEDATA|0}') = '1'
  else
    RemoveData := MsgBox(FmtMessage(CustomMessage('RemoveDataPrompt'), [DataDir]),
      mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES;
  if not RemoveData then
  begin
    Log('Keeping user data in ' + DataDir);
    Exit;
  end;
  Log('Deleting user data in ' + DataDir);
  if not DelTree(DataDir, True, True, True) then
    Log('Some files under ' + DataDir + ' could not be deleted.');
end;
