#define AppExe "obj\publish\Lume.exe"
#define ProductVersion GetStringFileInfo(AppExe, "ProductVersion")
#define FileVersion GetVersionNumbersString(AppExe)

[Setup]
AppId=Lume.Desktop.ARGB
AppName=Lume
AppVersion={#ProductVersion}
AppPublisher=Lume
UninstallDisplayName=Lume
VersionInfoVersion={#FileVersion}
VersionInfoDescription=Lume Installer
VersionInfoProductName=Lume
AppMutex=Local\Lume-TUF-B860M
DefaultDirName={autopf}\Lume
UsePreviousAppDir=no
DisableDirPage=yes
DisableProgramGroupPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
WizardStyle=modern dynamic
SetupIconFile=..\src\Lume\Assets\Lume.ico
UninstallDisplayIcon={app}\Lume.exe
OutputDir=..\dist
OutputBaseFilename=Lume-Setup-x64
Compression=lzma2/normal
SolidCompression=yes
CloseApplications=no
RestartApplications=no
UsePreviousTasks=yes

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Messages]
ReadyLabel1=Setup will install the Lume fan control service and the PawnIO driver if needed.
SetupAppRunningError=Right-click the Lume icon near the clock and choose Exit.%n%nClick OK to try again or Cancel to quit Setup.
UninstallAppRunningError=Right-click the Lume tray icon and choose Exit before uninstalling.

[Tasks]
Name: "desktop"; Description: "Create a desktop shortcut"; GroupDescription: "Shortcuts"
Name: "startup"; Description: "Start Lume with Windows for accounts with a saved profile"; GroupDescription: "Startup"

[Files]
Source: "obj\pawnio\{#PawnVersion}\PawnIO_setup.exe"; Flags: dontcopy
Source: "obj\publish\Lume.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "obj\publish\D3DCompiler_47_cor3.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "obj\publish\PenImc_cor3.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "obj\publish\PresentationNative_cor3.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "obj\publish\vcruntime140_cor3.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "obj\publish\wpfgfx_cor3.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}\licenses"; DestName: "Lume.txt"; Flags: ignoreversion
Source: "..\licenses\HidSharp.txt"; DestDir: "{app}\licenses"; Flags: ignoreversion
Source: "obj\licenses\*.txt"; DestDir: "{app}\licenses"; Flags: ignoreversion
Source: "..\licenses\Ventilacao.txt"; DestDir: "{app}\licenses"; Flags: ignoreversion
Source: "obj\fan-publish\libMonoPosixHelper.dll"; DestDir: "{app}\Ventilacao"; Flags: ignoreversion
Source: "obj\fan-publish\MonoPosixHelper.dll"; DestDir: "{app}\Ventilacao"; Flags: ignoreversion
Source: "obj\fan-publish\Lume.Fans.exe"; DestDir: "{app}\Ventilacao"; Flags: ignoreversion; AfterInstall: InstallFanService

[Icons]
Name: "{autoprograms}\Lume"; Filename: "{app}\Lume.exe"; WorkingDir: "{app}"; AppUserModelID: "Lume.Desktop.ARGB"
Name: "{autodesktop}\Lume"; Filename: "{app}\Lume.exe"; WorkingDir: "{app}"; Tasks: desktop; AppUserModelID: "Lume.Desktop.ARGB"

[InstallDelete]
Type: files; Name: "{autodesktop}\Lume.lnk"; Tasks: not desktop; Check: IsLumeShortcut

[Registry]
Root: HKLM; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "Lume"; ValueData: """{app}\Lume.exe"" --login"; Tasks: startup; Flags: uninsdeletevalue
Root: HKLM; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "Lume"; Tasks: not startup; Flags: deletevalue

[Run]
Filename: "{app}\Lume.exe"; WorkingDir: "{app}"; Description: "Open Lume"; Flags: nowait postinstall skipifsilent runasoriginaluser

[Code]
#include "PawnIO.iss"

function IsLumeShortcut: Boolean;
var
    Shell, Link: Variant;
    Shortcut: String;
begin
    Result := False;
    Shortcut := ExpandConstant('{autodesktop}\Lume.lnk');
    if not FileExists(Shortcut) then
        Exit;
    Shell := CreateOleObject('WScript.Shell');
    Link := Shell.CreateShortcut(Shortcut);
    Result := CompareText(Link.TargetPath, ExpandConstant('{app}\Lume.exe')) = 0;
end;

var
    PreviousServiceStopped: Boolean;
    ServiceInstalled: Boolean;

function ManageFans(Action: String): Boolean;
var
    Code: Integer;
    ServiceFile: String;
begin
    ServiceFile := ExpandConstant('{app}\Ventilacao\Lume.Fans.exe');
    Result := Exec(ServiceFile, Action, ExtractFileDir(ServiceFile), SW_HIDE, ewWaitUntilTerminated, Code) and (Code = 0);
    if not Result then
        Log(Format('LumeFans %s failed (%d)', [Action, Code]));
end;

function HasFanService: Boolean;
begin
    Result := RegKeyExists(HKLM64, 'SYSTEM\CurrentControlSet\Services\LumeFans');
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
    PreviousDir: String;
begin
    Result := '';
    if CompareText(ExpandConstant('{app}'), ExpandConstant('{autopf}\Lume')) <> 0 then
    begin
        Result := 'The fan control service requires the default installation folder under Program Files.';
        Exit;
    end;
    if RegQueryStringValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Uninstall\Lume.Desktop.ARGB_is1',
        'InstallLocation', PreviousDir) then
    begin
        { The registry entry may remain after the per-user installation files are removed. }
        if (PreviousDir <> '') and FileExists(AddBackslash(PreviousDir) + 'Lume.exe') then
        begin
            Result := 'This account has an earlier installation of Lume. Back up data\perfil.json and uninstall the earlier version under Installed apps before continuing. The new profile location is %LOCALAPPDATA%\Lume\perfil.json.';
            Exit;
        end;
    end;
    Result := EnsurePawnIO;
    if Result <> '' then
        Exit;
    if HasFanService then
    begin
        if not ManageFans('--prepare') then
            Result := 'Could not stop the LumeFans service for this installation. Check the Windows Application log.'
        else
            PreviousServiceStopped := True;
    end;
end;

procedure InstallFanService;
begin
    if not ManageFans('--install') then
        RaiseException('Could not start the LumeFans service. Check the Windows Application log.');
    ServiceInstalled := True;
end;

procedure DeinitializeSetup;
begin
    if PreviousServiceStopped and not ServiceInstalled then
        ManageFans('--install');
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
    if (CurUninstallStep = usUninstall) and HasFanService then
    begin
        if not ManageFans('--uninstall') then
            RaiseException('Could not safely remove the LumeFans service. Check the Windows Application log.');
    end;
end;
