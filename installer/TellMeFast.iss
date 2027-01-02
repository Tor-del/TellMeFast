#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif
[Setup]
AppId={{63B79B31-C4B2-4A5D-8839-1208E8D55164}
AppName=Tell Me Fast
ShowLanguageDialog=yes
AppVersion={#AppVersion}
VersionInfoVersion={#AppVersion}.0
AppPublisher=Tor-del
AppPublisherURL=https://github.com/Tor-del/TellMeFast
AppSupportURL=https://github.com/Tor-del/TellMeFast/issues
DefaultDirName={localappdata}\Programs\TellMeFast
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
DisableProgramGroupPage=yes
WizardStyle=modern
UninstallDisplayIcon={app}\TellMeFast.exe
SetupIconFile=..\speaker.ico
OutputDir=..\artifacts\dist
OutputBaseFilename=TellMeFast-{#AppVersion}-Setup-x64
Compression=lzma2
SolidCompression=yes
AppMutex=Local\TellMeFast.Tray
CloseApplications=yes

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; Flags: unchecked

[Files]
Source: "..\artifacts\app\TellMeFast.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\artifacts\app\licenses\*"; DestDir: "{app}\licenses"; Flags: recursesubdirs ignoreversion

[Registry]
Root: HKCU; Subkey: "Software\Tor-del\TellMeFast"; ValueType: string; ValueName: "InstallPath"; ValueData: "{app}"; Flags: uninsdeletevalue uninsdeletekeyifempty
Root: HKCU; Subkey: "Software\Tor-del\TellMeFast"; ValueType: string; ValueName: "InstallLanguage"; ValueData: "{language}"; Flags: createvalueifdoesntexist uninsdeletevalue uninsdeletekeyifempty

[Icons]
Name: "{userprograms}\Tell Me Fast"; Filename: "{app}\TellMeFast.exe"
Name: "{userdesktop}\Tell Me Fast"; Filename: "{app}\TellMeFast.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\TellMeFast.exe"; Description: "{cm:LaunchProgram,Tell Me Fast}"; Flags: nowait postinstall skipifsilent

[Code]
procedure CurUninstallStepChanged(Step: TUninstallStep);
var
  Existing: String;
  RunKey: String;
begin
  if Step = usUninstall then begin
    RunKey := 'Software\Microsoft\Windows\CurrentVersion\Run';
    if RegQueryStringValue(HKCU, RunKey, 'TellMeFast', Existing) then
      if CompareText(Existing, ExpandConstant('"{app}\TellMeFast.exe" --tray')) = 0 then
        RegDeleteValue(HKCU, RunKey, 'TellMeFast');
  end;
end;
