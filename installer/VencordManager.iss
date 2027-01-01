; Installateur de Vencord Manager (Inno Setup 6.1 ou plus récent).
; Installation par utilisateur, sans droits administrateur : l'application peut ensuite
; remplacer son propre exécutable lors des mises à jour automatiques.
; Compilation : ISCC.exe /DAppVersion=1.0.1 installer\VencordManager.iss

#define AppName "Vencord Manager"
#define AppExeName "VencordManager.exe"
#ifndef AppExe
  #define AppExe "..\VencordManager.exe"
#endif
#ifndef AppVersion
  #define AppVersion GetVersionNumbersString(AppExe)
#endif
#define ReleasesUrl "https://github.com/smehk/vencord-manager-downloads/releases"

[Setup]
; Ne jamais changer AppId : il relie les installations, mises à jour et désinstallations.
AppId={{6DFA8655-0854-49B0-815B-5EF67DE6D489}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=smehk
AppPublisherURL={#ReleasesUrl}
AppSupportURL={#ReleasesUrl}
AppUpdatesURL={#ReleasesUrl}/latest
DefaultDirName={autopf}\{#AppName}
DisableDirPage=yes
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
MinVersion=10.0
CloseApplications=yes
RestartApplications=no
UninstallDisplayName={#AppName}
UninstallDisplayIcon={app}\{#AppExeName}
SetupIconFile=VencordManager.ico
OutputDir=..\dist
OutputBaseFilename=VencordManagerSetup
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
VersionInfoVersion={#AppVersion}
VersionInfoProductName={#AppName}
VersionInfoDescription=Installateur de {#AppName}

[Languages]
Name: "french"; MessagesFile: "compiler:Languages\French.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "turkish"; MessagesFile: "compiler:Languages\Turkish.isl"

[CustomMessages]
french.WebView2Missing=Le composant Microsoft Edge WebView2 (utilisé pour les effets animés) va être installé.
english.WebView2Missing=The Microsoft Edge WebView2 component (used for animated effects) will be installed.
turkish.WebView2Missing=Microsoft Edge WebView2 bileşeni (animasyonlu efektler için) yüklenecek.
french.WebView2Failed=Microsoft Edge WebView2 n'a pas pu être installé. Vencord Manager fonctionnera quand même, mais sans les effets animés. Tu peux l'installer plus tard depuis le site de Microsoft.
english.WebView2Failed=Microsoft Edge WebView2 could not be installed. Vencord Manager will still work, without animated effects. You can install it later from Microsoft's website.
turkish.WebView2Failed=Microsoft Edge WebView2 yüklenemedi. Vencord Manager yine de çalışır, ancak animasyonlu efektler olmadan. Daha sonra Microsoft'un sitesinden yükleyebilirsin.

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
Source: "{#AppExe}"; DestDir: "{app}"; DestName: "{#AppExeName}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExeName}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExeName}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
; Caches recréés automatiquement. Les réglages (preferences.txt) et le dossier Vencord sont conservés.
Type: filesandordirs; Name: "{localappdata}\VencordLauncher\effects-sdk"
Type: filesandordirs; Name: "{localappdata}\VencordLauncher\effects-browser"
Type: filesandordirs; Name: "{localappdata}\VencordLauncher\installer"

[Code]
const
  WebView2Url = 'https://go.microsoft.com/fwlink/p/?LinkId=2124703';
  WebView2Key = 'Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}';

var
  DownloadPage: TDownloadWizardPage;
  InstallWebView2: Boolean;

function HasRuntime(Root: Integer; Key: String): Boolean;
var
  Version: String;
begin
  Result := RegQueryStringValue(Root, Key, 'pv', Version) and (Version <> '') and (Version <> '0.0.0.0');
end;

// Emplacements documentés par Microsoft pour le runtime Evergreen (machine 64/32 bits, puis utilisateur).
function WebView2Installed: Boolean;
begin
  Result := HasRuntime(HKLM, 'SOFTWARE\WOW6432Node\' + WebView2Key) or
    HasRuntime(HKLM, 'SOFTWARE\' + WebView2Key) or
    HasRuntime(HKCU, 'Software\' + WebView2Key);
end;

procedure InitializeWizard;
begin
  DownloadPage := CreateDownloadPage(SetupMessage(msgWizardPreparing), CustomMessage('WebView2Missing'), nil);
end;

function NextButtonClick(CurPageID: Integer): Boolean;
begin
  Result := True;
  if (CurPageID <> wpReady) or WebView2Installed then Exit;
  DownloadPage.Clear;
  DownloadPage.Add(WebView2Url, 'MicrosoftEdgeWebview2Setup.exe', '');
  DownloadPage.Show;
  try
    try
      DownloadPage.Download;
      InstallWebView2 := True;
    except
      // Sans WebView2, l'application fonctionne quand même : on poursuit l'installation.
      if not DownloadPage.AbortedByUser then
        SuppressibleMsgBox(CustomMessage('WebView2Failed'), mbInformation, MB_OK, IDOK);
    end;
  finally
    DownloadPage.Hide;
  end;
end;

// Le programme téléchargé n'est lancé que s'il est signé par Microsoft.
function SignedByMicrosoft(FileName: String): Boolean;
var
  ResultCode: Integer;
begin
  StringChangeEx(FileName, '''', '''''', True);
  Result := Exec(ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe'),
    '-NoProfile -NonInteractive -Command "$s = Get-AuthenticodeSignature -LiteralPath ''' + FileName +
    '''; if ($s.Status -eq ''Valid'' -and $s.SignerCertificate.Subject -match ''O=Microsoft Corporation'') { exit 0 }; exit 1"',
    '', SW_HIDE, ewWaitUntilTerminated, ResultCode) and (ResultCode = 0);
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  ResultCode: Integer;
begin
  if (CurStep <> ssPostInstall) or not InstallWebView2 then Exit;
  if not SignedByMicrosoft(ExpandConstant('{tmp}\MicrosoftEdgeWebview2Setup.exe')) or
    not Exec(ExpandConstant('{tmp}\MicrosoftEdgeWebview2Setup.exe'), '/silent /install', '', SW_HIDE,
    ewWaitUntilTerminated, ResultCode) or ((ResultCode <> 0) and not WebView2Installed) then
    SuppressibleMsgBox(CustomMessage('WebView2Failed'), mbInformation, MB_OK, IDOK);
end;
