; Gerado pelo script de distribuição. As duas edições atualizam a mesma instalação por usuário.
#define Product "MGRWhiteboard"
#ifdef Full
  #define Edition ""
#else
  #define Edition " Lite"
#endif
#define Website "https://github.com/YanGDBr/MGRWhiteboard"

[Setup]
AppId={{CF86487B-405A-40F7-91E2-FA1151E27296}
AppName={#Product}
AppVersion={#AppVersion}
AppVerName={#Product}{#Edition} {#AppVersion}
AppPublisher=YanGDBr
AppPublisherURL={#Website}
AppSupportURL={#Website}/issues
AppUpdatesURL={#Website}/releases
VersionInfoVersion={#AppVersion}.0
VersionInfoDescription={#Product}{#Edition}
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.22000
DefaultDirName={localappdata}\Programs\MGRWhiteboard
DisableDirPage=no
DisableProgramGroupPage=yes
UninstallDisplayIcon={app}\MGRWhiteboard.exe
SetupIconFile=..\assets\app-icon\mgrwhiteboard.ico
OutputDir={#Destination}
OutputBaseFilename={#BaseName}-Setup
WizardStyle=modern
Compression=lzma2/normal
SolidCompression=yes
ChangesAssociations=yes
AppMutex=MGRWhiteboard-{username}
CloseApplications=no
RestartApplications=no
ShowLanguageDialog=auto
#ifdef Full
InfoBeforeFile=Full.txt
#endif

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "brazilianportuguese"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"
Name: "spanish"; MessagesFile: "compiler:Languages\Spanish.isl"
Name: "german"; MessagesFile: "compiler:Languages\German.isl"
Name: "french"; MessagesFile: "compiler:Languages\French.isl"
Name: "japanese"; MessagesFile: "compiler:Languages\Japanese.isl"
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"
Name: "arabic"; MessagesFile: "compiler:Languages\Arabic.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#Payload}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

#ifndef Full
; Ao trocar da edição completa para a Lite, retire apenas os arquivos dos modelos distribuídos.
[InstallDelete]
Type: files; Name: "{app}\assets\models\second-opinion\ink2latex-r3\encoder.onnx"
Type: files; Name: "{app}\assets\models\second-opinion\ink2latex-r3\decoder.onnx"
Type: files; Name: "{app}\assets\models\second-opinion\ink2latex-r3\vocab.json"
Type: files; Name: "{app}\assets\models\second-opinion\screen2tex\encoder.int8.onnx"
Type: files; Name: "{app}\assets\models\second-opinion\screen2tex\decoder.int8.onnx"
Type: files; Name: "{app}\assets\models\second-opinion\screen2tex\student_onnx.json"
Type: files; Name: "{app}\assets\models\second-opinion\screen2tex\vocab.json"
Type: files; Name: "{app}\licenses\CC-BY-NC-SA-4.0.txt"
Type: files; Name: "{app}\Full.txt"
#endif

[Icons]
Name: "{userprograms}\MGRWhiteboard"; Filename: "{app}\MGRWhiteboard.exe"
Name: "{userdesktop}\MGRWhiteboard"; Filename: "{app}\MGRWhiteboard.exe"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Software\Classes\MGRWhiteboard.Board"; ValueType: string; ValueName: ""; ValueData: "MGRWhiteboard"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\MGRWhiteboard.Board\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: """{app}\board.ico"",0"
Root: HKCU; Subkey: "Software\Classes\MGRWhiteboard.Board\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\MGRWhiteboard.exe"" ""%1"""
Root: HKCU; Subkey: "Software\Classes\.mgrwb\OpenWithProgids"; ValueType: string; ValueName: "MGRWhiteboard.Board"; ValueData: ""; Flags: uninsdeletevalue uninsdeletekeyifempty
Root: HKCU; Subkey: "Software\Classes\.mgrwb"; ValueType: string; ValueName: ""; ValueData: "MGRWhiteboard.Board"; Flags: createvalueifdoesntexist uninsdeletekeyifempty

[Run]
Filename: "{app}\MGRWhiteboard.exe"; Description: "{cm:LaunchProgram,MGRWhiteboard}"; Flags: nowait postinstall skipifsilent

[Code]
procedure CurUninstallStepChanged(Step: TUninstallStep);
var
  ProgId: String;
begin
  if (Step = usUninstall) and RegQueryStringValue(HKCU, 'Software\Classes\.mgrwb', '', ProgId) and
    (ProgId = 'MGRWhiteboard.Board') then
    RegDeleteValue(HKCU, 'Software\Classes\.mgrwb', '');
end;
