#ifndef AppVersion
  #error AppVersion must be supplied by Build-Installer.ps1
#endif
#ifndef PayloadDir
  #error PayloadDir must point at a verified Unity Windows build
#endif
#ifndef ReleaseDir
  #error ReleaseDir must be supplied
#endif
#ifndef WebView2Bootstrapper
  #error WebView2Bootstrapper must point at the Microsoft-signed bootstrapper verified by Build-Installer.ps1
#endif
#ifndef WebView2BootstrapperSha256
  #error WebView2BootstrapperSha256 must be supplied by Build-Installer.ps1
#endif

[Setup]
AppId={{B6B2A45A-E5B3-49E9-8DB5-974C40B75963}
AppName=ControlLab Unity
AppVersion={#AppVersion}
AppPublisher=ControlLab
AppPublisherURL=https://github.com/Herd1s/Control_study
DefaultDirName={localappdata}\Programs\ControlLabUnity
DefaultGroupName=ControlLab Unity
PrivilegesRequired=lowest
UsePreviousAppDir=yes
UsePreviousGroup=yes
UsePreviousTasks=yes
DisableDirPage=auto
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
CloseApplications=yes
CloseApplicationsFilter=ControlLab Unity.exe,UnityPlayer.dll
RestartApplications=no
OutputDir={#ReleaseDir}
OutputBaseFilename=ControlLab-Unity-Setup-{#AppVersion}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
SetupIconFile=..\..\Branding\ControlLab.ico
UninstallDisplayIcon={app}\ControlLab Unity.exe
SetupLogging=yes
; User profiles live under LocalLow\ControlLab\ControlLab Unity, never under {app}.

[Tasks]
Name: "desktopicon"; Description: "创建桌面快捷方式"

[Files]
; Keep this before the solid-compressed payload so prerequisite extraction is quick.
Source: "{#WebView2Bootstrapper}"; DestName: "MicrosoftEdgeWebview2Setup.exe"; Flags: dontcopy
Source: "{#PayloadDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\ControlLab Unity"; Filename: "{app}\ControlLab Unity.exe"; WorkingDir: "{app}"
Name: "{userdesktop}\ControlLab Unity"; Filename: "{app}\ControlLab Unity.exe"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
; In-app updates restart once in ssDone, after saving the installation marker.
Filename: "{app}\ControlLab Unity.exe"; Parameters: "{code:RestartArguments}"; WorkingDir: "{app}"; Description: "安装完成后启动软件"; Flags: nowait postinstall skipifsilent; Check: OfferLaunch

[UninstallDelete]
Type: files; Name: "{app}\installation.json"

[Code]
const
  SYNCHRONIZE = $00100000;
  WAIT_OBJECT_0 = 0;
  WAIT_TIMEOUT = $00000102;
  ERROR_INVALID_PARAMETER = 87;

function OpenProcess(Access: LongWord; InheritHandle: Boolean; ProcessId: LongWord): THandle;
  external 'OpenProcess@kernel32.dll stdcall';
function WaitForSingleObject(Handle: THandle; Milliseconds: LongWord): LongWord;
  external 'WaitForSingleObject@kernel32.dll stdcall';
function CloseHandle(Handle: THandle): Boolean;
  external 'CloseHandle@kernel32.dll stdcall';

var
  RestartRequested: Boolean;
  RestartProfile: String;
  WebView2Verified: Boolean;

function ValidRuntimeVersion(Value: String): Boolean;
var
  Index, Parts, Number: Integer;
  Segment: String;
  NonZero: Boolean;
begin
  Result := False;
  Parts := 0;
  Segment := '';
  NonZero := False;
  for Index := 1 to Length(Value) + 1 do begin
    if (Index > Length(Value)) or (Value[Index] = '.') then begin
      if (Length(Segment) = 0) or (Length(Segment) > 5) then Exit;
      Number := StrToIntDef(Segment, -1);
      if (Number < 0) or (Number > 65535) then Exit;
      if Number > 0 then NonZero := True;
      Parts := Parts + 1;
      Segment := '';
    end else begin
      if (Value[Index] < '0') or (Value[Index] > '9') then Exit;
      Segment := Segment + Value[Index];
    end;
  end;
  Result := (Parts = 4) and NonZero;
end;

function RuntimeRegistered(RootKey: Integer): Boolean;
var
  Version: String;
begin
  Result := RegQueryStringValue(RootKey,
    'Software\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}', 'pv', Version)
    and ValidRuntimeVersion(Version);
  if Result then Log('Detected Microsoft Edge WebView2 Runtime ' + Version);
end;

function WebView2Installed: Boolean;
begin
  { Microsoft documents HKLM's 32-bit registry view plus the current-user key. }
  Result := RuntimeRegistered(HKLM32) or RuntimeRegistered(HKCU) or RuntimeRegistered(HKCU32);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Bootstrapper: String;
  ResultCode, Attempt: Integer;
begin
  Result := '';
  WebView2Verified := WebView2Installed;
  if WebView2Verified then begin
    Log('WebView2 Runtime is already installed; skipping the bootstrapper.');
    Exit;
  end;
  Log('WebView2 Runtime is missing. Installing the bundled Microsoft bootstrapper; internet access is required.');
  WizardForm.StatusLabel.Caption := '正在安装 Microsoft Edge WebView2，首次安装需要联网…';
  try
    ExtractTemporaryFile('MicrosoftEdgeWebview2Setup.exe');
    Bootstrapper := ExpandConstant('{tmp}\MicrosoftEdgeWebview2Setup.exe');
    if CompareText(GetSHA256OfFile(Bootstrapper), '{#WebView2BootstrapperSha256}') <> 0 then begin
      Result := 'WebView2 安装组件校验失败。请重新下载 ControlLab 安装包。';
      Exit;
    end;
    if not Exec(Bootstrapper, '/silent /install', ExpandConstant('{tmp}'), SW_HIDE, ewWaitUntilTerminated, ResultCode) then begin
      Result := Format('无法启动 WebView2 安装组件（错误 %d）。ControlLab 尚未安装或更新。', [ResultCode]);
      Exit;
    end;
    if ResultCode <> 0 then begin
      Result := Format('WebView2 安装未完成（退出代码 %d）。首次安装需要联网，请检查网络或先安装 Microsoft Edge WebView2 Runtime，然后重试。ControlLab 尚未安装或更新。', [ResultCode]);
      Exit;
    end;
    { A successful process exit alone is not proof that the runtime is present. }
    for Attempt := 1 to 25 do begin
      WebView2Verified := WebView2Installed;
      if WebView2Verified then Break;
      Sleep(200);
    end;
    if not WebView2Verified then
      Result := 'WebView2 安装器已退出，但仍未检测到有效运行时。请完成 WebView2 安装后重试；ControlLab 尚未安装或更新。';
  except
    Result := '准备 WebView2 安装组件失败：' + GetExceptionMessage + '。ControlLab 尚未安装或更新。';
  end;
  if Result <> '' then Log(Result);
end;

function UpdateReadyMemo(Space, NewLine, MemoUserInfoInfo, MemoDirInfo, MemoTypeInfo,
  MemoComponentsInfo, MemoGroupInfo, MemoTasksInfo: String): String;
begin
  Result := MemoDirInfo + NewLine + NewLine + MemoGroupInfo;
  if MemoTasksInfo <> '' then
    Result := Result + NewLine + NewLine + MemoTasksInfo;
  if not WebView2Installed then
    Result := Result + NewLine + NewLine + '所需组件：Microsoft Edge WebView2 Runtime' + NewLine
      + Space + '首次安装将联网下载 Microsoft 运行时，失败时不会继续替换 ControlLab。';
end;

function QuoteArgument(Value: String): String;
var
  Index: Integer;
begin
  Result := Value;
  Index := Length(Value);
  while Index > 0 do begin
    if Value[Index] <> '\' then Break;
    Result := Result + '\';
    Index := Index - 1;
  end;
  Result := '"' + Result + '"';
end;

function RestartArguments(Param: String): String;
begin
  Result := '';
  if RestartProfile <> '' then Result := '--profile-directory ' + QuoteArgument(RestartProfile);
end;

function OfferLaunch: Boolean;
begin
  Result := not RestartRequested;
end;

function InitializeSetup: Boolean;
var
  ParentPid, WaitResult, LastError: LongWord;
  ParentHandle: THandle;
  PidText: String;
begin
  Result := False;
  RestartRequested := ExpandConstant('{param:RESTARTAPP|0}') = '1';
  RestartProfile := ExpandConstant('{param:PROFILEDIR|}');
  if RestartProfile <> '' then begin
    if (Pos('"', RestartProfile) <> 0) or (Pos(#13, RestartProfile) <> 0)
      or (Pos(#10, RestartProfile) <> 0) or (ExtractFileDrive(RestartProfile) = '')
      or not DirExists(RestartProfile) then begin
      Log('Invalid isolated profile path; no files were changed.');
      Exit;
    end;
  end;
  PidText := ExpandConstant('{param:WAITFORPID|0}');
  ParentPid := StrToIntDef(PidText, 0);
  if (ParentPid = 0) and (PidText <> '0') then begin
    Log('Invalid WAITFORPID argument; no files were changed.');
    Exit;
  end;
  if ParentPid <> 0 then begin
    ParentHandle := OpenProcess(SYNCHRONIZE, False, ParentPid);
    if ParentHandle = 0 then begin
      LastError := DLLGetLastError;
      if LastError <> ERROR_INVALID_PARAMETER then begin
        Log(Format('Unable to verify that the old player exited (error %d).', [LastError]));
        Exit;
      end;
      Log('The original player already exited.');
    end else begin
      Log(Format('Waiting for player %d to save and exit.', [ParentPid]));
      WaitResult := WaitForSingleObject(ParentHandle, 45000);
      CloseHandle(ParentHandle);
      if WaitResult <> WAIT_OBJECT_0 then begin
        Log('The original player did not exit; installation aborted before replacing files.');
        Exit;
      end;
    end;
  end;
  Result := True;
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  ResultCode: Integer;
begin
  if CurStep = ssDone then begin
    if not WebView2Verified then begin
      Log('WebView2 prerequisite was not verified; refusing the success marker and restart.');
      Exit;
    end;
    if not SaveStringToFile(ExpandConstant('{app}\installation.json'),
      '{"productId":"controllab-unity","version":"{#AppVersion}","status":"installed"}', False) then
      Log('Could not write the installation marker. The app will not claim a confirmed update.');
    if RestartRequested then begin
      if not Exec(ExpandConstant('{app}\ControlLab Unity.exe'), RestartArguments(''), ExpandConstant('{app}'),
        SW_SHOWNORMAL, ewNoWait, ResultCode) then
        Log(Format('Installed successfully, but automatic restart failed: %d', [ResultCode]));
    end;
  end;
end;
