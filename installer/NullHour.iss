#ifndef AppVersion
  #error "Pass /DAppVersion using build-installer.ps1."
#endif

[Setup]
AppId=NullHour.Desktop
AppName=null:hour
AppVersion={#AppVersion}
AppVerName=null:hour {#AppVersion}
VersionInfoVersion={#AppVersion}.0
VersionInfoProductVersion={#AppVersion}.0
DefaultDirName={localappdata}\Programs\NullHour
DefaultGroupName=NullHour
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64os
ArchitecturesInstallIn64BitMode=x64os
MinVersion=10.0
AppMutex=Local\Pomodarko.AllModes.v7
CloseApplications=no
RestartApplications=no
SetupIconFile=..\assets\null-hour.ico
UninstallDisplayIcon={app}\NullHour.exe
OutputDir=..\dist
OutputBaseFilename=NullHour-Setup-{#AppVersion}-x64
Compression=lzma2
SolidCompression=yes
WizardStyle=modern

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Additional shortcuts:"; Flags: unchecked

[Files]
Source: "..\bin\package\NullHour.exe"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{userprograms}\NullHour"; Filename: "{app}\NullHour.exe"; WorkingDir: "{app}"
Name: "{userdesktop}\NullHour"; Filename: "{app}\NullHour.exe"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\NullHour.exe"; Description: "Launch null:hour"; Flags: nowait postinstall skipifsilent

[Code]
const
  FrameworkKey = 'SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full';
  StartupKey = 'Software\Microsoft\Windows\CurrentVersion\Run';

function InitializeSetup(): Boolean;
var
  Release: Cardinal;
begin
  Result := RegQueryDWordValue(HKLM64, FrameworkKey, 'Release', Release);
  if Result then Result := Release >= 528040;
  if not Result then
    SuppressibleMsgBox('null:hour requires .NET Framework 4.8 or later. Install it from Microsoft, then run Setup again.' + #13#10 +
      'https://dotnet.microsoft.com/en-us/download/dotnet-framework/net48',
      mbError, MB_OK, IDOK);
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  Command, Previous, Suffix: String;
begin
  if CurStep <> ssPostInstall then Exit;
  if not RegQueryStringValue(HKCU, StartupKey, 'NullHour', Command) then Exit;
  Suffix := '" --startup';
  if (Length(Command) <= Length(Suffix) + 1) or (Copy(Command, 1, 1) <> '"') then Exit;
  if CompareText(Copy(Command, Length(Command) - Length(Suffix) + 1, Length(Suffix)), Suffix) <> 0 then Exit;
  Previous := Copy(Command, 2, Length(Command) - Length(Suffix) - 1);
  if CompareText(ExtractFileName(Previous), 'NullHour.exe') = 0 then
    if not RegWriteStringValue(HKCU, StartupKey, 'NullHour', '"' + ExpandConstant('{app}\NullHour.exe') + '" --startup') then
      Log('Could not update the Windows startup path.');
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Command: String;
begin
  if CurUninstallStep = usUninstall then begin
    if RegQueryStringValue(HKCU, StartupKey, 'NullHour', Command) then
      if CompareText(Command, '"' + ExpandConstant('{app}\NullHour.exe') + '" --startup') = 0 then
        RegDeleteValue(HKCU, StartupKey, 'NullHour');
  end;
end;
