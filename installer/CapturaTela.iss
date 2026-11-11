; =============================================================
; Instalador do CapturaTela (Inno Setup 6)
;
; Não compile este arquivo direto: use o build-installer.ps1
; na raiz do repositório. Ele publica o app e passa a versão
; e as pastas para cá.
; =============================================================

#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif

#ifndef PublishDir
  #define PublishDir "..\artifacts\publish"
#endif

#ifndef OutputDir
  #define OutputDir "..\artifacts\installer"
#endif

#define AppName "CapturaTela"
#define AppExe "CapturaTela.exe"


[Setup]
; Identificador fixo do app. NÃO altere: é ele que faz uma nova
; versão atualizar a instalação existente em vez de duplicar.
AppId={{47C99DCC-C7E4-4BC5-BA8C-AC1DBE5B5F8F}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher={#AppName}
VersionInfoVersion={#AppVersion}

; Instala só para o usuário atual, sem pedir administrador
; (%LOCALAPPDATA%\Programs\CapturaTela). Quem quiser pode
; escolher instalar para todos os usuários.
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
DefaultDirName={autopf}\{#AppName}
DisableProgramGroupPage=yes

; Windows 10 2004 ou mais novo (exigido pelo OCR), 64 bits
MinVersion=10.0.19041
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible

OutputDir={#OutputDir}
OutputBaseFilename=CapturaTela-Setup-{#AppVersion}
SetupIconFile=..\CapturaTela\Assets\logo.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}

Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern

; Fecha o CapturaTela se estiver aberto (inclusive na bandeja)
CloseApplications=yes
RestartApplications=no


[Languages]
Name: "ptbr"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"


[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked
Name: "startup"; Description: "Iniciar o CapturaTela junto com o Windows (fica na bandeja)"; GroupDescription: "Inicialização:"


[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs


[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon


[Registry]
; Mesmo formato que o app grava em "Iniciar com o Windows"
; (Services\StartupService.cs), então o botão do app e o
; instalador continuam combinando.
; Nas atualizações automáticas (modo silencioso) não mexe nessa
; opção: vale o que o usuário escolheu no app.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "{#AppName}"; ValueData: """{app}\{#AppExe}"" --minimized"; Tasks: startup; Flags: uninsdeletevalue; Check: not WizardSilent


[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent

; Atualização automática (silenciosa): reabre o app, a não ser que
; ela tenha sido feita ao sair do app (/relaunch=0).
Filename: "{app}\{#AppExe}"; Flags: nowait; Check: ShouldRelaunch


[Code]
// O CapturaTela fica rodando na bandeja mesmo com a janela
// fechada. Encerra o processo antes de instalar/desinstalar
// para os arquivos não ficarem presos.
procedure CloseRunningApp();
var
  ResultCode: Integer;
begin
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM {#AppExe}', '',
       SW_HIDE, ewWaitUntilTerminated, ResultCode);
end;

// Usado pela atualização automática (Services\UpdateService.cs)
function ShouldRelaunch(): Boolean;
begin
  Result := WizardSilent and (ExpandConstant('{param:relaunch|1}') <> '0');
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  CloseRunningApp();
  Result := '';
end;

function InitializeUninstall(): Boolean;
begin
  CloseRunningApp();
  Result := True;
end;

// Remove a inicialização automática mesmo que ela tenha sido
// ativada pelo próprio app (e não pelo instalador).
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usPostUninstall then
    RegDeleteValue(HKEY_CURRENT_USER,
      'Software\Microsoft\Windows\CurrentVersion\Run', '{#AppName}');
end;
