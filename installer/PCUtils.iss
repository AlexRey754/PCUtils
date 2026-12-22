; Установщик PCUtils. Сборка: ISCC /DAppVersion=1.2.3 installer\PCUtils.iss (сначала dotnet publish в папку dist).
#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif

[Setup]
; AppId нельзя менять: по нему Windows понимает, что это обновление, а не новая программа.
AppId={{7D0C2B0E-3E0B-4C55-9C57-5B6E2F1A8D34}
AppName=PCUtils
AppVersion={#AppVersion}
AppPublisher=AlexRey754
DefaultDirName={autopf}\PCUtils
DisableProgramGroupPage=yes
; Утилита работает с правами администратора, поэтому лежит там, где её не подменит обычная программа.
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
OutputDir=..\out
OutputBaseFilename=PCUtils-{#AppVersion}-setup
SetupIconFile=..\src\PCUtils.App\Assets\PCUtils.ico
UninstallDisplayIcon={app}\PCUtils.exe
Compression=lzma2
SolidCompression=yes
WizardStyle=modern

[Languages]
Name: "ru"; MessagesFile: "compiler:Languages\Russian.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"

[Files]
Source: "..\dist\*"; DestDir: "{app}"; Excludes: "*.old,*.pdb"; Flags: ignoreversion recursesubdirs

[Icons]
Name: "{autoprograms}\PCUtils"; Filename: "{app}\PCUtils.exe"
Name: "{autodesktop}\PCUtils"; Filename: "{app}\PCUtils.exe"; Tasks: desktopicon

[Run]
Filename: "winget.exe"; Parameters: "install --id Microsoft.DotNet.DesktopRuntime.10 -e --source winget --accept-package-agreements --accept-source-agreements"; Description: "Установить .NET 10 Desktop Runtime (без него программа не запустится)"; Flags: postinstall skipifsilent; Check: IsRuntimeMissing
Filename: "winget.exe"; Parameters: "install --id namazso.PawnIO -e --source winget --accept-package-agreements --accept-source-agreements"; Description: "Установить драйвер PawnIO (для температуры процессора)"; Flags: postinstall skipifsilent unchecked; Check: IsSensorDriverMissing
Filename: "{app}\PCUtils.exe"; Description: "{cm:LaunchProgram,PCUtils}"; Flags: postinstall skipifsilent nowait
; После обновления из самой программы открываем её снова без вопросов.
Filename: "{app}\PCUtils.exe"; Flags: nowait; Check: IsSelfUpdate

[Code]
const
  // То же имя задано в src\PCUtils.App\SingleInstance.cs.
  RunningMutex = 'Local\PCUtils-Running';
  WaitStepMs = 500;
  MaxWaitSteps = 60;

function IsSelfUpdate: Boolean;
begin
  Result := ExpandConstant('{param:UPDATE|0}') = '1';
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Step: Integer;
begin
  Result := '';
  if IsSelfUpdate then
    for Step := 1 to MaxWaitSteps do
    begin
      if not CheckForMutexes(RunningMutex) then
        Break;
      Sleep(WaitStepMs);
    end;
  if CheckForMutexes(RunningMutex) then
    Result := 'PCUtils открыт. Закройте его и повторите установку.';
end;

function InitializeUninstall: Boolean;
begin
  Result := not CheckForMutexes(RunningMutex);
  if not Result then
    SuppressibleMsgBox('PCUtils открыт. Закройте его и повторите удаление.', mbError, MB_OK, IDOK);
end;

function IsRuntimeMissing: Boolean;
var
  Found: TFindRec;
begin
  Result := not FindFirst(ExpandConstant('{commonpf64}\dotnet\shared\Microsoft.WindowsDesktop.App\10.*'), Found);
  if not Result then
    FindClose(Found);
end;

function IsSensorDriverMissing: Boolean;
begin
  Result := not RegKeyExists(HKLM64, 'SYSTEM\CurrentControlSet\Services\PawnIO');
end;
