; =====================================================================================
;  Spantwerk - Windows-installer (Inno Setup 6.3 of nieuwer, https://jrsoftware.org/isdl.php)
;  Wordt gebouwd door bouwen.bat (na dotnet publish). Afbeeldingen: assets\ (python tools\maak_logo.py).
; =====================================================================================
#define AppName      "Spantwerk"
#define AppVersion   "4.1.0"
#define AppExe       "Spantwerk.exe"
#define AppPublisher "Spantwerk"
#define AppOmschr    "Vakwerken ontwerpen, berekenen en bouwen"
#define Img          "..\assets\installer\"

[Setup]
AppId={{3E8B2C41-9F6A-4D7B-8C15-2A4F6E9D7B30}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher={#AppPublisher}
AppCopyright=(c) 2026 {#AppPublisher}
AppComments={#AppOmschr}
VersionInfoVersion={#AppVersion}.0
VersionInfoProductName={#AppName}
VersionInfoDescription={#AppName} installatie
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
DisableWelcomePage=no
OutputDir=..\publish
OutputBaseFilename=Spantwerk_Setup_{#AppVersion}
SetupIconFile=..\assets\Spantwerk.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName} {#AppVersion}
WizardStyle=modern
WizardSizePercent=110
WizardImageFile={#Img}wizard_groot_100.bmp,{#Img}wizard_groot_125.bmp,{#Img}wizard_groot_150.bmp,{#Img}wizard_groot_175.bmp,{#Img}wizard_groot_200.bmp
WizardSmallImageFile={#Img}wizard_klein_100.bmp,{#Img}wizard_klein_125.bmp,{#Img}wizard_klein_150.bmp,{#Img}wizard_klein_175.bmp,{#Img}wizard_klein_200.bmp
WizardImageStretch=no
Compression=lzma2/ultra64
SolidCompression=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
ChangesAssociations=yes
CloseApplications=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog commandline
LicenseFile=licentie.txt

[Languages]
#if FileExists(CompilerPath + "Languages\Dutch.isl")
Name: "nl"; MessagesFile: "compiler:Languages\Dutch.isl"
#endif
Name: "en"; MessagesFile: "compiler:Default.isl"

[CustomMessages]
nl.Welkom=Deze wizard installeert {#AppName} {#AppVersion} op uw computer.%n%n{#AppOmschr}: staafkrachten, profielkeuze in staal en aluminium, projecteisen (KUBO, Octatube, Mammoet), 3D-weergave en export naar SolidWorks.%n%nKlik op Volgende om verder te gaan.
en.Welkom=This wizard installs {#AppName} {#AppVersion}.%n%nTruss design: member forces, section selection in steel and aluminium, 3D view and SolidWorks export.%n%nClick Next to continue.
nl.Koppeling=Projecten (.vwp) openen met {#AppName}
en.Koppeling=Open project files (.vwp) with {#AppName}
nl.GroepKoppeling=Bestandskoppeling:
en.GroepKoppeling=File association:

[Messages]
nl.WelcomeLabel2={cm:Welkom}
en.WelcomeLabel2={cm:Welkom}
nl.FinishedLabel={#AppName} is geinstalleerd en staat in het Startmenu.%n%nTip: kies op het lint een project (KUBO, Octatube of Mammoet) om meteen te beginnen.
en.FinishedLabel={#AppName} has been installed. You can find it in the Start menu.

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"
Name: "fileassoc"; Description: "{cm:Koppeling}"; GroupDescription: "{cm:GroepKoppeling}"

[Files]
Source: "..\publish\{#AppExe}"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\README.md"; DestDir: "{app}"; DestName: "LEESMIJ.md"; Flags: ignoreversion
Source: "..\assets\logo.png"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"; Comment: "{#AppOmschr}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon; Comment: "{#AppOmschr}"

[Registry]
Root: HKA; Subkey: "Software\Classes\.vwp"; ValueType: string; ValueName: ""; ValueData: "Spantwerk.Project"; Flags: uninsdeletevalue; Tasks: fileassoc
Root: HKA; Subkey: "Software\Classes\Spantwerk.Project"; ValueType: string; ValueName: ""; ValueData: "Spantwerk-project"; Flags: uninsdeletekey; Tasks: fileassoc
Root: HKA; Subkey: "Software\Classes\Spantwerk.Project\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: "{app}\{#AppExe},0"; Tasks: fileassoc
Root: HKA; Subkey: "Software\Classes\Spantwerk.Project\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\{#AppExe}"" ""%1"""; Tasks: fileassoc

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent
