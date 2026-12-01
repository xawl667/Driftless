; Installateur de Driftless (Inno Setup 6.7+).
; Construit par build.ps1 :  ISCC.exe /DAppVersion=x.y.z installer\Driftless.iss  ->  dist\Driftless-Setup-x.y.z.exe
;
; Installation pour l'utilisateur courant (aucun droit administrateur) dans %LOCALAPPDATA%\Programs\Driftless :
; la mise à jour automatique de Driftless peut ainsi remplacer l'exe elle-même.

#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif

[Setup]
; identifiant fixe : ne jamais le changer (sinon Windows verrait une autre application)
AppId={{7D3A1C52-8E4B-4F2A-9C61-2B5D0E7F4A18}
AppName=Driftless
AppVersion={#AppVersion}
AppVerName=Driftless {#AppVersion}
AppPublisher=Driftless
AppPublisherURL=https://github.com/xawl667/Driftless
AppSupportURL=https://github.com/xawl667/Driftless/issues
AppUpdatesURL=https://github.com/xawl667/Driftless/releases
VersionInfoVersion={#AppVersion}
VersionInfoDescription=Installation de Driftless

PrivilegesRequired=lowest
DefaultDirName={autopf}\Driftless
DisableProgramGroupPage=yes
DisableDirPage=auto
DisableWelcomePage=no
UninstallDisplayIcon={app}\Driftless.exe
UninstallDisplayName=Driftless
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763

OutputDir=..\dist
OutputBaseFilename=Driftless-Setup-{#AppVersion}
SetupIconFile=..\src\Driftless\Assets\icon.ico
Compression=lzma2/ultra64
SolidCompression=yes
LZMAUseSeparateProcess=yes

; même allure que l'app : style moderne, clair ou sombre selon Windows, couleurs de Driftless
WizardStyle=modern dynamic
WizardBackColor=#f6f6f7
WizardBackColorDynamicDark=#111113
WizardImageFile=wizard-100.bmp,wizard-150.bmp,wizard-200.bmp
WizardImageFileDynamicDark=wizard-100.bmp,wizard-150.bmp,wizard-200.bmp
WizardSmallImageFile=small-100.bmp,small-150.bmp,small-200.bmp
WizardSmallImageFileDynamicDark=small-dark-100.bmp,small-dark-150.bmp,small-dark-200.bmp
ShowLanguageDialog=auto

[Languages]
Name: "fr"; MessagesFile: "compiler:Languages\French.isl"
Name: "en"; MessagesFile: "compiler:Default.isl"

[CustomMessages]
fr.LaunchDriftless=Lancer Driftless
en.LaunchDriftless=Launch Driftless

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
Source: "..\dist\Driftless.exe"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
; directement dans la liste du menu Démarrer (pas de dossier pour un seul raccourci)
Name: "{autoprograms}\Driftless"; Filename: "{app}\Driftless.exe"
Name: "{autodesktop}\Driftless"; Filename: "{app}\Driftless.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\Driftless.exe"; Description: "{cm:LaunchDriftless}"; Flags: nowait postinstall skipifsilent

[UninstallRun]
; quitte proprement l'instance ouverte (HidHide restauré, manettes virtuelles retirées) avant de supprimer les fichiers
Filename: "{app}\Driftless.exe"; Parameters: "--quit"; RunOnceId: "QuitDriftless"; Flags: runhidden waituntilterminated skipifdoesntexist

[Registry]
; « Lancer avec Windows » est réglé dans l'app : on retire seulement l'entrée à la désinstallation
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "Driftless"; Flags: uninsdeletevalue dontcreatekey

[Code]
// Driftless ouvert (où qu'il soit) : on lui demande de quitter proprement avant de remplacer l'exe.
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  ResultCode: Integer;
begin
  Result := '';
  if CheckForMutexes('Driftless.SingleInstance') then
  begin
    ExtractTemporaryFile('Driftless.exe');
    Exec(ExpandConstant('{tmp}\Driftless.exe'), '--quit', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  end;
end;
