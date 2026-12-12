; Inno Setup — fork installer design, not yet an authorized packaging path.
; Historical installer is preserved in git history. Original project remains GPLv3.
#error Fork packaging blocked pending verified payload, version, prerequisite and acceptance gates

#define ForkIdentity "AEnigmatrices.Lively"
#define ForkDisplayName "Lively Wallpaper (personal fork)"
#define ForkAppId "85D402CC-822C-5AE3-8720-743496EC35FD"
#define ForkCoreExe "AEnigmatrices.Lively.Core.exe"
#define ForkUninstallKey "Software\Microsoft\Windows\CurrentVersion\Uninstall\{" + ForkAppId + "}_is1"

[Setup]
AppId={{{#ForkAppId}}
AppName={#ForkDisplayName}
AppVersion={#ForkReleaseVersion}
AppPublisher=AEnigmatrices
AppPublisherURL=https://github.com/AEnigmatrices/lively
AppSupportURL=https://github.com/AEnigmatrices/lively
DefaultDirName={localappdata}\Programs\{#ForkIdentity}
ArchitecturesAllowed=x64os
ArchitecturesInstallIn64BitMode=x64os
MinVersion=10.0.22000
PrivilegesRequired=lowest
DisableDirPage=yes
UsePreviousAppDir=no
DefaultGroupName={#ForkIdentity}
DisableProgramGroupPage=yes
UsePreviousGroup=no
OutputBaseFilename=AEnigmatrices.Lively.Setup.x64
AppMutex=Local\AEnigmatrices.Lively.Core
CloseApplications=no
RestartApplications=no
UninstallDisplayIcon={app}\{#ForkCoreExe}
SetupIconFile=Icons\appicon_96.ico
Compression=lzma2
SolidCompression=yes
WizardStyle=modern

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"; LicenseFile: "License\License.txt"

[Files]
; A future verified staging manifest must enumerate the payload explicitly.
; No wildcard ingestion of historical Release folders or prerequisite execution.
#include "verified-fork-payload.iss"

[Icons]
Name: "{userprograms}\{#ForkIdentity}"; Filename: "{app}\{#ForkCoreExe}"

[Registry]
; Do not create a startup value. Remove only this fork value on uninstall.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "{#ForkIdentity}"; Flags: uninsdeletevalue

[Code]
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  ExpectedRoot: String;
begin
  Result := '';
  ExpectedRoot := ExpandConstant('{localappdata}\Programs\{#ForkIdentity}');
  if CompareText(ExpandConstant('{app}'), ExpectedRoot) <> 0 then
    Result := 'Only the default per-user fork installation directory is supported.'
  else if DirExists(ExpectedRoot) or FileExists(ExpectedRoot) then
    Result := 'The fork installation directory already exists. Fresh installation only.'
  else if RegKeyExists(HKCU64, '{#ForkUninstallKey}') or
          RegKeyExists(HKLM64, '{#ForkUninstallKey}') or
          RegKeyExists(HKCU32, '{#ForkUninstallKey}') or
          RegKeyExists(HKLM32, '{#ForkUninstallKey}') then
    Result := 'An existing fork registration requires a separately verified upgrade path.';
end;

; No custom uninstall logic, data deletion, prerequisite execution, autolaunch,
; process termination or upstream registry access. Default Inno file uninstall
; behavior still requires path/reparse and interactive safety verification.
