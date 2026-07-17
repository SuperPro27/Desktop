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
CloseApplications=no
RestartApplications=no

[Tasks]
Name: "desktopicon"; Description: "创建桌面快捷方式"; GroupDescription: "附加图标："; Flags: checkedonce

[Files]
Source: "..\publish\DesktopBeautifier-win-x64\{#AppExeName}"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\publish\DesktopBeautifier-win-x64\native\*"; DestDir: "{app}\native"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExeName}"
Name: "{commondesktop}\{#AppName}"; Filename: "{app}\{#AppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExeName}"; Description: "启动 {#AppName}"; Flags: nowait postinstall skipifsilent

[Code]
procedure RunHidden(FileName: String; Parameters: String; WaitForExit: Boolean);
var
  ResultCode: Integer;
  WaitMode: TExecWait;
begin
  if WaitForExit then
    WaitMode := ewWaitUntilTerminated
  else
    WaitMode := ewNoWait;

  Exec(FileName, Parameters, '', SW_HIDE, WaitMode, ResultCode);
end;

procedure StopProcess(ImageName: String);
begin
  RunHidden(ExpandConstant('{sys}\taskkill.exe'), '/IM "' + ImageName + '" /F /T', True);
end;

function InstalledTaskbarTapExists(): Boolean;
begin
  Result := FileExists(ExpandConstant('{app}\native\TaskbarTap.dll')) or
    FileExists(ExpandConstant('{app}\native\DesktopFenceTap.dll'));
end;

procedure RestartExplorerIfTaskbarTapExists();
var
  ResultCode: Integer;
begin
  if not InstalledTaskbarTapExists() then
    exit;

  Log('Restart Explorer to release pinned native Tap modules before install/uninstall.');
  RunHidden(ExpandConstant('{sys}\taskkill.exe'), '/IM explorer.exe /F', True);
  Sleep(2000);
  Exec(ExpandConstant('{win}\explorer.exe'), '', '', SW_SHOWNORMAL, ewNoWait, ResultCode);
  Sleep(3000);
end;

procedure PrepareDesktopBeautifierFiles();
begin
  StopProcess('{#AppExeName}');
  StopProcess('TaskbarTapHost.exe');
  StopProcess('DesktopFenceTapHost.exe');
  RestartExplorerIfTaskbarTapExists();
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  PrepareDesktopBeautifierFiles();
  Result := '';
end;

function InitializeUninstall(): Boolean;
begin
  PrepareDesktopBeautifierFiles();
  Result := True;
end;
