; MiHomeWin Inno Setup 6 Installer Script
; Supports x64 self-contained WinUI 3 + .NET 10 deployment, per-user/all-users mode,
; and seamless silent in-place upgrades with /AUTORESTART.

#ifndef MyAppVersion
  #define MyAppVersion "1.0.0"
#endif

#ifndef MyNumericVersion
  #define MyNumericVersion "1.0.0.0"
#endif

#ifndef PublishDir
  #define PublishDir "..\publish\win-x64"
#endif

#ifndef OutputDir
  #define OutputDir "..\artifacts\installer"
#endif

#define MyAppName "米家 Windows 11"
#define MyAppEnglishName "MiHomeWin"
#define MyAppPublisher "MiHomeWin"
#define MyAppURL "https://github.com/lakakala/mi-home-win"
#define MyAppExeName "MiHomeWin.App.exe"

[Setup]
AppId={{D6E9C3B4-8A42-4F5A-9C1E-7B24A8F10E32}}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}/issues
AppUpdatesURL={#MyAppURL}/releases
VersionInfoVersion={#MyNumericVersion}
VersionInfoProductName={#MyAppEnglishName}
VersionInfoProductTextVersion={#MyAppVersion}
VersionInfoDescription={#MyAppName} 安装程序
DefaultDirName={autopf}\{#MyAppEnglishName}
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
DisableDirPage=auto
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
OutputDir={#OutputDir}
OutputBaseFilename=MiHomeWin-Setup-{#MyAppVersion}-win-x64
SetupIconFile=..\src\MiHomeWin.App\Assets\AppIcon.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
UninstallDisplayName={#MyAppName}
WizardStyle=modern
ShowLanguageDialog=auto
Compression=lzma2/ultra64
SolidCompression=yes
LZMAUseSeparateProcess=yes
CloseApplications=yes
CloseApplicationsFilter=*.exe
RestartApplications=no

[Languages]
Name: "chinesesimplified"; MessagesFile: "compiler:Default.isl,Languages\ChineseSimplified.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[CustomMessages]
chinesesimplified.CreateDesktopIcon=创建桌面快捷方式
chinesesimplified.AdditionalIcons=附加快捷方式：
chinesesimplified.LaunchApp=立即启动 {#MyAppName}
chinesesimplified.RemoveUserDataPrompt=是否同时删除本地保存的小米账号加密登录凭据与设备缓存（%LOCALAPPDATA%\MiHomeWin）？
english.CreateDesktopIcon=Create a desktop shortcut
english.AdditionalIcons=Additional shortcuts:
english.LaunchApp=Launch {#MyAppEnglishName}
english.RemoveUserDataPrompt=Do you also want to delete locally saved encrypted Xiaomi credentials and cache (%LOCALAPPDATA%\MiHomeWin)?

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; AppUserModelID: "MiHomeWin.App"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon; AppUserModelID: "MiHomeWin.App"

[Run]
; Normal interactive installation: optional launch checkbox on finish page
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchApp}"; Flags: nowait postinstall skipifsilent
; In-app auto-update (/SILENT /AUTORESTART): relaunch automatically after silent upgrade
Filename: "{app}\{#MyAppExeName}"; Flags: nowait skipifnotsilent; Check: ShouldAutoRestartAfterSilentUpdate

[Code]
function ShouldAutoRestartAfterSilentUpdate: Boolean;
var
  I: Integer;
begin
  Result := False;
  for I := 1 to ParamCount do
  begin
    if CompareText(ParamStr(I), '/AUTORESTART') = 0 then
    begin
      Result := True;
      Exit;
    end;
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  DataDir: string;
begin
  if (CurUninstallStep = usPostUninstall) and (not UninstallSilent) then
  begin
    DataDir := ExpandConstant('{localappdata}\MiHomeWin');
    if DirExists(DataDir) then
    begin
      if MsgBox(ExpandConstant('{cm:RemoveUserDataPrompt}'), mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES then
      begin
        DelTree(DataDir, True, True, True);
      end;
    end;
  end;
end;
