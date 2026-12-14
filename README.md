# SiB Mic

**Микрофон из Android-телефона для Windows.** Телефон захватывает звук и передаёт его на ПК
по Wi-Fi (UDP) или по USB (TCP через ADB). ПК подаёт звук в виртуальный кабель **VB-CABLE**,
и Discord, Zoom, OBS, Steam, Sound Recorder и другие программы видят его как обычный микрофон.

[![PC build](https://github.com/Stengllozzz/SiB-Mic/actions/workflows/pc-build.yml/badge.svg)](https://github.com/Stengllozzz/SiB-Mic/actions/workflows/pc-build.yml)
[![Android build](https://github.com/Stengllozzz/SiB-Mic/actions/workflows/android-build.yml/badge.svg)](https://github.com/Stengllozzz/SiB-Mic/actions/workflows/android-build.yml)
[![.NET](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)
[![Windows](https://img.shields.io/badge/Windows-10%2F11-0078D6?logo=windows&logoColor=white)](#требования)
[![Android](https://img.shields.io/badge/Android-10%2B-3DDC84?logo=android&logoColor=white)](#требования)
[![Kotlin](https://img.shields.io/badge/Kotlin-2.0-7F52FF?logo=kotlin&logoColor=white)](https://kotlinlang.org/)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](LICENSE)

> **English:** SiB Mic turns an Android phone into a wireless microphone for Windows.
> Audio is streamed over Wi-Fi (UDP) or USB (TCP via ADB) and played into VB-CABLE,
> so Discord/Zoom/OBS see it as a regular microphone. See the [English section](#english).

Проект для личного использования: без драйверов, облака и аккаунтов.
Создан как альтернатива WO Mic.

## Как это работает

```mermaid
flowchart LR
    A["Android: SiB Mic<br/>AudioRecord 48 кГц, PCM16"] -- "Wi-Fi: UDP 5000" --> B["Windows: SiB Mic<br/>приём, jitter-буфер"]
    A -- "USB: ADB forward (TCP)" --> B
    B --> C["CABLE Input<br/>(устройство воспроизведения)"]
    C --> D["VB-CABLE<br/>виртуальный кабель"]
    D --> E["CABLE Output<br/>(микрофон для программ)"]
    E --> F["Discord / Zoom / OBS / Steam"]
```

> Важно: в SiB Mic выбирается **устройство воспроизведения** `CABLE Input`.
> Микрофоном в других программах будет парное устройство `CABLE Output` — это штатная
> схема работы VB-CABLE, отдельный драйвер не нужен.

## Скриншоты

| Windows | Android: Wi-Fi | Android: USB (ADB) |
|:---:|:---:|:---:|
| <img src="docs/images/pc-main.png" width="520" alt="Окно SiB Mic на Windows"> | <img src="docs/images/android-wifi.png" width="250" alt="SiB Mic на Android, Wi-Fi"> | <img src="docs/images/android-usb.png" width="250" alt="SiB Mic на Android, USB (ADB)"> |

## Возможности

- **Два транспорта:** Wi-Fi (UDP) и USB (TCP через `adb forward`) — без USB-тетеринга
  и без `ipconfig`.
- **Автопоиск телефона в Wi-Fi:** ПК шлёт `START`/`PING` во все активные IPv4-подсети
  и на широковещательный адрес. IP вводить не нужно.
- **Постоянный keepalive:** ПК отправляет пакет раз в секунду, телефон не ставит передачу
  на паузу. При молчании ПК 8 секунд телефон приостанавливает отправку, но продолжает слушать.
- **Jitter-буфер:** восстановление порядка, отбрасывание дублей и опоздавших пакетов,
  подсчёт потерь, пребуфер для сглаживания старта.
- **VB-CABLE:** автоматически находит кабель и выбирает его по умолчанию; есть установка
  и инструкция из приложения.
- **Windows Forms UI:** транспорт, порт, устройство вывода, частота 48/44,1/16 кГц, буфер,
  VU-метр, статистика, цветной журнал.
- **Трей:** крестик и минимизация прячут окно, приём продолжается. Alt+F4 и «Выход»
  завершают программу и снимают ADB-проброс.
- **Автозапуск** при входе в Windows (флажок в окне и пункт в меню трея).
- **Логи:** кольцевой буфер на 5000 строк; в файл пакетно (раз в 5 секунд) пишутся только
  WARN/ERROR, ротация 3 × 5 МБ. Кнопка «Сохранить логи».
- **Android:** Kotlin + Jetpack Compose, foreground service, WakeLock и Wi-Fi lock,
  экран логов, смена порта, тёмная тема.
- **Тесты:** 15 unit-тестов ПК-протокола и jitter-буфера, 3 теста Android-кодека,
  самотесты UDP, рукопожатия и TCP/ADB.

## Требования

- Windows 10/11 x64.
- [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download) для запуска готового exe
  (для сборки — .NET 10 SDK).
- [VB-CABLE](https://vb-audio.com/Cable/) — бесплатный виртуальный аудиокабель.
- Телефон Android 10+ (API 29).
- Wi-Fi: телефон и ПК в одной сети.
- USB: кабель, включённая «Отладка по USB» и `adb.exe` из
  [platform-tools](https://developer.android.com/tools/releases/platform-tools).

## Быстрый старт

Готовых релизов пока нет — соберите приложения из исходников (см. [Сборка](#сборка)).
Если используете готовые файлы от автора, пропустите шаг сборки.

1. **Установите VB-CABLE** и перезагрузите ПК, если установщик попросит.
2. **Соберите и установите APK** на телефон:
   ```powershell
   cd android
   .\gradlew.bat assembleRelease
   adb install -r app\build\outputs\apk\release\app-release.apk
   ```
3. **Запустите SiB Mic на ПК**, в разделе «Аудиовыход» выберите
   `CABLE Input (VB-Audio Virtual Cable)`.
4. **Выберите транспорт** Wi-Fi или USB (ADB).
5. **На телефоне** выберите тот же транспорт, порт `5000` и нажмите **Старт**.
6. **На ПК** нажмите **Подключиться**. Статус станет зелёным, VU-метр покажет уровень.
7. В Discord/Zoom/OBS выберите микрофон **CABLE Output (VB-Audio Virtual Cable)**.
   В Discord отключите шумоподавление/Krisp, если оно «съедает» тихую речь.

Кнопка **Старт/Стоп** на ПК ставит вывод звука на паузу, не закрывая сетевой порт.
**Отключиться** полностью останавливает приём и снимает ADB-проброс.

### Wi-Fi

IP вводить не нужно: ПК раз в секунду отправляет `START` широковещательно и на уже
найденный адрес телефона. Если сеть блокирует broadcast (гостевая сеть, изоляция клиентов),
снимите флажок «Автопоиск» и укажите IPv4 телефона вручную — он показан на экране приложения.

При первом подключении Windows спросит про доступ к сети — разрешите для частных сетей.
Вручную (PowerShell от администратора):

```powershell
netsh advfirewall firewall add rule name="SiB Mic UDP 5000" dir=in action=allow protocol=UDP localport=5000
```

### USB (ADB)

USB-тетеринг и `ipconfig` не нужны. Схема: телефон открывает TCP-порт, ПК делает
`adb forward tcp:5000 tcp:5000` и подключается к `127.0.0.1:5000`.

1. На телефоне включите «Отладка по USB»: **Настройки → О телефоне → 7 раз по «Номер сборки»
   → Для разработчиков → Отладка по USB**.
2. Подключите кабель и подтвердите RSA-ключ.
3. Положите `adb.exe`, `AdbWinApi.dll` и `AdbWinUsbApi.dll` (папка `platform-tools`)
   рядом с `SiBMic.exe` — в подпапку `platform-tools\` или прямо к exe.
   Порядок поиска: `<папка программы>\platform-tools\adb.exe` → `<папка программы>\adb.exe` → `PATH`.
4. На телефоне выберите **USB (ADB)** и нажмите **Старт**.
5. На ПК выберите **USB (ADB)** и нажмите **Подключиться**. Если телефон ещё не авторизован,
   ПК ждёт подтверждения RSA-ключа до 30 секунд.
6. Кнопка **Проверить USB** запускает `adb devices` и печатает список устройств в журнал.

ADB не входит в репозиторий: скачайте platform-tools с
<https://developer.android.com/tools/releases/platform-tools>.
Автоматической загрузки ADB нет.

## Сборка

### Windows

Нужен .NET 10 SDK.

```powershell
dotnet build SiBMic.sln
dotnet test tests\SiBMic.Core.Tests\SiBMic.Core.Tests.csproj
```

Публикация одного self-contained exe:

```powershell
dotnet publish src\SiBMic.App\SiBMic.App.csproj -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true -p:DebugType=None -o publish
```

Для .NET 8 достаточно поменять `TargetFramework` на `net8.0-windows` — код совместим.

### Android

Нужны JDK 17 и Android SDK (platform 34, build-tools 34.0.0).
Путь к SDK задаётся в `android/local.properties` (`sdk.dir=...`), JDK — через `JAVA_HOME`.

```powershell
cd android
.\gradlew.bat assembleDebug
.\gradlew.bat assembleRelease
.\gradlew.bat testDebugUnitTest
```

Готовые файлы:

- `android\app\build\outputs\apk\debug\app-debug.apk`
- `android\app\build\outputs\apk\release\app-release.apk`

Ключ подписи в репозиторий не входит. Для своей release-сборки создайте
`android/keystore.properties`:

```properties
storeFile=keystore/my-release.jks
storePassword=...
keyAlias=...
keyPassword=...
```

`keystore.properties`, `local.properties` и сам ключ добавлены в `.gitignore`.

## Тесты и самотесты

```powershell
# Unit-тесты протокола и jitter-буфера
dotnet test tests\SiBMic.Core.Tests\SiBMic.Core.Tests.csproj

# UDP-отправитель синусоиды (без телефона)
dotnet run --project src\SiBMic.TestSender\SiBMic.TestSender.csproj -- --selftest

# Эмуляция Android-телефона: рукопожатие
dotnet run --project src\SiBMic.TestSender\SiBMic.TestSender.csproj -- --handshake-selftest

# TCP-приём для USB/ADB, включая переподключение
dotnet run --project src\SiBMic.TestSender\SiBMic.TestSender.csproj -- --tcp-selftest
```

Ожидаемый результат: `RESULT: PASS`.

## Протокол

Один пакет — заголовок `SIBM` (19 байт) + PCM 16-bit mono little-endian:

| Смещение | Размер | Поле |
|---:|---:|---|
| 0 | 4 | magic `SIBM` |
| 4 | 1 | версия `1` |
| 5 | 4 | sequence (uint32) |
| 9 | 8 | timestamp, микросекунды (uint64) |
| 17 | 2 | длина PCM (uint16) |
| 19 | N | PCM 16-bit mono |

Android-приложение отправляет кадр 1024 сэмпла: 48 кГц → 2048 байт PCM, 2067 байт датаграмма
(~21 мс). По UDP потери не переотправляются; TCP-поток восстанавливается переподключением.
Полное описание и примеры на C#/Kotlin — [docs/PROTOCOL.md](docs/PROTOCOL.md).

## Настройки и журнал

- Настройки: `%APPDATA%\SiBMic\settings.json`
- Журнал: `%APPDATA%\SiBMic\logs\sibmic.log` (ротация: до 3 файлов по 5 МБ)
- Аварийные ошибки: `%APPDATA%\SiBMic\logs\crash.log`

В окне хранится кольцевой буфер на 5000 строк. В файл асинхронно и пакетно (раз в 5 секунд)
пишутся только WARN/ERROR, поэтому при стабильной работе файл почти не растёт.
Даже при непрерывных ошибках размер ограничен ~15 МБ. Кнопка **Сохранить логи** выгружает
весь буфер в выбранный файл.

## Диагностика

| Симптом | Что проверить |
|---|---|
| `Порт уже используется` | Другая программа заняла UDP/TCP-порт. Выберите другой порт в обоих приложениях. |
| Статус «Ожидание пакетов…» | Один ли Wi-Fi, не блокирует ли брандмауэр UDP, нажата ли кнопка «Подключиться». IP вводить не нужно. |
| Телефон пишет «Ожидание ПК» | Нажмите «Подключиться» на ПК: только тогда ПК шлёт `START`/`PING`. Порт и транспорт должны совпадать. |
| USB: «ADB не найден» | Положите `platform-tools\adb.exe` рядом с `SiBMic.exe` или добавьте в `PATH`. |
| USB: просит подтвердить RSA-ключ | Разблокируйте телефон и нажмите «Разрешить». Подождите до 30 секунд. |
| USB: «устройство не найдено» | Включена ли «Отладка по USB», исправен ли кабель, режим не «Только зарядка». |
| Передача обрывается при выключенном экране | Разрешите фоновую работу и автозапуск (iQOO/vivo: Батарея → фоновые приложения → без ограничений). |
| Уровень есть, но Discord не слышит | В Discord выбран именно `CABLE Output`, а не `CABLE Input`. |
| Тишина при выбранном CABLE Input | VB-CABLE установлен? Перезагружен ПК? Уровень `CABLE Input` в микшере не на нуле. |
| Щелчки/обрывы | Увеличьте буфер до 150–250 мс; проверьте Wi-Fi 2,4/5 ГГц и загрузку канала. |
| Окно закрылось, но звук идёт | Программа свернулась в трей. Полный выход — Alt+F4 или «Выход» в меню трея. |

## Структура проекта

```
SiBMic.sln
src/
  SiBMic.Core/            # протокол, сеть, jitter, аудио, движок
    Protocol/
    Networking/           # UdpAudioReceiver, TcpAudioReceiver, AdbManager
    Audio/
    Engine/
    Settings/
    Logging/
  SiBMic.App/             # Windows Forms UI
    UI/LevelMeterControl.cs
    Logging/LogStore.cs
    AutoStart.cs          # автозапуск через HKCU\...\Run
    MainForm.cs           # окно, трей, ADB-режим
  SiBMic.TestSender/      # тестовый отправитель + self-test/handshake/tcp
tests/
  SiBMic.Core.Tests/
android/                  # Android-приложение (Kotlin + Compose)
  app/src/main/java/com/sibmic/app/
    audio/  net/  service/  ui/  data/
  app/src/test/java/...   # тесты кодека
  README.md
docs/
  PROTOCOL.md
  images/
```

## Ограничения и безопасность

- Нет шифрования и аутентификации: используйте только в доверенной локальной сети
  или по прямому USB-кабелю.
- PCM 16-bit mono без сжатия; при 48 кГц это ~768 кбит/с.
- Нет компенсации потерь (только пропуск и счётчики) и AGC/шумоподавления.
- Задержка складывается из кадров отправителя, jitter-буфера, WASAPI (50 мс) и буфера.
  Для Wi-Fi разумно 100–150 мс, для USB — 40–80 мс.

## Документация

- [Android-приложение: сборка, USB/ADB, iQOO/vivo](android/README.md)
- [Протокол передачи аудио](docs/PROTOCOL.md)

## English

SiB Mic is a simple phone-as-microphone solution for Windows. The Android app captures
48 kHz mono PCM16 audio and streams it to the PC over Wi-Fi (UDP) or USB (TCP through ADB).
The PC app buffers the stream and plays it into [VB-CABLE](https://vb-audio.com/Cable/);
other applications then use **CABLE Output** as a microphone.

**Features**

- Wi-Fi transport with automatic phone discovery (directed broadcasts, no IP entry).
- USB transport via `adb forward` — no USB tethering and no `ipconfig`.
- 1 Hz keepalive, jitter buffer, loss/duplicate statistics.
- Windows Forms UI, tray icon, autostart, VB-CABLE auto-detection.
- Android: Kotlin, Jetpack Compose, foreground service, wake and Wi-Fi locks.
- Tests: 15 PC unit tests, 3 Android codec tests, UDP/handshake/TCP self-tests.

**Quick start**

1. Install VB-CABLE.
2. Build and install the APK: `cd android && gradlew.bat assembleRelease`.
3. Run the Windows app and select `CABLE Input (VB-Audio Virtual Cable)`.
4. Choose Wi-Fi or USB (ADB) on both sides, press **Старт** on the phone and
   **Подключиться** on the PC.
5. Select `CABLE Output` as the microphone in Discord/Zoom/OBS.

**Build**

```powershell
dotnet build SiBMic.sln
dotnet test tests\SiBMic.Core.Tests\SiBMic.Core.Tests.csproj
cd android
.\gradlew.bat assembleDebug
.\gradlew.bat testDebugUnitTest
```

See [docs/PROTOCOL.md](docs/PROTOCOL.md) and [android/README.md](android/README.md)
for details (documents are in Russian).

## Лицензия

[MIT](LICENSE) © 2026 Stengllozzz.

Проект не связан с WO Mic, VB-Audio или Google. `adb` распространяется Google
по собственной лицензии и в репозиторий не входит.
