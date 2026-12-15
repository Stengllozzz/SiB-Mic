; Скрипт установщика SiB-Mic для Inno Setup 6.
; Собирается через installer\build.ps1: он публикует exe, скачивает VB-CABLE и ADB
; и передаёт версию параметром /DAppVersion=...
; Все пользовательские строки — на русском языке.

#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif

#define AppName "SiB-Mic"
#define AppPublisher "SiB-Mic"
#define AppUrl "https://github.com/Stengllozzz/SiB-Mic"
#define AppExeName "SiBMic.exe"
; Ключ удаления VB-CABLE в реестре (создаёт официальный установщик VB-Audio).
#define VbCableUninstallKey "VB:VBCABLE {87459874-1236-4469}"

[Setup]
; Постоянный AppId: по нему Windows узнаёт установленную копию при обновлении.
AppId={{8E4B6C1A-5D2F-4E7A-9C3B-1F6D2A7E9B44}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher={#AppPublisher}
AppPublisherURL={#AppUrl}
AppSupportURL={#AppUrl}
AppUpdatesURL={#AppUrl}
VersionInfoVersion={#AppVersion}
VersionInfoProductName={#AppName}
VersionInfoDescription=Установщик {#AppName}
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
DisableWelcomePage=no
; Установка в Program Files требует прав администратора.
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
OutputDir=..\build\installer
OutputBaseFilename=SiBMic-Setup-{#AppVersion}
SetupIconFile=..\src\SiBMic.App\Assets\app.ico
UninstallDisplayIcon={app}\{#AppExeName}
UninstallDisplayName={#AppName}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
; Если программа запущена, установщик попросит её закрыть.
CloseApplications=yes
RestartApplications=no
SetupLogging=yes
ShowLanguageDialog=no

[Languages]
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"

[Tasks]
Name: "autostart"; Description: "Запускать {#AppName} при входе в Windows (автозапуск)"; GroupDescription: "Дополнительно:"
Name: "desktopicon"; Description: "Создать ярлык на рабочем столе"; GroupDescription: "Дополнительно:"

[Files]
; Основная программа (один self-contained exe).
Source: "..\publish\{#AppExeName}"; DestDir: "{app}"; Flags: ignoreversion
; ADB для USB-режима: приложение ищет его в <папка программы>\platform-tools\adb.exe.
Source: "deps\platform-tools\adb.exe"; DestDir: "{app}\platform-tools"; Flags: ignoreversion
Source: "deps\platform-tools\AdbWinApi.dll"; DestDir: "{app}\platform-tools"; Flags: ignoreversion
Source: "deps\platform-tools\AdbWinUsbApi.dll"; DestDir: "{app}\platform-tools"; Flags: ignoreversion
Source: "deps\platform-tools\NOTICE.txt"; DestDir: "{app}\platform-tools"; Flags: ignoreversion skipifsourcedoesntexist
; Официальный пакет VB-CABLE распаковывается во временную папку и запускается один раз.
; Если кабель уже установлен, файлы не копируются и установщик VB-CABLE не запускается.
Source: "deps\vbcable\*"; DestDir: "{tmp}\vbcable"; Flags: recursesubdirs createallsubdirs deleteafterinstall ignoreversion; Check: not IsVbCableInstalled

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExeName}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExeName}"; Tasks: desktopicon

[Run]
; 1. Тихая установка VB-CABLE (только если его ещё нет).
;    Windows при этом может показать своё окно «Подтвердите установку драйвера» — его скрыть нельзя.
Filename: "{tmp}\vbcable\VBCABLE_Setup_x64.exe"; Parameters: "-i -h"; StatusMsg: "Установка VB-CABLE… Если Windows покажет окно «Подтвердите установку драйвера» — нажмите «Установить»."; Flags: runhidden waituntilterminated; Check: not IsVbCableInstalled
; 2. Автозапуск: программа сама создаёт запись HKCU\...\Run от имени обычного пользователя,
;    поэтому она видна в Диспетчере задач → Автозагрузка и работает без прав администратора.
Filename: "{app}\{#AppExeName}"; Parameters: "--enable-autostart"; StatusMsg: "Включение автозапуска…"; Flags: runhidden waituntilterminated runasoriginaluser; Tasks: autostart
; 3. Запуск программы после установки.
Filename: "{app}\{#AppExeName}"; Description: "Запустить {#AppName}"; Flags: nowait postinstall skipifsilent runasoriginaluser

[UninstallRun]
; Снимаем запись автозапуска от имени обычного пользователя (как при установке).
Filename: "{app}\{#AppExeName}"; Parameters: "--disable-autostart"; Flags: runhidden; RunOnceId: "DisableSiBMicAutostart"

[Code]
/// <summary>Проверяет, установлен ли уже VB-CABLE (по ключу удаления или файлу установщика).</summary>
function IsVbCableInstalled(): Boolean;
begin
  Result :=
    RegKeyExists(HKLM64, 'SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{#VbCableUninstallKey}') or
    RegKeyExists(HKLM32, 'SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{#VbCableUninstallKey}') or
    FileExists(ExpandConstant('{commonpf64}\VB\CABLE\VBCABLE_Setup_x64.exe'));
end;

/// <summary>Предупреждает на странице готовности о системном окне подтверждения драйвера VB-CABLE.</summary>
procedure CurPageChanged(CurPageID: Integer);
begin
  if (CurPageID = wpReady) and (not IsVbCableInstalled()) then
  begin
    WizardForm.ReadyMemo.Text :=
      'Примечание: во время установки Windows может показать системное окно «Подтвердите установку драйвера» (издатель VB-Audio Software). Нажмите «Установить» — так устанавливается виртуальный аудиокабель VB-CABLE.' + #13#10#13#10 +
      WizardForm.ReadyMemo.Text;
  end;
end;
