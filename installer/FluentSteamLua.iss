; 傻瓜式安装包：自包含 .NET 8 桌面运行时 + VC++ 运行库 DLL，默认一路「下一步」即可完成，
; 同时允许自定义安装目录（选择受保护目录时会提示改选用户可写路径）。
; 构建：dotnet publish ... --self-contained true -o publish/installer
;       powershell -NoProfile -ExecutionPolicy Bypass -File installer\copy-vc-runtime.ps1 -TargetDir publish/installer
;       ISCC.exe /DAppVersion=x.y.z installer\FluentSteamLua.iss

#define AppName "Fluent Steam Lua"
#ifndef AppVersion
  #define AppVersion "2.0.0"
#endif
#define AppExe "Fluent Steam Lua.exe"
#define SourceDir "..\publish\installer"

[Setup]
AppId={{8F6B3C21-9E4A-4D77-B2D1-6C5A9E0F3B18}}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher=Fluent Steam Lua
; 安装到当前用户目录，无需管理员权限、不弹 UAC
DefaultDirName={localappdata}\Programs\{#AppName}
DefaultGroupName={#AppName}
DisableDirPage=no
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=commandline
OutputDir=..\publish\installer-output
OutputBaseFilename=Fluent-Steam-Lua-{#AppVersion}-Setup
SetupIconFile=..\Assets\app.ico
UninstallDisplayIcon={app}\{#AppExe}
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible

[Languages]
Name: "chinesesimplified"; MessagesFile: "compiler:Languages\ChineseSimplified.isl"

[Tasks]
Name: "desktopicon"; Description: "创建桌面快捷方式"; GroupDescription: "快捷方式:"

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{group}\卸载 {#AppName}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExe}"; Description: "立即运行 {#AppName}"; Flags: nowait postinstall skipifsilent unchecked

[Code]
// 安装到当前用户目录时无需管理员权限；若用户手选了 C:\Program Files 等受保护目录，
// 提前检查写权限并给出明确提示，而不是等文件复制阶段报含糊的 Access denied。
function IsDirWritable(const Dir: string): Boolean;
var
  TmpFile: string;
  FS: TFileStream;
begin
  Result := False;
  if not DirExists(Dir) then
  begin
    try
      if not ForceDirectories(Dir) then
        Exit;
    except
      Exit;
    end;
  end;
  TmpFile := AddBackslash(Dir) + 'iscc_write_test.tmp';
  try
    FS := TFileStream.Create(TmpFile, fmCreate);
    try
      Result := True;
    finally
      FS.Free;
    end;
    DeleteFile(TmpFile);
  except
    DeleteFile(TmpFile);
    Result := False;
  end;
end;

function NextButtonClick(CurPageID: Integer): Boolean;
begin
  Result := True;
  if CurPageID = wpSelectDir then
  begin
    if not IsDirWritable(ExpandConstant('{app}')) then
    begin
      MsgBox('所选目录没有写入权限，请改选当前用户有权限的目录（例如 %LOCALAPPDATA%\Programs\Fluent Steam Lua），或以管理员身份重新运行安装程序。', mbError, MB_OK);
      Result := False;
    end;
  end;
end;
