[Setup]
AppId=com.github.ifmelate.sharpcell.studio
AppName=SharpCell Studio
AppVersion={#StudioVersion}
DefaultDirName={localappdata}\Programs\SharpCell Studio
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
UninstallDisplayIcon={app}\SharpCell.Studio.exe
Compression=lzma2
SolidCompression=yes

[Files]
Source: "{#SourceDirPath}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{userprograms}\SharpCell Studio"; Filename: "{app}\SharpCell.Studio.exe"
