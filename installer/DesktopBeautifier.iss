; DesktopBeautifier x64 安装脚本
; 先运行 scripts/Publish-DesktopBeautifierInstaller.ps1 生成 publish/DesktopBeautifier-win-x64。

#define AppName "Desktop Beautifier"
#define AppExeName "DesktopBeautifier.exe"
#ifndef AppVersion
#define AppVersion "1.0.0"
#endif
#define PublisherName "DesktopBeautifier"

[Setup]
AppId={{D7498E70-8D8F-4A4E-85EE-8D7D1438D8A2}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher={#PublisherName}
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
OutputDir=..\publish\installer
OutputBaseFilename=DesktopBeautifierSetup-{#AppVersion}-x64
SetupIconFile=..\src\DesktopBeautifier.App\Assets\AppIcon.ico
UninstallDisplayIcon={app}\{#AppExeName}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=admin

[Tasks]
Name: "desktopicon"; Description: "创建桌面快捷方式"; GroupDescription: "附加图标："; Flags: checkedonce

[Files]
Source: "..\publish\DesktopBeautifier-win-x64\{#AppExeName}"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExeName}"
Name: "{commondesktop}\{#AppName}"; Filename: "{app}\{#AppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExeName}"; Description: "启动 {#AppName}"; Flags: nowait postinstall skipifsilent
