; Inno Setup script for Simple Database Replicator
; Requires Inno Setup 6.x (https://innosetup.com)
;
; The installer is built from a self-contained .NET publish output:
;   dotnet build Extensions/PgLogical/Replicator.PgLogical.csproj -c Release
;   dotnet publish SimpleDatabaseReplicator.csproj -c Release -r win-x64 --self-contained true -o publish
;
; Version is injected by CI (or manually):
;   iscc /DAppVersion=1.2.3 "Install Script.iss"

#ifndef AppVersion
  #define AppVersion "0.0.0-dev"
#endif

#define MyAppName "Simple Database Replicator"
#define MyAppPublisher "Gustavo Augusto Hennig"
#define MyAppURL "https://github.com/GustavoHennig/SimpleDatabaseReplicator"
#define MyAppExeName "SimpleDatabaseReplicator.exe"

[Setup]
; AppId kept from the original 2018 installer so upgrades replace the old installation
AppId={{A64A6FA0-D46B-4494-B3F2-3F99DBCCAF96}
AppName={#MyAppName}
AppVersion={#AppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}
AppUpdatesURL={#MyAppURL}
AppCopyright=Copyright (C) 2006-2026 Gustavo Augusto Hennig
LicenseFile=LICENSE
SetupIconFile=logo.ico
UninstallDisplayName={#MyAppName}
UninstallDisplayIcon={app}\{#MyAppExeName}
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
; .NET 11 requires Windows 10 or later
MinVersion=10.0
ArchitecturesInstallIn64BitMode=x64
; Allow installing per-machine (admin) or per-user (no admin), user chooses
PrivilegesRequired=admin
PrivilegesRequiredOverridesAllowed=dialog commandline
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
OutputDir=Output
OutputBaseFilename=SimpleDatabaseReplicator-Setup-{#AppVersion}

[Languages]
Name: english; MessagesFile: compiler:Default.isl
Name: brazilianportuguese; MessagesFile: compiler:Languages\BrazilianPortuguese.isl

[Tasks]
Name: pglogical; Description: "pglogical for PostgreSQL"; GroupDescription: "Optional tools:"; Flags: unchecked
Name: desktopicon; Description: {cm:CreateDesktopIcon}; GroupDescription: {cm:AdditionalIcons}; Flags: unchecked

[InstallDelete]
Type: files; Name: "{app}\extensions\Replicator.PgLogical.dll"; Tasks: not pglogical
; Remove files left behind by the old (.NET Framework, 2018) installer
Type: files; Name: "{app}\Microsoft.Threading.Tasks*.dll"
Type: files; Name: "{app}\Mono.Security.dll"
Type: files; Name: "{app}\mysql.data.dll"
Type: files; Name: "{app}\Npgsql.dll"
Type: files; Name: "{app}\policy.2.0.Npgsql.dll"
Type: files; Name: "{app}\System.Data.SQLite.dll"
Type: files; Name: "{app}\System.Threading.Tasks.Extensions.dll"
Type: files; Name: "{app}\Oracle.ManagedDataAccess.dll"
Type: files; Name: "{app}\FirebirdSql.Data.FirebirdClient.dll"

[Files]
; Self-contained publish output (app binaries, all NuGet dependencies and native libraries)
; NOTE: Don't use "Flags: ignoreversion" on any shared system files
Source: "Extensions\PgLogical\bin\Release\net11.0\Replicator.PgLogical.dll"; DestDir: "{app}\extensions"; Tasks: pglogical; Flags: ignoreversion
Source: "publish\*"; Excludes: "\extensions\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[INI]
Filename: {app}\Replicator.url; Section: InternetShortcut; Key: URL; String: {#MyAppURL}

[Icons]
Name: {group}\{#MyAppName}; Filename: {app}\{#MyAppExeName}
Name: {group}\{cm:ProgramOnTheWeb,{#MyAppName}}; Filename: {app}\Replicator.url
Name: {group}\{cm:UninstallProgram,{#MyAppName}}; Filename: {uninstallexe}
Name: {autodesktop}\{#MyAppName}; Filename: {app}\{#MyAppExeName}; Tasks: desktopicon

[Run]
Filename: {app}\{#MyAppExeName}; Description: {cm:LaunchProgram,{#MyAppName}}; Flags: nowait postinstall skipifsilent

[UninstallDelete]
Type: files; Name: {app}\Replicator.url
