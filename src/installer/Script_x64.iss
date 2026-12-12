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
const
  AttributeDirectory = $10;
  AttributeReparsePoint = $400;
  InvalidAttributes = $FFFFFFFF;

function ReadFileAttributes(const FileName: String): Cardinal;
  external 'GetFileAttributesW@kernel32.dll stdcall';

function IsLocalDrivePath(const Path: String): Boolean;
begin
  Result := (Length(Path) >= 3);
  if Result then
    Result := (Pos(Uppercase(Copy(Path, 1, 1)), 'ABCDEFGHIJKLMNOPQRSTUVWXYZ') > 0) and
              (Copy(Path, 2, 2) = ':\');
end;

function IsPlainDirectoryChain(const Path: String): Boolean;
var
  Current, Parent: String;
  Attributes: Cardinal;
begin
  Result := False;
  if not IsLocalDrivePath(Path) then Exit;
  Current := Path;
  while True do
  begin
    Attributes := ReadFileAttributes(Current);
    if (Attributes = InvalidAttributes) or
       ((Attributes and AttributeDirectory) = 0) or
       ((Attributes and AttributeReparsePoint) <> 0) then Exit;
    if Length(Current) = 3 then
    begin
      Result := True;
      Exit;
    end;
    Parent := ExtractFileDir(Current);
    if (Length(Parent) < 3) or (Length(Parent) >= Length(Current)) then Exit;
    Current := Parent;
  end;
end;

function IsMissingLeaf(const Path: String): Boolean;
var
  Attributes: Cardinal;
begin
  Attributes := ReadFileAttributes(Path);
  Result := False;
  if Attributes = InvalidAttributes then
    Result := DLLGetLastError = 2; { ERROR_FILE_NOT_FOUND; other errors fail closed }
end;

function ExpectedForkRoot: String;
begin
  Result := ExpandConstant('{localappdata}\Programs\{#ForkIdentity}');
end;

function HasSafeFreshDestination(const Path: String): Boolean;
var
  Parent, LocalRoot: String;
begin
  Result := False;
  if not IsLocalDrivePath(Path) then Exit;
  Parent := ExtractFileDir(Path);
  LocalRoot := ExtractFileDir(Parent);
  if not IsPlainDirectoryChain(LocalRoot) then Exit;
  { Programs may not exist on a fresh profile; only allow a missing leaf. }
  if IsMissingLeaf(Parent) then
  begin
    Result := True;
    Exit;
  end;
  if not IsPlainDirectoryChain(Parent) then Exit;
  Result := IsMissingLeaf(Path);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  ExpectedRoot: String;
begin
  Result := '';
  ExpectedRoot := ExpectedForkRoot;
  if CompareText(ExpandConstant('{app}'), ExpectedRoot) <> 0 then
    Result := 'Only the default per-user fork installation directory is supported.'
  else if not HasSafeFreshDestination(ExpectedRoot) then
    Result := 'Destination exists or its ancestor chain cannot be safely verified.'
  else if RegKeyExists(HKCU64, '{#ForkUninstallKey}') or
          RegKeyExists(HKLM64, '{#ForkUninstallKey}') or
          RegKeyExists(HKCU32, '{#ForkUninstallKey}') or
          RegKeyExists(HKLM32, '{#ForkUninstallKey}') then
    Result := 'An existing fork registration requires a separately verified upgrade path.';
end;

function InitializeUninstall: Boolean;
var
  ExpectedRoot, RegisteredRoot: String;
begin
  Result := False;
  ExpectedRoot := ExpectedForkRoot;
  if CompareText(ExpandConstant('{app}'), ExpectedRoot) <> 0 then Exit;
  if not IsPlainDirectoryChain(ExpectedRoot) then Exit;
  if not RegQueryStringValue(HKCU64, '{#ForkUninstallKey}',
      'Inno Setup: App Path', RegisteredRoot) then Exit;
  if CompareText(RegisteredRoot, ExpectedRoot) <> 0 then Exit;
  if CheckForMutexes('Local\AEnigmatrices.Lively.Core') then Exit;
  Result := True;
end;

; No custom deletion, prerequisite execution, autolaunch, process termination
; or upstream registry access. Uninstall destination check is not a guarantee
; about descendants or races. Verify explicit payload and uninstall log later.
