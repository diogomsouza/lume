const
    ScManagerConnect = 1;
    ServiceQueryStatus = 4;
    ServiceKernelDriver = 1;
    ServiceDoesNotExist = 1060;
    RebootRequired = 3010;

type
    TDriverStatus = record
        ServiceType, CurrentState, ControlsAccepted, Win32ExitCode,
        ServiceSpecificExitCode, CheckPoint, WaitHint: Cardinal;
    end;

var
    PawnIOReboot: Boolean;

function OpenSCManager(Machine, Database: THandle; Access: Cardinal): THandle;
    external 'OpenSCManagerW@advapi32.dll stdcall setuponly';
function OpenService(Manager: THandle; Name: String; Access: Cardinal): THandle;
    external 'OpenServiceW@advapi32.dll stdcall setuponly';
function QueryServiceStatus(Service: THandle; var Status: TDriverStatus): Boolean;
    external 'QueryServiceStatus@advapi32.dll stdcall setuponly';
function CloseServiceHandle(Handle: THandle): Boolean;
    external 'CloseServiceHandle@advapi32.dll stdcall setuponly';

{ A stopped driver is still installed. Only error 1060 confirms its absence. }
function DriverInstalled(Name: String): Boolean;
var
    Manager, Service: THandle;
    Status: TDriverStatus;
    Code: Integer;
begin
    Result := False;
    Manager := OpenSCManager(0, 0, ScManagerConnect);
    if Manager = 0 then
        RaiseException(SysErrorMessage(DLLGetLastError));
    try
        Service := OpenService(Manager, Name, ServiceQueryStatus);
        if Service = 0 then
        begin
            Code := DLLGetLastError;
            if Code <> ServiceDoesNotExist then
                RaiseException(SysErrorMessage(Code));
            Exit;
        end;
        try
            if not QueryServiceStatus(Service, Status) then
                RaiseException(SysErrorMessage(DLLGetLastError));
            if Status.ServiceType <> ServiceKernelDriver then
                RaiseException('Another service is already using the name PawnIO.');
            Log(Format('PawnIO driver registered in Windows (state %d).', [Status.CurrentState]));
            Result := True;
        finally
            CloseServiceHandle(Service);
        end;
    finally
        CloseServiceHandle(Manager);
    end;
end;

function EnsurePawnIO: String;
var
    Package: String;
    Code: Integer;
begin
    Result := '';
    if PawnIOReboot then
        Exit;
    try
        if DriverInstalled('PawnIO') then
        begin
            Log('Keeping the existing PawnIO installation.');
            Exit;
        end;

        Log('Installing the official PawnIO {#PawnVersion} package.');
        ExtractTemporaryFile('PawnIO_setup.exe');
        Package := ExpandConstant('{tmp}\PawnIO_setup.exe');
        if CompareText(GetSHA256OfFile(Package), '{#PawnHash}') <> 0 then
            RaiseException('The driver package failed the integrity check.');
        if not Exec(Package, '-install -silent', ExtractFileDir(Package), SW_HIDE, ewWaitUntilTerminated, Code) then
            RaiseException(Format('Could not run the installer (%d). %s', [Code, SysErrorMessage(Code)]));

        Log(Format('PawnIO exited with code %d.', [Code]));
        if Code = RebootRequired then
            PawnIOReboot := True
        else if Code <> 0 then
            RaiseException(Format('Driver installation failed (%d). %s', [Code, SysErrorMessage(Code)]))
        else if not DriverInstalled('PawnIO') then
            RaiseException('Windows did not confirm driver registration.');
    except
        Result := 'Could not prepare PawnIO. ' + GetExceptionMessage;
        Log(Result);
    end;
end;

{ In silent mode, notify the caller that a restart is required without restarting the PC. }
function NeedRestart: Boolean;
begin
    Result := PawnIOReboot and not WizardSilent;
end;

function GetCustomSetupExitCode: Integer;
begin
    Result := 0;
    if PawnIOReboot and WizardSilent then
        Result := RebootRequired;
end;
