[English](README.md) | [Русский](README.ru.md)

# SiB-Mic

**[⬇ Download the latest release](https://github.com/Stengllozzz/SiB-Mic/releases/latest)**

**Turn an Android phone into a microphone for Windows.** The phone captures audio and sends it to the PC over Wi-Fi (UDP) or USB (TCP via ADB). The PC plays it into the virtual **VB-CABLE** device, and Discord, Zoom, OBS, Steam, Sound Recorder and other applications see it as a regular microphone.

[![Release](https://img.shields.io/github/v/release/Stengllozzz/SiB-Mic)](https://github.com/Stengllozzz/SiB-Mic/releases/latest)
[![PC build](https://github.com/Stengllozzz/SiB-Mic/actions/workflows/pc-build.yml/badge.svg)](https://github.com/Stengllozzz/SiB-Mic/actions/workflows/pc-build.yml)
[![Android build](https://github.com/Stengllozzz/SiB-Mic/actions/workflows/android-build.yml/badge.svg)](https://github.com/Stengllozzz/SiB-Mic/actions/workflows/android-build.yml)
[![Windows](https://img.shields.io/badge/Windows-10%2F11-0078D6?logo=windows&logoColor=white)](#requirements)
[![Android](https://img.shields.io/badge/Android-10%2B-3DDC84?logo=android&logoColor=white)](#requirements)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](LICENSE)

Personal-use project: no proprietary system driver of its own (it uses the free VB-CABLE), no cloud, no accounts.
Created as an alternative to WO Mic.

## How it works

```mermaid
flowchart LR
    A["Android: SiB-Mic<br/>AudioRecord 48 kHz, PCM16"] -- "Wi-Fi: UDP 5000" --> B["Windows: SiB-Mic<br/>receive, jitter buffer"]
    A -- "USB: ADB forward (TCP)" --> B
    B --> C["CABLE Input<br/>(playback device)"]
    C --> D["VB-CABLE<br/>virtual cable"]
    D --> E["CABLE Output<br/>(microphone for applications)"]
    E --> F["Discord / Zoom / OBS / Steam"]
```

> Important: in SiB-Mic you select the **playback device** `CABLE Input`.
> In other applications the microphone will be the paired `CABLE Output` device — this is the standard
> way VB-CABLE works; no separate driver is needed.

## Screenshots

**Windows**

<img src="docs/images/pc-main.png" width="516" alt="SiB-Mic window on Windows">

<img src="docs/images/pc-settings.png" width="516" alt="Settings & Language Switcher">

**Android**

| Wi-Fi | USB (ADB) |
|:---:|:---:|
| <img src="docs/images/android-wifi.png" width="250" alt="SiB-Mic on Android, Wi-Fi"> | <img src="docs/images/android-usb.png" width="250" alt="SiB-Mic on Android, USB (ADB)"> |

## Features

- **Two transports:** Wi-Fi (UDP) and USB (TCP via `adb forward`) — no USB tethering
  and no `ipconfig`.
- **Automatic phone discovery on Wi-Fi:** the PC sends `START`/`PING` to all active IPv4 subnets
  and to the broadcast address. There is no need to enter an IP address.
- **Continuous keepalive:** the PC sends a packet once per second, so the phone does not pause
  transmission. If the PC is silent for 8 seconds, the phone pauses sending but keeps listening.
- **Jitter buffer:** restores packet order, drops duplicates and late packets,
  counts losses, and uses a prebuffer to smooth the start of playback.
- **VB-CABLE:** automatically detects the cable and selects it by default; installation
  and instructions are available from the app.
- **Compact dark window:** Wi-Fi/USB switch at the top, output device, level,
  statistics; settings (port, sample rate, buffer, auto-discovery) and log are in separate windows.
- **Tray:** the microphone icon only changes color (red — no reception, green — audio is flowing).
  The close button and minimize hide the window while reception continues. Alt+F4 and Exit (Выход)
  terminate the app and remove the ADB forward.
- **Autostart** at Windows sign-in: configured in the installer or in the tray menu.
- **Logs:** a ring buffer of 5,000 lines; only WARN/ERROR entries are written to file in batches
  (once every 5 seconds), with rotation of 3 × 5 MB files. The log window has a Save logs (Сохранить логи) button.
- **Android:** Kotlin + Jetpack Compose, foreground service, WakeLock and Wi-Fi lock,
  log screen, port selection, dark theme.
- **Tests:** 18 PC unit tests for the protocol, audio level and jitter buffer, 3 Android codec tests,
  and self-tests for UDP, handshake and TCP/ADB.

## Requirements

- Windows 10/11 x64.
- [VB-CABLE](https://vb-audio.com/Cable/) — a free virtual audio cable.
  The SiB-Mic installer installs it automatically if the cable is not present yet.
  If the installer did not download VB-CABLE automatically, download `VB-Driver.zip` from the
  **Releases** section, extract it, run `INSTALL-DRIVER.bat` (confirm the Administrator prompt)
  and reboot your PC.
- Android 10+ phone (API 29).
- Wi-Fi: the phone and PC are on the same network.
- USB: a cable, enabled USB debugging (Отладка по USB) and `adb.exe` from
  [platform-tools](https://developer.android.com/tools/releases/platform-tools)
  (the installer places it in the program folder).

> An installed .NET runtime is **not required** to run the app: `SiBMic.exe` in the installer is
> self-contained. The .NET 10 SDK is only needed for manual builds from source, see [Build](#build).

## Quick start

Ready-to-use files are available on the releases page: [latest SiB-Mic release](https://github.com/Stengllozzz/SiB-Mic/releases/latest) —
[Windows installer](https://github.com/Stengllozzz/SiB-Mic/releases/latest) and
[Android APK](https://github.com/Stengllozzz/SiB-Mic/releases/latest).
To build from source, follow the instructions in the [Build](#build) section.

1. **Install SiB-Mic on the PC**: download the [Windows installer](https://github.com/Stengllozzz/SiB-Mic/releases/latest)
   and run it. The installer installs the app to `Program Files`, installs VB-CABLE itself if needed,
   places ADB for USB mode, and offers optional autostart and a desktop shortcut. For manual installation,
   install [VB-CABLE](https://vb-audio.com/Cable/) and restart the PC if the installer asks.
   During installation, Windows may show a system "Confirm driver installation" (Подтвердите установку драйвера)
   dialog (publisher VB-Audio Software) — click **Install (Установить)**; this installs the VB-CABLE virtual cable.
2. **Install the app on the phone**: download the [Android APK](https://github.com/Stengllozzz/SiB-Mic/releases/latest),
   copy the file to the phone and open it (allowing installation from this source), or run:
   ```powershell
   adb install -r sibmic.apk
   ```
   Uninstall an older SiB-Mic version signed with a different key first.
3. **Run SiB-Mic on the PC** and select `CABLE Input (VB-Audio Virtual Cable)` in the Output device (Устройство вывода) field.
4. **Choose the transport** Wi-Fi or USB (ADB) at the top of the window.
5. **On the phone**, choose the same transport, port `5000`, and press **Start (Старт)**.
6. **On the PC**, press **Connect (Подключиться)**. The status becomes Connected (Подключено), and the level bar shows the signal.
7. In Discord/Zoom/OBS, select the microphone **CABLE Output (VB-Audio Virtual Cable)**.
   In Discord, disable noise suppression/Krisp if it "eats" quiet speech.

The **Pause (Пауза)** button on the PC stops audio playback without closing the network port.
**Disconnect (Отключиться)** fully stops reception and removes the ADB forward.
Port, sample rate, buffer and auto-discovery are changed in Settings (Настройки) (link at the bottom of the window).

### Wi-Fi

No IP entry is needed: the PC broadcasts `START` once per second and also sends it to the already
discovered phone address. If the network blocks broadcast (guest network, client isolation),
uncheck Auto-discovery (Автопоиск) and enter the phone's IPv4 address manually — it is shown on the app screen.

On the first connection, Windows will ask for network access — allow it for private networks.
Manually (PowerShell as administrator):

```powershell
netsh advfirewall firewall add rule name="SiB-Mic UDP 5000" dir=in action=allow protocol=UDP localport=5000
```

### USB (ADB)

USB tethering and `ipconfig` are not needed. How it works: the phone opens a TCP port, the PC runs
`adb forward tcp:5000 tcp:5000` and connects to `127.0.0.1:5000`.

1. On the phone, enable USB debugging (Отладка по USB): **Settings → About phone → tap Build number 7 times
   → Developer options → USB debugging** (Настройки → О телефоне → 7 раз по «Номер сборки» → Для разработчиков → Отладка по USB).
2. Connect the cable and confirm the RSA key.
3. The SiB-Mic installer already places `adb.exe`, `AdbWinApi.dll` and `AdbWinUsbApi.dll`
   in `<program folder>\platform-tools\`. For manual installation, put them there too
   or next to `SiBMic.exe`. Search order: `<program folder>\platform-tools\adb.exe`
   → `<program folder>\adb.exe` → `PATH`.
4. On the phone, select **USB (ADB)** and press Start (Старт).
5. On the PC, switch to the **USB** tab and press Connect (Подключиться). If the phone is not
   authorized yet, the PC waits up to 30 seconds for RSA key confirmation. The device list and connection
   progress are visible in the log.

ADB is not included in the repository: the installer downloads the official
[platform-tools](https://developer.android.com/tools/releases/platform-tools) at build time.
The app never downloads ADB automatically during operation.

## Build

### Windows

Building from source requires the .NET 10 SDK (the ready-to-run `SiBMic.exe` does not need .NET installed).

```powershell
dotnet build SiBMic.sln
dotnet test tests\SiBMic.Core.Tests\SiBMic.Core.Tests.csproj
```

Publishing a single self-contained exe:

```powershell
dotnet publish src\SiBMic.App\SiBMic.App.csproj -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true -p:DebugType=None -o publish
```

For .NET 8, simply change `TargetFramework` to `net8.0-windows` — the code is compatible.

### Windows installer

Requires [Inno Setup 6](https://jrsoftware.org/isinfo.php) (`winget install JRSoftware.InnoSetup`)
and the .NET 10 SDK. Script:

```powershell
powershell -ExecutionPolicy Bypass -File installer\build.ps1
```

It publishes the self-contained `SiBMic.exe`, downloads the official VB-CABLE Driver Pack and
Android platform-tools (only `adb.exe` and two libraries; cached in `installer\cache\`),
then compiles `installer\SiBMic.iss`. Output — `build\installer\SiBMic-Setup-<version>.exe`.
The installer installs the app to `Program Files\SiB-Mic`, silently installs VB-CABLE if needed,
places ADB, creates shortcuts, and optionally enables autostart (entry in `HKCU\...\Run`,
visible in Task Manager → Startup). Settings in `%APPDATA%\SiBMic` are preserved on uninstall.
The version comes from `Directory.Build.props`.

### Android

Requires JDK 17 and Android SDK (platform 34, build-tools 34.0.0).
Set the SDK path in `android/local.properties` (`sdk.dir=...`) and the JDK via `JAVA_HOME`.

```powershell
cd android
.\gradlew.bat assembleDebug
.\gradlew.bat assembleRelease
.\gradlew.bat testDebugUnitTest
```

Gradle renames the output APK to `sibmic.apk` (see `androidComponents` in
`android/app/build.gradle.kts`), so the ready files are named:

- `android\app\build\outputs\apk\debug\sibmic.apk`
- `android\app\build\outputs\apk\release\sibmic.apk`

The signing key is not included in the repository. For your own release build, create
`android/keystore.properties`:

```properties
storeFile=keystore/my-release.jks
storePassword=...
keyAlias=...
keyPassword=...
```

`keystore.properties`, `local.properties` and the key itself are listed in `.gitignore`.

## Tests and self-tests

```powershell
# Unit tests for the protocol and jitter buffer
dotnet test tests\SiBMic.Core.Tests\SiBMic.Core.Tests.csproj

# UDP sine wave sender (no phone required)
dotnet run --project src\SiBMic.TestSender\SiBMic.TestSender.csproj -- --selftest

# Android phone emulation: handshake
dotnet run --project src\SiBMic.TestSender\SiBMic.TestSender.csproj -- --handshake-selftest

# TCP receiver for USB/ADB, including reconnects
dotnet run --project src\SiBMic.TestSender\SiBMic.TestSender.csproj -- --tcp-selftest
```

Expected result: `RESULT: PASS`.

## Protocol

One packet — an `SIBM` header (19 bytes) + PCM 16-bit mono little-endian:

| Offset | Size | Field |
|---:|---:|---|
| 0 | 4 | magic `SIBM` |
| 4 | 1 | version `1` |
| 5 | 4 | sequence (uint32) |
| 9 | 8 | timestamp, microseconds (uint64) |
| 17 | 2 | PCM length (uint16) |
| 19 | N | PCM 16-bit mono |

The Android app sends a frame of 1024 samples: 48 kHz → 2048 bytes of PCM, a 2067-byte datagram
(~21 ms). UDP losses are not retransmitted; the TCP stream recovers by reconnecting.
Full description and C#/Kotlin examples — [docs/PROTOCOL.md](docs/PROTOCOL.md).

## Settings and log

- Settings: `%APPDATA%\SiBMic\settings.json`
- Log: `%APPDATA%\SiBMic\logs\sibmic.log` (rotation: up to 3 files of 5 MB each)
- Crash errors: `%APPDATA%\SiBMic\logs\crash.log`

The app keeps a ring buffer of 5,000 lines — open it via the **Log (Журнал)** link at the bottom
of the window. Only WARN/ERROR entries are written to the file asynchronously and in batches
(once every 5 seconds), so during stable operation the file barely grows. Even with continuous errors,
its size is limited to ~15 MB. The **Save logs (Сохранить логи)** button exports the entire buffer to a selected file.

## Troubleshooting

| Symptom | What to check |
|---|---|
| `Port already in use` (Порт уже используется) | Another app has taken the UDP/TCP port. Choose another port in both apps. |
| Status "Waiting for packets…" (Ожидание пакетов…) | Are both devices on the same Wi-Fi? Is the firewall blocking UDP? Is Connect (Подключиться) pressed? No IP entry is needed. |
| Phone shows "Waiting for PC" (Ожидание ПК) | Press Connect (Подключиться) on the PC: only then does the PC send `START`/`PING`. Port and transport must match. |
| USB: "ADB not found" (ADB не найден) | Install via the installer or place `platform-tools\adb.exe` next to `SiBMic.exe` / add it to `PATH`. |
| USB: asks to confirm the RSA key | Unlock the phone and tap Allow (Разрешить). Wait up to 30 seconds. |
| USB: "device not found" (устройство не найдено) | Is USB debugging (Отладка по USB) enabled? Is the cable working? Is the mode not "Charging only" (Только зарядка)? |
| Stream stops when the screen is off | Allow background activity and autostart (iQOO/vivo: Battery → background apps → unrestricted). |
| Level is present but Discord does not hear | Discord has `CABLE Output` selected, not `CABLE Input`. |
| Silence with CABLE Input selected | Is VB-CABLE installed? Has the PC been restarted? Is the `CABLE Input` level in the mixer not at zero? |
| Clicks/dropouts | Increase the buffer to 150–250 ms; check Wi-Fi 2.4/5 GHz and channel load. |
| Window closed but audio is still playing | The app minimized to the tray. Full exit — Alt+F4 or Exit (Выход) in the tray menu. |
| Tray icon is red | No reception: press Connect (Подключиться) on the PC and Start (Старт) on the phone. Green means audio is being received. |

## Project structure

```
SiBMic.sln
src/
  SiBMic.Core/            # protocol, network, jitter, audio, engine
    Protocol/
    Networking/           # UdpAudioReceiver, TcpAudioReceiver, AdbManager
    Audio/
    Engine/
    Settings/
    Logging/
  SiBMic.App/             # Windows Forms UI
    Assets/app.ico        # app icon (same as in APK)
    UI/                   # theme, controls, tray icons, level, settings, log
    Logging/LogStore.cs
    AutoStart.cs          # autostart via HKCU\...\Run
    MainForm.cs           # window, tray, ADB mode
  SiBMic.TestSender/      # test sender + self-test/handshake/tcp
tests/
  SiBMic.Core.Tests/
installer/
  SiBMic.iss              # Inno Setup script (VB-CABLE, ADB, autostart)
  build.ps1               # publish exe, download dependencies, build installer
tools/
  make-app-icon.ps1       # generate app.ico from vector layout
android/                  # Android app (Kotlin + Compose)
  app/src/main/java/com/sibmic/app/
    audio/  net/  service/  ui/  data/
  app/src/test/java/...   # codec tests
  README.md
docs/
  PROTOCOL.md
  images/
```

## Limitations and security

- No encryption or authentication: use only on a trusted local network
  or over a direct USB cable.
- Uncompressed PCM 16-bit mono; at 48 kHz this is ~768 kbps.
- No loss concealment (only packet dropping and counters) and no AGC/noise suppression.
- Latency is made up of sender frames, the jitter buffer, WASAPI (50 ms) and the output buffer.
  For Wi-Fi, 100–150 ms is reasonable; for USB, 40–80 ms.

## Documentation

- [Android app: build, USB/ADB, iQOO/vivo](android/README.md)
- [Audio transmission protocol](docs/PROTOCOL.md)

(The linked documents are in Russian.)

## License

[MIT](LICENSE) © 2026 Stengllozzz.

This project is not affiliated with WO Mic, VB-Audio or Google. `adb` is distributed by Google
under its own license and is not included in the repository.
VB-CABLE is donationware from VB-Audio Software ([vb-cable.com](https://vb-cable.com/));
the installer uses the unmodified official VB-CABLE package; you can support the author on the website.
