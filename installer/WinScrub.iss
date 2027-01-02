; WinScrub Inno Setup installer script
; Supports x64, x86, and ARM64 architectures
; Builds both net10 (modern Windows) and net48 (Windows 7 SP1 / 8.1) variants
; from the same script using pre-built staging payloads.

#define AppName "WinScrub"
#define AppPublisher "OscarHRT"
; Allow the release workflow to override the version with /DAppVersion=<version>.
#ifndef AppVersion
  #define AppVersion "0.1.2"
#endif
#define AppExeName "WinScrub.exe"
#define CliExeName "cli.winscrub.exe"

; Architecture is passed from the build script: -DArch=x64 | x86 | arm64
#ifndef Arch
  #error "Arch must be defined (x64, x86, or arm64)"
#endif

[Setup]
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher={#AppPublisher}
AppPublisherURL=https://github.com/oscarhrt/WinScrub
AppSupportURL=https://github.com/oscarhrt/WinScrub/issues
AppUpdatesURL=https://github.com/oscarhrt/WinScrub/releases
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
OutputBaseFilename=WinScrub-{#AppVersion}-{#Arch}-setup
Compression=lzma
SolidCompression=yes
WizardStyle=modern
PrivilegesRequired=admin
ArchitecturesAllowed={#Arch}
ArchitecturesInstallIn64BitMode=x64 arm64
DisableProgramGroupPage=yes
LicenseFile=..\LICENSE
InfoBeforeFile=..\docs\PRIVACY.iss.txt
SetupIconFile=..\assets\app.ico

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "japanese"; MessagesFile: "compiler:Languages\Japanese.isl"
Name: "korean"; MessagesFile: "compiler:Languages\Korean.isl"
Name: "german"; MessagesFile: "compiler:Languages\German.isl"
Name: "french"; MessagesFile: "compiler:Languages\French.isl"
Name: "spanish"; MessagesFile: "compiler:Languages\Spanish.isl"
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"
Name: "italian"; MessagesFile: "compiler:Languages\Italian.isl"
Name: "brazilianportuguese"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"
Name: "chinesesimplified"; MessagesFile: "Languages\ChineseSimplified.isl"
Name: "chinesetraditional"; MessagesFile: "Languages\ChineseTraditional.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked
Name: "quicklaunchicon"; Description: "{cm:CreateQuickLaunchIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked; OnlyBelowVersion: 0,6.1

[Files]
; ---- net10 self-contained payload (Windows 10 1607+ / 11) ----
Source: "..\staging\payload-net10\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs; Check: IsModernWindows
; ---- net48 payload (Windows 7 SP1 / 8.1) ----
Source: "..\staging\payload-net48\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs; Check: IsLegacyWindows

; .NET Framework 4.8 offline installer (bundled, only installed on legacy Windows if needed)
Source: "..\staging\dotnetfx\NDP48-x86-x64-AllOS-ENU.exe"; DestDir: "{tmp}"; Flags: deleteafterinstall; Check: NeedsDotNet48Bootstrap

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\{#AppExeName}"; WorkingDir: "{app}"; Comment: "WinScrub disk cleanup utility"
Name: "{group}\{cm:UninstallProgram,{#AppName}}"; Filename: "{uninstallexe}"
Name: "{commondesktop}\{#AppName}"; Filename: "{app}\{#AppExeName}"; WorkingDir: "{app}"; Tasks: desktopicon
Name: "{userappdata}\Microsoft\Internet Explorer\Quick Launch\{#AppName}"; Filename: "{app}\{#AppExeName}"; WorkingDir: "{app}"; Tasks: quicklaunchicon

[Run]
; Install .NET Framework 4.8 if missing on legacy Windows
Filename: "{tmp}\NDP48-x86-x64-AllOS-ENU.exe"; Parameters: "/q /norestart /ChainingPackage ""WinScrub Setup"""; StatusMsg: "Installing .NET Framework 4.8..."; Flags: waituntilterminated runascurrentuser; Check: NeedsDotNet48Bootstrap
; Launch WinScrub after install (optional).
; postinstall entries default to the original (non-elevated) user token, but
; WinScrub.exe requires administrator via its manifest; launching it that way
; fails with CreateProcess error 740. runascurrentuser inherits Setup's
; elevated token and shellexec lets Windows handle elevation if needed.
Filename: "{app}\{#AppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(AppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent runascurrentuser shellexec

[UninstallDelete]
Type: filesandordirs; Name: "{app}"

[Code]
var
  DotNet48Missing: Boolean;

function IsModernWindows: Boolean;
begin
  { Windows 10 is major version 10; Windows 7 is 6.1 and 8.1 is 6.3. }
  Result := (GetWindowsVersion shr 24) >= 10;
end;

function IsLegacyWindows: Boolean;
begin
  Result := not IsModernWindows;
end;

function IsDotNet48Installed: Boolean;
var
  Release: Cardinal;
begin
  Result := RegQueryDWordValue(HKLM, 'SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full', 'Release', Release);
  if Result then
    Result := (Release >= 528040) { 4.8 or later }
  else
    Result := False;
end;

function NeedsDotNet48Bootstrap: Boolean;
begin
  Result := IsLegacyWindows and not IsDotNet48Installed;
  DotNet48Missing := Result;
end;

function InitializeSetup: Boolean;
var
  Msg: String;
begin
  Result := True;
  { Show a warning if installing net48 payload on Windows 10+ (shouldn't happen due to Check) }
  if IsLegacyWindows and DotNet48Missing then
  begin
    Msg := 'This installer will also install .NET Framework 4.8 (required for WinScrub on Windows 7 / 8.1).' + #13#10 +
           'The .NET Framework installer requires an internet connection to download additional components.' + #13#10#13#10 +
           'Continue?';
    if not MsgBox(Msg, mbConfirmation, MB_YESNO) = IDYES then
      Result := False;
  end;
end;

procedure CurPageChanged(CurPageID: Integer);
begin
  if CurPageID = wpReady then
  begin
    { Optionally log what payload will be installed }
  end;
end;

function NextButtonClick(CurPageID: Integer): Boolean;
begin
  Result := True;
end;