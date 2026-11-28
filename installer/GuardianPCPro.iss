[Setup]
AppId={{0DBD4462-F16E-42BC-A74C-54B1E719DB44}
AppName=Guardian PC Pro
AppVersion=0.6.0
VersionInfoVersion=0.6.0.0
DefaultDirName={localappdata}\Programs\Guardian PC Pro
DefaultGroupName=Guardian PC Pro
DisableDirPage=no
PrivilegesRequired=lowest
MinVersion=10.0.22000
ArchitecturesAllowed=x64os
ArchitecturesInstallIn64BitMode=x64os
OutputDir=..\artifacts
OutputBaseFilename=GuardianPCPro-Setup-x64
SetupIconFile=..\src\Guardian.UI\Assets\Guardian.ico
UninstallDisplayIcon={app}\GuardianPCPro.exe
InfoAfterFile=..\docs\THIRD_PARTY_LICENSES.txt
WizardStyle=modern
Compression=lzma2
SolidCompression=yes
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "spanish"; MessagesFile: "compiler:Languages\Spanish.isl"

[Tasks]
Name: "desktopicon"; Description: "Crear un acceso directo en el escritorio"; Flags: unchecked
Name: "startup"; Description: "Iniciar Guardian PC Pro al iniciar sesión"; Flags: unchecked

[Files]
Source: "..\artifacts\win-x64\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\Guardian PC Pro"; Filename: "{app}\GuardianPCPro.exe"; AppUserModelID: "Guardian.PCPro"; AppUserModelToastActivatorCLSID: "987355A4-CE3D-4CAE-9DA8-7B9B8CD71015"
Name: "{userdesktop}\Guardian PC Pro"; Filename: "{app}\GuardianPCPro.exe"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Software\Classes\guardianpcpro-local"; ValueType: string; ValueData: "URL:Guardian PC Pro"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\guardianpcpro-local"; ValueType: string; ValueName: "URL Protocol"; ValueData: ""
Root: HKCU; Subkey: "Software\Classes\guardianpcpro-local\shell\open\command"; ValueType: string; ValueData: """{app}\GuardianPCPro.exe"" ""%1"""
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "GuardianPCPro"; ValueData: """{app}\GuardianPCPro.exe"""; Flags: uninsdeletevalue; Tasks: startup
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "GuardianPCPro"; Flags: deletevalue; Tasks: not startup

[Code]
function GetFileAttributesW(FileName: String): LongWord;
  external 'GetFileAttributesW@kernel32.dll stdcall uninstallonly';

function IsRedirected(Path: String): Boolean;
var
  Attributes: LongWord;
begin
  Attributes := GetFileAttributesW(Path);
  Result := (Attributes <> $FFFFFFFF) and ((Attributes and $400) <> 0);
end;

function CanReadExclusively(Path: String): Boolean;
var
  Stream: TFileStream;
begin
  Result := not FileExists(Path);
  if Result then
    Exit;
  try
    Stream := TFileStream.Create(Path, fmOpenRead or fmShareExclusive);
    try
      Result := True;
    finally
      Stream.Free;
    end;
  except
    Result := False;
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  DataDir: String;
  RemovedDb, RemovedWal, RemovedShm: Boolean;
begin
  if (CurUninstallStep <> usPostUninstall) or UninstallSilent then
    Exit;
  if SuppressibleMsgBox('¿Eliminar la base local de Guardian PC Pro y su configuración?',
      mbConfirmation, MB_YESNO or MB_DEFBUTTON2, IDNO) <> IDYES then
    Exit;
  DataDir := ExpandConstant('{localappdata}\GuardianPCPro');
  if IsRedirected(ExpandConstant('{localappdata}')) or IsRedirected(DataDir) or
     IsRedirected(DataDir + '\guardian.db') or IsRedirected(DataDir + '\guardian.db-wal') or
     IsRedirected(DataDir + '\guardian.db-shm') then
  begin
    SuppressibleMsgBox('Se conservan los datos porque la ruta incluye una redirección.',
      mbInformation, MB_OK, IDOK);
    Exit;
  end;
  if (not CanReadExclusively(DataDir + '\guardian.db')) or
     (not CanReadExclusively(DataDir + '\guardian.db-wal')) or
     (not CanReadExclusively(DataDir + '\guardian.db-shm')) then
  begin
    SuppressibleMsgBox('Se conservan los datos. Cierra Guardian PC Pro y comprueba el acceso a la base local.',
      mbInformation, MB_OK, IDOK);
    Exit;
  end;
  RemovedDb := not FileExists(DataDir + '\guardian.db') or DeleteFile(DataDir + '\guardian.db');
  RemovedWal := not FileExists(DataDir + '\guardian.db-wal') or DeleteFile(DataDir + '\guardian.db-wal');
  RemovedShm := not FileExists(DataDir + '\guardian.db-shm') or DeleteFile(DataDir + '\guardian.db-shm');
  if RemovedDb and RemovedWal and RemovedShm then
    RemoveDir(DataDir)
  else
    SuppressibleMsgBox('No se pudieron eliminar todos los archivos locales. Cierra Guardian PC Pro y revisa ' + DataDir,
      mbInformation, MB_OK, IDOK);
end;
