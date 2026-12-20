#define AppName "Cytech Manpower"
#define AppVersion "1.1.1"
#define AppPublisher "Cytech Engineering"
#define ShellAppId "CytechEngineering.Manpower"
[Setup]
AppId={{C6B77E7D-6B73-4345-8F56-A95B6C8D2381}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher={#AppPublisher}
AppPublisherURL=https://cytechbd.com
DefaultDirName={localappdata}\Programs\Cytech Manpower
DefaultGroupName=Cytech Manpower
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\artifacts
OutputBaseFilename=CytechManpower-Setup-win-x64
SetupIconFile=..\src\Cytech.Manpower.Desktop\Assets\CytechManpower.ico
UninstallDisplayIcon={app}\CytechManpower.exe
UninstallDisplayName={#AppName}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
DisableProgramGroupPage=yes
CloseApplications=yes
RestartApplications=no
#ifdef ProductionSigning
SignTool=cytech
SignedUninstaller=yes
SignedUninstallerDir=..\artifacts\signing
#endif
[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Shortcuts:"
[Files]
Source: "..\artifacts\CytechManpower\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
[Icons]
Name: "{autoprograms}\Cytech Manpower"; Filename: "{app}\CytechManpower.exe"; AppUserModelID: "{#ShellAppId}"
Name: "{autodesktop}\Cytech Manpower"; Filename: "{app}\CytechManpower.exe"; Tasks: desktopicon; AppUserModelID: "{#ShellAppId}"
[Run]
Filename: "{app}\CytechManpower.exe"; Description: "Launch Cytech Manpower"; Flags: nowait postinstall skipifsilent
