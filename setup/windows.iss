; Modern Turbo C++ setup wizard. Build with: setup\build-installer.ps1
#define AppName "Modern Turbo C++"
#define AppVersion "0.1.0"
#define Src "..\dist\win-x64-full"

[Setup]
AppId={{C6636199-9575-4AA2-AD54-99198BB169DD}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=Modern Turbo C++ project
DefaultDirName={autopf}\{#AppName}
DirExistsWarning=no
DisableDirPage=auto
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
AppMutex=ModernTurboCppIsOpen
OutputDir=..\dist
OutputBaseFilename=ModernTurboCpp-Setup-{#AppVersion}
SetupIconFile=..\Mtc.Ide\icon.ico
UninstallDisplayIcon={app}\ModernTurboCpp.exe
UninstallDisplayName={#AppName}
WizardStyle=modern
WizardImageFile=wizard-side.png
WizardSmallImageFile=wizard-small.png
DisableWelcomePage=no
InfoBeforeFile=before-install.txt
ChangesAssociations=yes
Compression=lzma2/max
SolidCompression=yes
VersionInfoVersion={#AppVersion}
VersionInfoDescription={#AppName} Setup

[Tasks]
Name: "desktopicon"; Description: "Create a &desktop shortcut"; Flags: unchecked
Name: "openwith"; Description: "Add {#AppName} to the ""Open with"" list for C and C++ files"
Name: "vscode"; Description: "Add the Turbo C++ extension to &VS Code"; Flags: unchecked; Check: HasVSCode

[InstallDelete]
Type: files; Name: "{app}\*.pdb"

[UninstallDelete]
Type: dirifempty; Name: "{app}"

[Files]
Source: "{#Src}\*"; DestDir: "{app}"; Excludes: "*.pdb"; Flags: ignoreversion recursesubdirs
Source: "..\README.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\dist\modern-turbo-cpp-{#AppVersion}.vsix"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\ModernTurboCpp.exe"; WorkingDir: "{app}"; Comment: "Turbo C++ style editor"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\ModernTurboCpp.exe"; WorkingDir: "{app}"; Tasks: desktopicon

[Registry]
Root: HKA; Subkey: "Software\Classes\ModernTurboCpp.source"; ValueType: string; ValueData: "C/C++ Source"; Flags: uninsdeletekey; Tasks: openwith
Root: HKA; Subkey: "Software\Classes\ModernTurboCpp.source\DefaultIcon"; ValueType: string; ValueData: """{app}\ModernTurboCpp.exe"",0"; Tasks: openwith
Root: HKA; Subkey: "Software\Classes\ModernTurboCpp.source\shell\open\command"; ValueType: string; ValueData: """{app}\ModernTurboCpp.exe"" ""%1"""; Tasks: openwith
Root: HKA; Subkey: "Software\Classes\Applications\ModernTurboCpp.exe"; ValueType: string; ValueName: "FriendlyAppName"; ValueData: "{#AppName}"; Flags: uninsdeletekey; Tasks: openwith
Root: HKA; Subkey: "Software\Classes\Applications\ModernTurboCpp.exe\shell\open\command"; ValueType: string; ValueData: """{app}\ModernTurboCpp.exe"" ""%1"""; Tasks: openwith
Root: HKA; Subkey: "Software\Classes\.cpp\OpenWithProgids"; ValueType: string; ValueName: "ModernTurboCpp.source"; ValueData: ""; Flags: uninsdeletevalue; Tasks: openwith
Root: HKA; Subkey: "Software\Classes\.c\OpenWithProgids"; ValueType: string; ValueName: "ModernTurboCpp.source"; ValueData: ""; Flags: uninsdeletevalue; Tasks: openwith
Root: HKA; Subkey: "Software\Classes\.h\OpenWithProgids"; ValueType: string; ValueName: "ModernTurboCpp.source"; ValueData: ""; Flags: uninsdeletevalue; Tasks: openwith
Root: HKA; Subkey: "Software\ModernTurboCpp"; Flags: uninsdeletekeyifempty; Tasks: openwith
Root: HKA; Subkey: "Software\ModernTurboCpp\Capabilities"; ValueType: string; ValueName: "ApplicationName"; ValueData: "{#AppName}"; Flags: uninsdeletekey; Tasks: openwith
Root: HKA; Subkey: "Software\ModernTurboCpp\Capabilities"; ValueType: string; ValueName: "ApplicationDescription"; ValueData: "Turbo C++ style editor"; Tasks: openwith
Root: HKA; Subkey: "Software\ModernTurboCpp\Capabilities\FileAssociations"; ValueType: string; ValueName: ".cpp"; ValueData: "ModernTurboCpp.source"; Tasks: openwith
Root: HKA; Subkey: "Software\ModernTurboCpp\Capabilities\FileAssociations"; ValueType: string; ValueName: ".c"; ValueData: "ModernTurboCpp.source"; Tasks: openwith
Root: HKA; Subkey: "Software\ModernTurboCpp\Capabilities\FileAssociations"; ValueType: string; ValueName: ".h"; ValueData: "ModernTurboCpp.source"; Tasks: openwith
Root: HKA; Subkey: "Software\RegisteredApplications"; ValueType: string; ValueName: "{#AppName}"; ValueData: "Software\ModernTurboCpp\Capabilities"; Flags: uninsdeletevalue; Tasks: openwith

[Run]
Filename: "{code:VSCodePath}"; Parameters: "--install-extension ""{app}\modern-turbo-cpp-{#AppVersion}.vsix"" --force"; StatusMsg: "Adding the extension to VS Code..."; Flags: runhidden; Tasks: vscode
Filename: "https://dosbox-x.com/"; Description: "Get DOSBox-X (needed to run programs)"; Flags: shellexec postinstall skipifsilent nowait; Check: NeedsDosBox
Filename: "{app}\ModernTurboCpp.exe"; Description: "Open {#AppName}"; Flags: postinstall skipifsilent nowait

[Code]
function VSCodePath(Param: String): String;
begin
  Result := ExpandConstant('{localappdata}\Programs\Microsoft VS Code\bin\code.cmd');
  if not FileExists(Result) then Result := ExpandConstant('{commonpf64}\Microsoft VS Code\bin\code.cmd');
end;

function HasVSCode: Boolean;
begin
  Result := FileExists(VSCodePath(''));
end;

function NeedsDosBox: Boolean;
begin
  Result := not (FileExists('C:\DOSBox-X\dosbox-x.exe') or FileExists(ExpandConstant('{commonpf64}\DOSBox-X\dosbox-x.exe')));
end;

procedure CurUninstallStepChanged(Step: TUninstallStep);
var Data: String;
begin
  Data := ExpandConstant('{localappdata}\ModernTurboCpp');
  if (Step = usPostUninstall) and DirExists(Data) then
    if SuppressibleMsgBox('Also remove your imported copy of Turbo C++ 3.0 and the app settings?' + #13#10#13#10 +
      'Your own programs are kept either way.', mbConfirmation, MB_YESNO or MB_DEFBUTTON2, IDNO) = IDYES then
      DelTree(Data, True, True, True);
end;
