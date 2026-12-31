; FaxTracker — Client installer (Inno Setup 6)
; Installs the branch client per-user, asks for the server address, tests TCP connectivity,
; and writes %LocalAppData%\FaxTracker\client-config.json.

#define MyAppName "نظام متابعة الفاكسات — نسخة الفرع"
#define MyAppVersion "1.0.0"
#define MyAppPublisher "FaxTracker"
#define MyAppExeName "FaxTracker.ClientApp.exe"

#define HasNdp FileExists(AddBackslash(SourcePath) + "vendor\ndp48-x86-x64-allos-enu.exe")

[Setup]
AppId={{3C1B9D57-2F4A-4E88-A6C2-91D5B7E4F620}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={localappdata}\Programs\FaxTracker Client
DefaultGroupName=نظام متابعة الفاكسات
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
OutputDir=output
OutputBaseFilename=FaxTrackerClientSetup-{#MyAppVersion}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
UninstallDisplayName={#MyAppName}
VersionInfoVersion={#MyAppVersion}

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "إنشاء اختصار على سطح المكتب"; GroupDescription: "اختصارات إضافية:"; Flags: unchecked

[Files]
Source: "..\src\ClientApp\bin\Release\net48\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs; Excludes: "*.pdb"
#if HasNdp
Source: "vendor\ndp48-x86-x64-allos-enu.exe"; DestDir: "{tmp}"; Flags: dontcopy
#endif

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{userdesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "تشغيل نسخة الفرع"; Flags: nowait postinstall skipifsilent

[Code]
var
  ServerPage: TInputQueryPage;
  ServerHost: String;
  ServerPort: Integer;
  ConfigWritten: Boolean;

function IsDotNet48Installed(): Boolean;
var
  Release: Cardinal;
begin
  Result := RegQueryDWordValue(HKLM, 'SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full', 'Release', Release)
    and (Release >= 528040);
end;

function SaveText(const FileName, Content: String): Boolean;
begin
  Result := SaveStringToFile(FileName, Content, False);
end;

function ReadText(const FileName: String): String;
var
  Data: AnsiString;
begin
  if LoadStringFromFile(FileName, Data) then
    Result := Data
  else
    Result := '';
end;

function EscapeJson(const S: String): String;
var
  i: Integer;
  Ch: Char;
begin
  Result := '';
  for i := 1 to Length(S) do
  begin
    Ch := S[i];
    if Ch = '\' then
      Result := Result + '\\'
    else if Ch = '"' then
      Result := Result + '\"'
    else
      Result := Result + Ch;
  end;
end;

function IsSafeHost(const S: String): Boolean;
var
  i: Integer;
  Ch: Char;
begin
  Result := (Length(S) > 0) and (Length(S) <= 255);
  if not Result then
    Exit;
  for i := 1 to Length(S) do
  begin
    Ch := S[i];
    if not (((Ch >= 'a') and (Ch <= 'z')) or ((Ch >= 'A') and (Ch <= 'Z')) or
      ((Ch >= '0') and (Ch <= '9')) or (Ch = '.') or (Ch = '-')) then
    begin
      Result := False;
      Exit;
    end;
  end;
end;

function ExtractJsonString(const Json, Key: String): String;
var
  P, Q: Integer;
  Rest: String;
begin
  Result := '';
  P := Pos('"' + Key + '"', Json);
  if P = 0 then
    Exit;
  Rest := Copy(Json, P + Length(Key) + 2, Length(Json));
  P := Pos(':', Rest);
  if P = 0 then
    Exit;
  Rest := Copy(Rest, P + 1, Length(Rest));
  P := Pos('"', Rest);
  if P = 0 then
    Exit;
  Rest := Copy(Rest, P + 1, Length(Rest));
  Q := Pos('"', Rest);
  if Q = 0 then
    Exit;
  Result := Copy(Rest, 1, Q - 1);
end;

function ExtractJsonInt(const Json, Key: String; Default: Integer): Integer;
var
  P, i: Integer;
  Rest, Digits: String;
begin
  Result := Default;
  P := Pos('"' + Key + '"', Json);
  if P = 0 then
    Exit;
  Rest := Copy(Json, P + Length(Key) + 2, Length(Json));
  P := Pos(':', Rest);
  if P = 0 then
    Exit;
  Rest := Trim(Copy(Rest, P + 1, Length(Rest)));
  Digits := '';
  for i := 1 to Length(Rest) do
  begin
    if (Rest[i] >= '0') and (Rest[i] <= '9') then
      Digits := Digits + Rest[i]
    else
      Break;
  end;
  if Digits <> '' then
    Result := StrToIntDef(Digits, Default);
end;

function TestTcpConnection(const Host: String; Port: Integer): Boolean;
var
  OutFile, Script: String;
  RC: Integer;
begin
  OutFile := ExpandConstant('{tmp}\faxtracker-connection-test.txt');
  DeleteFile(OutFile);
  Script :=
    '$c = New-Object System.Net.Sockets.TcpClient; ' +
    'try { ' +
      '$r = $c.BeginConnect(''' + Host + ''', ' + IntToStr(Port) + ', $null, $null); ' +
      'if ($r.AsyncWaitHandle.WaitOne(3000, $false)) { ' +
        '$c.EndConnect($r); Set-Content -LiteralPath ''' + OutFile + ''' -Value ''OK'' ' +
      '} else { Set-Content -LiteralPath ''' + OutFile + ''' -Value ''TIMEOUT'' } ' +
    '} catch { Set-Content -LiteralPath ''' + OutFile + ''' -Value ''FAIL'' } ' +
    'finally { $c.Close() }';

  Exec('powershell.exe',
    '-NoProfile -ExecutionPolicy Bypass -Command "' + Script + '"',
    '', SW_HIDE, ewWaitUntilTerminated, RC);

  Result := Pos('OK', Trim(ReadText(OutFile))) > 0;
end;

procedure InitializeWizard();
var
  Existing: String;
  HostValue: String;
  PortValue: Integer;
begin
  ServerHost := '192.168.1.100';
  ServerPort := 5080;

  Existing := ReadText(ExpandConstant('{localappdata}') + '\FaxTracker\client-config.json');
  if Existing <> '' then
  begin
    HostValue := ExtractJsonString(Existing, 'Host');
    if IsSafeHost(HostValue) then
      ServerHost := HostValue;
    ServerPort := ExtractJsonInt(Existing, 'Port', 5080);
    if (ServerPort < 1) or (ServerPort > 65535) or (ServerPort = 3306) then
      ServerPort := 5080;
  end;

  ServerPage := CreateInputQueryPage(
    wpSelectDir,
    'إعداد الاتصال بالخادم',
    'عنوان خدمة FaxTracker API (جهاز المكتب الرئيسي)',
    'أدخل عنوان IP أو اسم جهاز المكتب الرئيسي ومنفذ API (الافتراضي 5080). سيتم اختبار الاتصال قبل المتابعة.');
  ServerPage.Add('عنوان الخادم (IP):', False);
  ServerPage.Add('المنفذ:', False);
  ServerPage.Values[0] := ServerHost;
  ServerPage.Values[1] := IntToStr(ServerPort);
end;

function NextButtonClick(CurPageID: Integer): Boolean;
var
  HostValue, PortText: String;
  PortValue: Integer;
begin
  Result := True;
  if CurPageID = ServerPage.ID then
  begin
    HostValue := Trim(ServerPage.Values[0]);
    PortText := Trim(ServerPage.Values[1]);

    if not IsSafeHost(HostValue) then
    begin
      MsgBox('عنوان الخادم غير صالح. استخدم عنوان IP أو اسم جهاز بأحرف إنجليزية وأرقام ونقاط فقط.', mbError, MB_OK);
      Result := False;
      Exit;
    end;

    PortValue := StrToIntDef(PortText, -1);
    if (PortValue < 1) or (PortValue > 65535) then
    begin
      MsgBox('رقم المنفذ يجب أن يكون بين 1 و 65535.', mbError, MB_OK);
      Result := False;
      Exit;
    end;

    if not TestTcpConnection(HostValue, PortValue) then
    begin
      if MsgBox('تعذر الاتصال بخدمة API على ' + HostValue + ':' + IntToStr(PortValue) +
        '.' + #13#10#13#10 +
        'تأكد من تشغيل خدمة FaxTrackerApi واتصال الشبكة ومن السماح للمنفذ ' + IntToStr(PortValue) + ' في جدار الحماية.' + #13#10 +
        'هل تريد حفظ العنوان والمتابعة على أي حال؟', mbConfirmation, MB_YESNO) <> IDYES then
      begin
        Result := False;
        Exit;
      end;
    end;

    ServerHost := HostValue;
    ServerPort := PortValue;
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  RC: Integer;
begin
  Result := '';
  NeedsRestart := False;

  if not IsDotNet48Installed() then
  begin
    #if HasNdp
      ExtractTemporaryFile('ndp48-x86-x64-allos-enu.exe');
      if Exec(ExpandConstant('{tmp}\ndp48-x86-x64-allos-enu.exe'), '/quiet /norestart', '',
        SW_HIDE, ewWaitUntilTerminated, RC) then
      begin
        if (RC = 3010) or (RC = 1641) then
          NeedsRestart := True;
      end;
      if not IsDotNet48Installed() then
      begin
        Result := 'تعذر تثبيت .NET Framework 4.8. ثبّت الحزمة يدوياً ثم أعد تشغيل المثبت.';
        Exit;
      end;
    #else
      Result := 'يتطلب البرنامج .NET Framework 4.8. ثبّته على هذا الجهاز ثم أعد تشغيل المثبت.';
      Exit;
    #endif;
  end;
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  CfgDir, CfgPath: String;
begin
  if (CurStep = ssPostInstall) and (not ConfigWritten) then
  begin
    ConfigWritten := True;
    CfgDir := ExpandConstant('{localappdata}') + '\FaxTracker';
    ForceDirectories(CfgDir);
    CfgPath := CfgDir + '\client-config.json';
    SaveText(CfgPath,
      '{' + #13#10 +
      '  "Host": "' + EscapeJson(ServerHost) + '",' + #13#10 +
      '  "Port": ' + IntToStr(ServerPort) + ',' + #13#10 +
      '  "AutoStartConfigured": false' + #13#10 +
      '}' + #13#10);
  end;
end;
