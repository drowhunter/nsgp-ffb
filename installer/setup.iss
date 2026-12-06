[Setup]
AppId=NsgpWheel
AppName=New Star GP Wheel
AppVersion={#ModVersion}
VersionInfoVersion={#ModVersion}.0
VersionInfoProductVersion={#ModVersion}.0
VersionInfoProductTextVersion={#ModVersion}
VersionInfoTextVersion={#ModVersion}
DefaultDirName={code:DetectGame}
DisableDirPage=no
AppendDefaultDirName=no
UsePreviousAppDir=no
DirExistsWarning=no
Uninstallable=no
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\build
OutputBaseFilename=NsgpWheel_{#ModVersion}_Setup
Compression=lzma2
WizardStyle=modern
CloseApplications=no

[Messages]
SelectDirDesc=Select the New Star GP game folder.
SelectDirLabel3=Setup looks for New Star GP in your Steam libraries. Browse to the folder containing NSGP.exe if needed.

[Files]
Source: "{#LoaderDir}\winhttp.dll"; DestDir: "{app}"; Flags: ignoreversion; Check: NeedsLoader
Source: "{#LoaderDir}\doorstop_config.ini"; DestDir: "{app}"; Flags: ignoreversion; Check: NeedsLoader
Source: "{#LoaderDir}\.doorstop_version"; DestDir: "{app}"; Flags: ignoreversion; Check: NeedsLoader
Source: "{#LoaderDir}\BepInEx\core\*"; DestDir: "{app}\BepInEx\core"; Flags: ignoreversion; Check: NeedsLoader
Source: "licenses\*.txt"; DestDir: "{app}\BepInEx\licenses"; Check: NeedsLoader
Source: "licenses\UnityDoorstop-4.3.0-source.zip"; DestDir: "{app}\BepInEx\licenses"; Check: NeedsLoader
Source: "{#PluginDir}\NsgpWheel.dll"; DestDir: "{code:ModDirectory}"; Flags: ignoreversion
Source: "{#PluginDir}\README.md"; DestDir: "{code:ModDirectory}"; Flags: ignoreversion
Source: "{#PluginDir}\docs\images\*.png"; DestDir: "{code:ModDirectory}\docs\images"; Flags: ignoreversion
Source: "{#PluginDir}\NsgpDirectInput.dll"; DestDir: "{code:ModDirectory}"; Flags: ignoreversion

[Code]
var
  InstallLoader: Boolean;
  ModDir: String;

function GameAt(Folder: String): String;
begin
  Result := '';
  if FileExists(AddBackslash(Folder) + 'NSGP.exe') then Result := Folder
  else if FileExists(AddBackslash(Folder) + 'release\NSGP.exe') then
    Result := AddBackslash(Folder) + 'release';
end;

function VdfValue(Line, Key: String): String;
var
  Prefix: String;
begin
  Result := '';
  Line := Trim(Line);
  Prefix := '"' + Key + '"';
  if Pos(Prefix, Line) <> 1 then Exit;
  Line := Trim(Copy(Line, Length(Prefix) + 1, Length(Line)));
  if (Length(Line) < 2) or (Line[1] <> '"') then Exit;
  Delete(Line, 1, 1);
  if Pos('"', Line) = 0 then Exit;
  Result := Copy(Line, 1, Pos('"', Line) - 1);
  StringChangeEx(Result, '\\', '\', True);
end;

function GameInLibrary(LibraryRoot: String): String;
var
  Apps, Name: String;
  Lines: TArrayOfString;
  I: Integer;
begin
  Apps := AddBackslash(LibraryRoot) + 'steamapps\';
  Result := '';
  if LoadStringsFromFile(Apps + 'appmanifest_2217580.acf', Lines) then
    for I := 0 to GetArrayLength(Lines) - 1 do begin
      Name := VdfValue(Lines[I], 'installdir');
      if Name <> '' then begin
        Result := GameAt(Apps + 'common\' + Name);
        if Result <> '' then Exit;
      end;
    end;
  Result := GameAt(Apps + 'common\New Star GP');
end;

function DetectGame(Param: String): String;
var
  Steam, LibraryRoot: String;
  Lines: TArrayOfString;
  I: Integer;
begin
  if not RegQueryStringValue(HKCU, 'Software\Valve\Steam', 'SteamPath', Steam) then
    if not RegQueryStringValue(HKLM32, 'Software\Valve\Steam', 'InstallPath', Steam) then
      Steam := ExpandConstant('{commonpf32}\Steam');
  Result := GameInLibrary(Steam);
  if Result <> '' then Exit;
  if LoadStringsFromFile(AddBackslash(Steam) + 'steamapps\libraryfolders.vdf', Lines) then
    for I := 0 to GetArrayLength(Lines) - 1 do begin
      LibraryRoot := VdfValue(Lines[I], 'path');
      if LibraryRoot <> '' then begin
        Result := GameInLibrary(LibraryRoot);
        if Result <> '' then Exit;
      end;
    end;
  Result := AddBackslash(Steam) + 'steamapps\common\New Star GP';
end;

function NeedsLoader: Boolean;
begin
  Result := InstallLoader;
end;

function ModDirectory(Param: String): String;
begin
  Result := ModDir;
end;

function CheckGame: String;
var
  Game, Config, Target, Core, Enabled: String;
  MS, LS: Cardinal;
begin
  Game := AddBackslash(WizardDirValue);
  Log('Checking game folder ' + Game);
  Config := Game + 'doorstop_config.ini';
  InstallLoader := not FileExists(Config);
  Result := 'Select the game folder containing NSGP.exe and NSGP_Data.';
  if not FileExists(Game + 'NSGP.exe') or not DirExists(Game + 'NSGP_Data') then Exit;
  if InstallLoader then begin
    Result := 'Found existing loader files without doorstop_config.ini. Repair or remove the existing loader before installing.';
    if DirExists(Game + 'BepInEx') or FileExists(Game + 'winhttp.dll') or
       FileExists(Game + '.doorstop_version') or FileExists(Game + 'version.dll') then Exit;
    ModDir := Game + 'BepInEx\plugins\NsgpWheel';
  end else begin
    Target := GetIniString('General', 'target_assembly', '', Config);
    Enabled := GetIniString('General', 'enabled', 'true', Config);
    if Target = '' then begin
      Target := GetIniString('UnityDoorstop', 'targetAssembly', '', Config);
      Enabled := GetIniString('UnityDoorstop', 'enabled', 'true', Config);
    end;
    Result := 'Doorstop is disabled. Enable your existing BepInEx installation before installing the mod.';
    if (CompareText(Trim(Enabled), 'true') <> 0) and (Trim(Enabled) <> '1') then Exit;
    Target := RemoveQuotes(Trim(Target));
    StringChangeEx(Target, '/', '\', True);
    if ExtractFileDrive(Target) = '' then Target := Game + Target;
    Target := ExpandFileName(Target);
    Core := ExtractFileDir(Target);
    Result := 'doorstop_config.ini must point to an installed BepInEx 5 preloader in its core folder. Check the configured path before installing.';
    if (CompareText(ExtractFileName(Target), 'BepInEx.Preloader.dll') <> 0) or
       (CompareText(ExtractFileName(Core), 'core') <> 0) or not FileExists(Target) then Exit;
    if not GetVersionNumbers(Core + '\BepInEx.dll', MS, LS) then Exit;
    if MS shr 16 <> 5 then Exit;
    ModDir := ExtractFileDir(Core) + '\plugins\NsgpWheel';
  end;
  Result := '';
end;

function NextButtonClick(CurPageID: Integer): Boolean;
var
  Problem: String;
begin
  Result := True;
  if CurPageID = wpSelectDir then begin
    Problem := CheckGame;
    Result := Problem = '';
    if not Result then SuppressibleMsgBox(Problem, mbError, MB_OK, IDOK);
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := CheckGame;
end;
