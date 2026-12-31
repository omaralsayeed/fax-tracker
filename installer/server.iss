; FaxTracker — Server installer (Inno Setup 6)
; Installs the office app, BackupTool, MariaDB (offline MSI), database, firewall rule and backup task.

#define MyAppName "نظام متابعة الفاكسات — الخادم"
#define MyAppVersion "1.0.0"
#define MyAppPublisher "FaxTracker"
#define MyAppExeName "FaxTracker.ServerApp.exe"
#define SchemaVersion "1"

#define HasNdp FileExists(AddBackslash(SourcePath) + "vendor\ndp48-x86-x64-allos-enu.exe")

#if !FileExists(AddBackslash(SourcePath) + "vendor\mariadb.msi")
  #error "Missing installer\vendor\mariadb.msi — place the MariaDB LTS x64 MSI there before compiling."
#endif

[Setup]
AppId={{8C3E2A41-6C2F-4A77-9B6D-2E1F5A9C7D10}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={autopf}\FaxTracker Server
DefaultGroupName=نظام متابعة الفاكسات
DisableProgramGroupPage=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=admin
OutputDir=output
OutputBaseFilename=FaxTrackerServerSetup-{#MyAppVersion}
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
Source: "..\src\ServerApp\bin\Release\net48\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs; Excludes: "*.pdb"
Source: "..\src\Api\publish\*"; DestDir: "{app}\Api"; Flags: ignoreversion recursesubdirs createallsubdirs; Excludes: "*.pdb"
Source: "..\src\BackupTool\bin\Release\net48\*"; DestDir: "{app}\BackupTool"; Flags: ignoreversion recursesubdirs createallsubdirs; Excludes: "*.pdb"
Source: "..\db\*.sql"; DestDir: "{app}\db"; Flags: ignoreversion
Source: "my.ini"; DestDir: "{tmp}"; Flags: dontcopy
Source: "vendor\mariadb.msi"; DestDir: "{tmp}"; Flags: deleteafterinstall
#if HasNdp
Source: "vendor\ndp48-x86-x64-allos-enu.exe"; DestDir: "{tmp}"; Flags: dontcopy
#endif

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "تشغيل تطبيق المكتب"; Flags: nowait postinstall skipifsilent

[Code]
var
  AdminPasswordPage: TInputQueryPage;
  AdminPassword: String;
  BackupRootInput: String;
  PostInstallCompleted: Boolean;
  InstallLogFile: String;

function IsDotNet48Installed(): Boolean;
var
  Release: Cardinal;
begin
  Result := RegQueryDWordValue(HKLM, 'SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full', 'Release', Release)
    and (Release >= 528040);
end;

procedure LogLine(const Line: String);
var
  Old: AnsiString;
begin
  if InstallLogFile = '' then
    InstallLogFile := ExpandConstant('{tmp}\faxtracker-server-install.log');
  if FileExists(InstallLogFile) then
  begin
    if LoadStringFromFile(InstallLogFile, Old) then
      SaveStringToFile(InstallLogFile, Old + Line + #13#10, False)
    else
      SaveStringToFile(InstallLogFile, Line + #13#10, False);
  end
  else
    SaveStringToFile(InstallLogFile, Line + #13#10, False);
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

function EscapeSql(const S: String): String;
var
  i: Integer;
  Ch: Char;
begin
  Result := '';
  for i := 1 to Length(S) do
  begin
    Ch := S[i];
    if (Ch = '''') or (Ch = '\') then
      Result := Result + '\' + Ch
    else
      Result := Result + Ch;
  end;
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
    else if Ch = #13 then
      Result := Result + '\r'
    else if Ch = #10 then
      Result := Result + '\n'
    else
      Result := Result + Ch;
  end;
end;

function IsValidPassword(const S: String): Boolean;
var
  i: Integer;
  C: Integer;
begin
  Result := False;
  if (Length(S) < 8) or (Length(S) > 64) then
    Exit;
  for i := 1 to Length(S) do
  begin
    C := Ord(S[i]);
    if (C < 33) or (C > 126) then
      Exit;
    if (S[i] = '"') or (S[i] = '''') or (S[i] = '\') then
      Exit;
  end;
  Result := True;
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
      ((Ch >= '0') and (Ch <= '9')) or (Ch = '.') or (Ch = '-') or (Ch = ':')) then
    begin
      Result := False;
      Exit;
    end;
  end;
end;

function RunAndWait(const FileName, Params: String; var ResultCode: Integer): Boolean;
begin
  Result := Exec(FileName, Params, '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
end;

function RunNet(const Params: String; var ResultCode: Integer): Boolean;
begin
  Result := Exec('net.exe', Params, '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
end;

procedure InitializeWizard();
begin
  AdminPasswordPage := CreateInputQueryPage(
    wpSelectDir,
    'إعداد قاعدة البيانات والنسخ الاحتياطي',
    'كلمة مرور حساب المسؤول (admin) ومجلد النسخ الاحتياطي',
    'أدخل كلمة مرور حساب admin المستخدمة لتسجيل الدخول في تطبيق المكتب (8 أحرف على الأقل، بدون مسافات أو علامات اقتباس أو شرطة مائلة عكسية). ' +
    'يُنصح باختيار مجلد على قرص خارجي للنسخ الاحتياطي.');
  AdminPasswordPage.Add('كلمة مرور admin:', True);
  AdminPasswordPage.Add('تأكيد كلمة المرور:', True);
  AdminPasswordPage.Add('مجلد النسخ الاحتياطي (اختياري):', False);
  AdminPasswordPage.Values[2] := 'C:\FaxTrackerBackup';
end;

function NextButtonClick(CurPageID: Integer): Boolean;
var
  Pw, ConfirmPw: String;
begin
  Result := True;
  if CurPageID = AdminPasswordPage.ID then
  begin
    Pw := AdminPasswordPage.Values[0];
    ConfirmPw := AdminPasswordPage.Values[1];

    if not IsValidPassword(Pw) then
    begin
      MsgBox('كلمة المرور يجب أن تكون بين 8 و 64 حرفاً إنجليزياً/رقماً/رمزاً، وبدون مسافات أو علامات اقتباس أو شرطة مائلة عكسية.', mbError, MB_OK);
      Result := False;
      Exit;
    end;
    if Pw <> ConfirmPw then
    begin
      MsgBox('كلمتا المرور غير متطابقتين.', mbError, MB_OK);
      Result := False;
      Exit;
    end;

    AdminPassword := Pw;
    BackupRootInput := Trim(AdminPasswordPage.Values[2]);
    if BackupRootInput = '' then
      BackupRootInput := 'C:\FaxTrackerBackup';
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
      LogLine('Installing .NET Framework 4.8...');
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

function FindMariaDBDir(): String;
var
  PF: String;
  FindRec: TFindRec;
  Candidate: String;
begin
  Result := '';
  PF := GetEnv('ProgramFiles');
  if PF <> '' then
  begin
    if FindFirst(PF + '\MariaDB*', FindRec) then
    begin
      try
        repeat
          if ((FindRec.Attributes and $10) <> 0) then
          begin
            Candidate := PF + '\' + FindRec.Name;
            if FileExists(Candidate + '\bin\mysql.exe') then
            begin
              Result := Candidate;
              Exit;
            end;
          end;
        until not FindNext(FindRec);
      finally
        FindClose(FindRec);
      end;
    end;
  end;
end;

procedure ApplyMyIniTemplate(const TemplatePath, TargetPath: String);
const
  Keys: array[0..5] of String = (
    'port', 'bind-address', 'character-set-server', 'collation-server',
    'innodb_buffer_pool_size', 'event_scheduler');
var
  i: Integer;
  Value: String;
begin
  for i := Low(Keys) to High(Keys) do
  begin
    Value := GetIniString('mysqld', Keys[i], '', TemplatePath);
    if Value <> '' then
    begin
      SetIniString('mysqld', Keys[i], Value, TargetPath);
      LogLine('my.ini: ' + Keys[i] + '=' + Value);
    end;
  end;
end;

function RunMysqlFile(const MariaDir, Cnf, Db, SqlFile, LogFile: String): Boolean;
var
  CmdLine, DbArg: String;
  RC: Integer;
begin
  if Db <> '' then
    DbArg := ' --database=' + Db
  else
    DbArg := '';

  CmdLine := '"' + MariaDir + '\bin\mysql.exe" --defaults-extra-file="' + Cnf +
    '" --host=localhost --port=3306 --default-character-set=utf8mb4 --batch' + DbArg +
    ' < "' + SqlFile + '" > "' + LogFile + '" 2>&1';
  Result := Exec('cmd.exe', '/c "' + CmdLine + '"', '', SW_HIDE, ewWaitUntilTerminated, RC) and (RC = 0);
  LogLine('mysql ' + ExtractFileName(SqlFile) + ' -> ' + IntToStr(RC));
end;

function RunMysqlQuery(const MariaDir, Cnf, Db, QueryText, OutFile: String): Boolean;
var
  QueryFile, CmdLine, DbArg: String;
  RC: Integer;
begin
  QueryFile := ExpandConstant('{tmp}\faxtracker-query.sql');
  SaveText(QueryFile, QueryText);

  if Db <> '' then
    DbArg := ' --database=' + Db
  else
    DbArg := '';

  CmdLine := '"' + MariaDir + '\bin\mysql.exe" --defaults-extra-file="' + Cnf +
    '" --host=localhost --port=3306 --default-character-set=utf8mb4 --batch --skip-column-names' +
    DbArg + ' < "' + QueryFile + '" > "' + OutFile + '" 2>&1';
  Result := Exec('cmd.exe', '/c "' + CmdLine + '"', '', SW_HIDE, ewWaitUntilTerminated, RC) and (RC = 0);
end;

function WaitForMariaDB(const MariaDir, Cnf: String): Boolean;
var
  i, RC: Integer;
begin
  Result := False;
  for i := 1 to 30 do
  begin
    if Exec(MariaDir + '\bin\mysqladmin.exe',
      '--defaults-extra-file="' + Cnf + '" --host=localhost --port=3306 ping',
      '', SW_HIDE, ewWaitUntilTerminated, RC) and (RC = 0) then
    begin
      Result := True;
      Exit;
    end;
    Sleep(2000);
  end;
end;

procedure FailInstall(const Message: String);
begin
  LogLine('ERROR: ' + Message);
  MsgBox(Message + #13#10#13#10 + 'سجل التثبيت: ' + InstallLogFile, mbError, MB_OK);
  Abort;
end;

procedure DoServerPostInstall();
var
  TmpDir, MariaDir, MyIni, TemplatePath, Cnf, DataDir, DatadirOut, UpgradeOut: String;
  OutFile, SqlFile, LogFile, CmdLine, AdminPwSql, BackupCfgPath, BackupCfgDir: String;
  BackupRootDir, MariaBackupPath, AppDir: String;
  RC, PingCode: Integer;
  Ok, IsUpgrade, FirewallOk: Boolean;
begin
  TmpDir := ExpandConstant('{tmp}');
  AppDir := ExpandConstant('{app}');
  LogLine('=== FaxTracker server install start ===');

  // 1. MariaDB silent install
  LogLine('Installing MariaDB MSI...');
  if not Exec('msiexec.exe',
    '/i "' + TmpDir + '\mariadb.msi" /qn /norestart SERVICENAME=MariaDB PORT=3306 PASSWORD="' +
    AdminPassword + '" /l*v "' + TmpDir + '\mariadb-install.log"',
    '', SW_HIDE, ewWaitUntilTerminated, RC) then
    FailInstall('تعذر تشغيل مثبت MariaDB.');
  if (RC <> 0) and (RC <> 3010) then
    FailInstall('فشل تثبيت MariaDB (رمز ' + IntToStr(RC) + '). راجع ' + TmpDir + '\mariadb-install.log');

  MariaDir := FindMariaDBDir();
  if MariaDir = '' then
    FailInstall('تعذر العثور على تثبيت MariaDB بعد التثبيت.');
  LogLine('MariaDB dir: ' + MariaDir);

  // 2. Apply my.ini settings
  MyIni := MariaDir + '\data\my.ini';
  if not FileExists(MyIni) then
    MyIni := MariaDir + '\my.ini';
  if not FileExists(MyIni) then
    FailInstall('لم يتم العثور على ملف إعدادات MariaDB (my.ini).');
  ExtractTemporaryFile('my.ini');
  TemplatePath := TmpDir + '\my.ini';
  ApplyMyIniTemplate(TemplatePath, MyIni);
  LogLine('Applied settings to ' + MyIni);

  // 3. Restart service so buffer pool and event scheduler settings apply
  RunNet('stop MariaDB', RC);
  Sleep(2500);
  if not RunNet('start MariaDB', RC) or ((RC <> 0) and (RC <> 2)) then
  begin
    // "net start" returns 2 if already running; verify with mysqladmin below.
    LogLine('net start MariaDB returned ' + IntToStr(RC));
  end;

  Cnf := TmpDir + '\faxtracker-root.cnf';
  SaveText(Cnf,
    '[client]' + #13#10 +
    'host=localhost' + #13#10 +
    'port=3306' + #13#10 +
    'user=root' + #13#10 +
    'password=' + AdminPassword + #13#10);

  if not WaitForMariaDB(MariaDir, Cnf) then
    FailInstall('تعذر الاتصال بخدمة MariaDB بعد تشغيلها. راجع خدمة MariaDB والسجل.');

  // 4. Database + schema
  SqlFile := TmpDir + '\faxtracker-create-db.sql';
  LogFile := TmpDir + '\faxtracker-create-db.log';
  SaveText(SqlFile,
    'CREATE DATABASE IF NOT EXISTS fax_tracker CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;' + #13#10);
  if not RunMysqlFile(MariaDir, Cnf, '', SqlFile, LogFile) then
    FailInstall('تعذر إنشاء قاعدة البيانات fax_tracker. راجع ' + LogFile);

  IsUpgrade := False;
  OutFile := TmpDir + '\faxtracker-version.out';
  if RunMysqlQuery(MariaDir, Cnf, 'fax_tracker',
    'SELECT COUNT(*) FROM settings WHERE `key`=''schema_version'';', OutFile) then
  begin
    UpgradeOut := Trim(ReadText(OutFile));
    IsUpgrade := (UpgradeOut = '1');
  end;
  if IsUpgrade then
    LogLine('Existing installation detected: upgrade mode')
  else
    LogLine('Fresh installation detected');

  // admin app account (create when missing; change password only on fresh installs)
  AdminPwSql := EscapeSql(AdminPassword);
  SqlFile := TmpDir + '\faxtracker-admin.sql';
  LogFile := TmpDir + '\faxtracker-admin.log';
  SaveText(SqlFile,
    'CREATE USER IF NOT EXISTS ''admin''@''%'' IDENTIFIED BY ''' + AdminPwSql + ''';' + #13#10);
  if not RunMysqlFile(MariaDir, Cnf, '', SqlFile, LogFile) then
    FailInstall('تعذر إنشاء حساب admin في MariaDB. راجع ' + LogFile);

  if not IsUpgrade then
  begin
    SaveText(SqlFile,
      'ALTER USER ''admin''@''%'' IDENTIFIED BY ''' + AdminPwSql + ''';' + #13#10);
    if not RunMysqlFile(MariaDir, Cnf, '', SqlFile, LogFile) then
      FailInstall('تعذر ضبط كلمة مرور admin في MariaDB. راجع ' + LogFile);

    if not RunMysqlFile(MariaDir, Cnf, 'fax_tracker', AppDir + '\db\001_schema.sql',
      TmpDir + '\faxtracker-schema.log') then
      FailInstall('فشل إنشاء جداول قاعدة البيانات. راجع ' + TmpDir + '\faxtracker-schema.log');

    SqlFile := TmpDir + '\faxtracker-set-version.sql';
    SaveText(SqlFile,
      'INSERT INTO settings (`key`, `value`) VALUES (''schema_version'', ''{#SchemaVersion}'') ' +
      'ON DUPLICATE KEY UPDATE `value` = VALUES(`value`);' + #13#10);
    if not RunMysqlFile(MariaDir, Cnf, 'fax_tracker', SqlFile, TmpDir + '\faxtracker-version.log') then
      FailInstall('تعذر تسجيل إصدار قاعدة البيانات.');
  end;

  if not RunMysqlFile(MariaDir, Cnf, 'fax_tracker', AppDir + '\db\002_security.sql',
    TmpDir + '\faxtracker-security.log') then
    FailInstall('فشل تطبيق صلاحيات قاعدة البيانات. راجع ' + TmpDir + '\faxtracker-security.log');

  if not RunMysqlFile(MariaDir, Cnf, 'fax_tracker', AppDir + '\db\003_branch_procs.sql',
    TmpDir + '\faxtracker-procs.log') then
    FailInstall('فشل تثبيت إجراءات المخزنة للأفرع. راجع ' + TmpDir + '\faxtracker-procs.log');

  if not RunMysqlFile(MariaDir, Cnf, 'fax_tracker', AppDir + '\db\004_events.sql',
    TmpDir + '\faxtracker-events.log') then
    FailInstall('فشل تثبيت أحداث قاعدة البيانات. راجع ' + TmpDir + '\faxtracker-events.log');

  if not RunMysqlFile(MariaDir, Cnf, 'fax_tracker', AppDir + '\db\005_api_auth.sql',
    TmpDir + '\faxtracker-api-auth.log') then
    FailInstall('فشل إنشاء جداول مصادقة API. راجع ' + TmpDir + '\faxtracker-api-auth.log');

  // Create least-privilege API service DB account (no CREATE USER, no UPDATE ON mysql.*).
  SqlFile := TmpDir + '\faxtracker-api-user.sql';
  LogFile := TmpDir + '\faxtracker-api-user.log';
  SaveText(SqlFile,
    'CREATE USER IF NOT EXISTS ''fax_api''@''%'' IDENTIFIED BY ''' + AdminPwSql + ''';' + #13#10);
  if not RunMysqlFile(MariaDir, Cnf, '', SqlFile, LogFile) then
    FailInstall('تعذر إنشاء حساب fax_api في MariaDB. راجع ' + LogFile);

  if not RunMysqlFile(MariaDir, Cnf, 'fax_tracker', AppDir + '\db\006_api_grants.sql',
    TmpDir + '\faxtracker-api-grants.log') then
    FailInstall('فشل تطبيق صلاحيات حساب fax_api. راجع ' + TmpDir + '\faxtracker-api-grants.log');

  // 5. Firewall rule (API LAN port only; MariaDB 3306 stays bound to 127.0.0.1)
  Exec('cmd.exe', '/c netsh advfirewall firewall delete rule name="FaxTracker MariaDB (LAN)" >nul 2>&1',
    '', SW_HIDE, ewWaitUntilTerminated, RC);
  Exec('cmd.exe', '/c netsh advfirewall firewall delete rule name="FaxTracker API (LAN)" >nul 2>&1',
    '', SW_HIDE, ewWaitUntilTerminated, RC);
  FirewallOk := Exec('netsh.exe',
    'advfirewall firewall add rule name="FaxTracker API (LAN)" dir=in action=allow protocol=TCP localport=5080 profile=domain,private remoteip=localsubnet',
    '', SW_HIDE, ewWaitUntilTerminated, RC) and (RC = 0);
  if not FirewallOk then
    LogLine('WARN: firewall rule for API port 5080 could not be added.');

  // Configure and register FaxTrackerApi Windows Service.
  SaveText(AppDir + '\Api\appsettings.Production.json',
    '{' + #13#10 +
    '  "Urls": "http://0.0.0.0:5080",' + #13#10 +
    '  "ConnectionStrings": {' + #13#10 +
    '    "FaxTracker": "Server=127.0.0.1;Port=3306;Database=fax_tracker;User ID=fax_api;Password=' + EscapeJson(AdminPassword) + ';CharacterSet=utf8mb4;"' + #13#10 +
    '  },' + #13#10 +
    '  "ApiAuth": {' + #13#10 +
    '    "BootstrapAdminUsername": "admin",' + #13#10 +
    '    "BootstrapAdminPassword": "' + EscapeJson(AdminPassword) + '"' + #13#10 +
    '  }' + #13#10 +
    '}' + #13#10);
  Exec('sc.exe', 'stop FaxTrackerApi', '', SW_HIDE, ewWaitUntilTerminated, RC);
  Exec('sc.exe', 'delete FaxTrackerApi', '', SW_HIDE, ewWaitUntilTerminated, RC);
  Exec('sc.exe',
    'create FaxTrackerApi binPath= "\"' + AppDir + '\Api\FaxTracker.Api.exe\"" start= auto DisplayName= "FaxTracker API Service"',
    '', SW_HIDE, ewWaitUntilTerminated, RC);
  Exec('sc.exe', 'failure FaxTrackerApi reset= 86400 actions= restart/5000/restart/10000/restart/30000', '', SW_HIDE, ewWaitUntilTerminated, RC);
  Exec('sc.exe', 'start FaxTrackerApi', '', SW_HIDE, ewWaitUntilTerminated, RC);

  // 6. Backup configuration
  DataDir := '';
  if RunMysqlQuery(MariaDir, Cnf, '', 'SELECT @@datadir;', OutFile) then
  begin
    DatadirOut := Trim(ReadText(OutFile));
    while (Length(DatadirOut) > 0) and ((DatadirOut[Length(DatadirOut)] = '\') or (DatadirOut[Length(DatadirOut)] = '/')) do
      SetLength(DatadirOut, Length(DatadirOut) - 1);
    DataDir := DatadirOut;
  end;
  if DataDir = '' then
    DataDir := MariaDir + '\data';

  BackupRootDir := BackupRootInput;
  BackupCfgDir := ExpandConstant('{commonappdata}') + '\FaxTracker';
  ForceDirectories(BackupCfgDir);
  if not ForceDirectories(BackupRootDir) then
    LogLine('WARN: backup root could not be created (external drive missing?): ' + BackupRootDir);

  MariaBackupPath := MariaDir + '\bin\mariabackup.exe';
  BackupCfgPath := BackupCfgDir + '\backup-config.json';
  SaveText(BackupCfgPath,
    '{' + #13#10 +
    '  "BackupRoot": "' + EscapeJson(BackupRootDir) + '",' + #13#10 +
    '  "DataDir": "' + EscapeJson(DataDir) + '",' + #13#10 +
    '  "BaseDir": "' + EscapeJson(MariaDir) + '",' + #13#10 +
    '  "MariaBackupPath": "' + EscapeJson(MariaBackupPath) + '",' + #13#10 +
    '  "ServiceName": "MariaDB",' + #13#10 +
    '  "ExtraArgs": ""' + #13#10 +
    '}' + #13#10);
  LogLine('Wrote backup config: ' + BackupCfgPath);

  // 7. Daily scheduled backup task (02:00, highest privileges)
  CmdLine := '/Create /F /RL HIGHEST /SC DAILY /ST 02:00 /TN FaxTrackerBackup /TR "\"' +
    AppDir + '\BackupTool\FaxTracker.BackupTool.exe" backup"';
  if not Exec('schtasks.exe', CmdLine, '', SW_HIDE, ewWaitUntilTerminated, RC) or (RC <> 0) then
    LogLine('WARN: could not register FaxTrackerBackup scheduled task (code ' + IntToStr(RC) + ').')
  else
    LogLine('Registered scheduled task FaxTrackerBackup.');

  LogLine('=== FaxTracker server install completed ===');
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if (CurStep = ssPostInstall) and (not PostInstallCompleted) then
  begin
    PostInstallCompleted := True;
    DoServerPostInstall();
  end;
end;

