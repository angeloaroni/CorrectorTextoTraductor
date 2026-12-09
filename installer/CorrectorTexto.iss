; Instalador de CorrectorTexto (Inno Setup 6).
; Lo compila build-release.ps1, que le pasa la versión y la carpeta de la publicación:
;   ISCC.exe /DAppVersion=1.6.0 /DSourceDir=..\artifacts\app installer\CorrectorTexto.iss

#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\artifacts\app"
#endif

#define AppName "CorrectorTexto"
#define AppExe "CorrectorTexto.exe"
#define AppUrl "https://github.com/angeloaroni/CorrectorTextoTraductor"

[Setup]
AppId={{6C3B7E2A-4F1D-4B8E-9A55-C0A7E1D2F3B4}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisherURL={#AppUrl}
AppSupportURL={#AppUrl}
AppUpdatesURL={#AppUrl}/releases
; Instalación por usuario: no necesita permisos de administrador.
PrivilegesRequired=lowest
DefaultDirName={localappdata}\Programs\{#AppName}
DisableDirPage=yes
DisableProgramGroupPage=yes
DefaultGroupName={#AppName}
UninstallDisplayIcon={app}\{#AppExe}
SetupIconFile=..\assets\CorrectorTexto.ico
UninstallDisplayName={#AppName}
OutputDir=..\artifacts
OutputBaseFilename=CorrectorTexto-Setup-{#AppVersion}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
; Cierra la app si está abierta (misma exclusión mutua que usa el programa) y la vuelve a abrir al acabar.
AppMutex=CorrectorTexto_SingleInstance
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "spanish"; MessagesFile: "compiler:Languages\Spanish.isl"

[Tasks]
Name: "autostart"; Description: "Iniciar CorrectorTexto con Windows"; GroupDescription: "Opciones:"

[Files]
Source: "{#SourceDir}\{#AppExe}"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{userprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"

[Registry]
; "Iniciar con Windows" (la propia app también lo puede cambiar en Ajustes).
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "{#AppName}"; \
  ValueData: """{app}\{#AppExe}"""; Tasks: autostart; Flags: uninsdeletevalue

[Run]
; Instalación normal: casilla "Abrir CorrectorTexto" al terminar.
Filename: "{app}\{#AppExe}"; Description: "Abrir {#AppName}"; Flags: nowait postinstall skipifsilent
; Actualización silenciosa desde la propia app: se vuelve a abrir sola.
Filename: "{app}\{#AppExe}"; Flags: nowait; Check: WizardSilent

[UninstallRun]
Filename: "{cmd}"; Parameters: "/C taskkill /IM {#AppExe} /F"; Flags: runhidden; RunOnceId: "StopApp"
; Quita el registro de notificaciones de Windows de la app.
Filename: "{app}\{#AppExe}"; Parameters: "--cleanup-notifications"; Flags: runhidden waituntilterminated; RunOnceId: "CleanupToasts"

[UninstallDelete]
; Los ajustes del usuario (%APPDATA%\CorrectorTexto) se conservan a propósito.
Type: filesandordirs; Name: "{app}"
