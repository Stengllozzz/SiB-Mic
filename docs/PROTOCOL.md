# SiB Mic — протокол передачи аудио

Версия 1. Транспорт — **UDP** (Wi-Fi) или **TCP** (USB через `adb forward`).
Формат пакета одинаковый, многобайтовые целые — **little-endian**.
Формат звука — **PCM 16-bit signed, mono, little-endian**. Частота дискретизации задаётся
в настройках ПК и должна совпадать у отправителя (по умолчанию 48 000 Гц).

## Заголовок

| Смещение | Размер | Тип | Поле | Описание |
|---:|---:|---|---|---|
| 0 | 4 | bytes | `magic` | ASCII `SIBM` (0x53 0x49 0x42 0x4D) |
| 4 | 1 | uint8 | `version` | `1` |
| 5 | 4 | uint32 | `sequence` | Номер пакета, увеличивается на 1 |
| 9 | 8 | uint64 | `timestampUs` | Время отправителя в микросекундах |
| 17 | 2 | uint16 | `payloadLength` | Размер PCM в байтах (чётный) |
| 19 | N | bytes | `payload` | PCM 16-bit mono |

Итого заголовок 19 байт. Максимальный payload в текущей реализации — 8192 байта
(защита от мусора); Android-приложение отправляет кадры по 2048 байт.

### Требования к пакету

- `payloadLength` должен точно совпадать с фактическим размером данных после заголовка.
- `payloadLength` — чётное, больше 0.
- `sequence` начинается с 1 и увеличивается на 1. Переполнение `uint32` допустимо:
  ПК сравнивает номера с учётом переполнения.
- `timestampUs` для диагностики; можно использовать Unix-время в микросекундах
  (`System.currentTimeMillis() * 1000`).
- Один пакет = один кадр PCM. Потери не переотправляются (UDP).
- Целостность: UDP checksum на транспортном уровне плюс проверка magic/version/length
  приложением. Пакет с неверным заголовком или длиной отбрасывается и считается «битым».

## Рекомендуемые параметры

| Параметр | Значение |
|---|---|
| Частота | 48 000 Гц |
| Каналы | 1 (mono) |
| Битность | 16 |
| Кадр Android-приложения | 1024 сэмпла = 2048 байт (~21 мс) |
| Датаграмма | 19 + 2048 = **2067 байт** |
| Порт ПК | 5000 (настраивается) |
| Темп | реальное время, ~47–48 пакетов/с |
| Keepalive ПК | 1 пакет/с постоянно |

21 мс при 48 кГц — компромисс между задержкой и накладными расходами Wi-Fi.
Для проводного USB/ADB кадр можно уменьшать; протокол не требует фиксированного размера.

## Приём на ПК

1. `UdpAudioReceiver` слушает `0.0.0.0:<порт>`.
2. Проверяет magic/version/длину, при необходимости — IP отправителя.
3. `JitterBuffer` держит пакеты ~60 мс: восстанавливает порядок, отбрасывает дубликаты и
   опоздавшие, считает потери. Перед стартом накапливает пребуфер, равный настройке «Буфер».
4. Готовые кадры попадают в `BufferedWaveProvider` (PCM 16-bit mono).
5. `WasapiOut` (shared mode) отдаёт звук в выбранное устройство, например `CABLE Input`.
6. `CABLE Output` виден другим приложениям как микрофон.

При потере пакета звук не восстанавливается: пропуск компенсируется тишиной/буфером.
Статистика потерь и дублей отображается в UI.

Фильтр по IP: в режиме автопоиска ПК принимает первый корректный пакет и запоминает адрес
телефона, остальные адреса игнорируются. Если автопоиск выключен и в UI указан конкретный
IPv4 — принимаются только пакеты с него. Пустое поле или `*` — принимать с любого адреса
(удобно для отладки).

## Рукопожатие и автопоиск

Android-приложение не отправляет звук сразу: оно ждёт пакет от ПК, чтобы узнать его адрес.
Поэтому ПК-клиент, пока подключён, **раз в секунду** отправляет текстовый пакет ASCII `START`
с того же UDP-сокета, на котором принимает звук. Телефон запоминает адрес отправителя
(IP и порт) и начинает слать аудиопакеты на него.

Режимы адресации ПК:

1. **Автопоиск (по умолчанию).** ПК шлёт `START` направленным broadcast во все активные
   IPv4-подсети (например, `192.168.1.255`) и на `255.255.255.255`, а также unicast на уже
   найденный адрес телефона. IP вводить не нужно; каждый 5-й зонд — общий broadcast.
2. **Ручной IP.** Если сеть блокирует broadcast, снимите флажок автопоиска и укажите IPv4
   телефона — `START` уходит только на него.

Правила:

- Содержимое handshake-пакета значения не имеет; ПК использует ASCII `START` (7 байт).
- `START`/`PING` отправляется постоянно раз в секунду, а не только после паузы: так телефон
  не считает ПК пропавшим и не приостанавливает передачу.
- Телефон приостанавливает отправку, если ПК молчит **8 секунд**, но продолжает слушать порт
  и возобновляет передачу при следующем пакете.
- ПК не останавливает приём при пропадании звука: через 6 секунд статус меняется на
  «Связь потеряна», и ПК продолжает ждать телефон.

Проверка рукопожатия без телефона:

```powershell
dotnet run --project src\SiBMic.TestSender\SiBMic.TestSender.csproj -- --handshake-selftest
```

Тест поднимает «ПК» на порту 5077 и «телефон» на 5078, проверяет получение `START`,
отправку звука обратно на порт ПК и доставку кадров.

## Транспорт TCP (USB/ADB)

Для USB-режима протокол не меняется: те же 19-байтные заголовки и PCM-кадры идут потоком
по TCP. Роли меняются:

1. Телефон открывает TCP-сервер на `0.0.0.0:<порт>` (по умолчанию 5000).
2. ПК находит `adb.exe`, выполняет `adb forward tcp:<порт> tcp:<порт>` и подключается
   к `127.0.0.1:<порт>`. USB-тетеринг и `ipconfig` не используются.
3. ПК отправляет ASCII `PING` (keepalive) и принимает поток `SIBM`-пакетов; границы пакетов
   определяются по `payloadLength`, поэтому поток может фрагментироваться произвольно.
4. При разрыве ПК переподключается; `adb forward` снимается при отключении и полном выходе.

Проверка TCP-приёма без телефона:

```powershell
dotnet run --project src\SiBMic.TestSender\SiBMic.TestSender.csproj -- --tcp-selftest
```

## Пример отправки на C#

```csharp
using System.Net;
using System.Net.Sockets;
using SiBMic.Core.Protocol;

var udp = new UdpClient();
var target = new IPEndPoint(IPAddress.Parse("192.168.1.100"), 5000);
uint sequence = 1;

// pcm — массив PCM 16-bit mono (например, 960 байт = 10 мс при 48 кГц)
byte[] pcm = CaptureFrame();

var packet = new AudioPacket
{
    Sequence = sequence++,
    TimestampMicroseconds = (ulong)(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() * 1000),
    Payload = pcm
};

byte[] datagram = PacketCodec.Encode(packet);
udp.Send(datagram, datagram.Length, target);
```

## Пример отправки на Kotlin (Android)

```kotlin
package com.example.sibmic

import android.media.AudioFormat
import android.media.AudioRecord
import android.media.MediaRecorder
import java.net.DatagramPacket
import java.net.DatagramSocket
import java.net.InetAddress
import java.nio.ByteBuffer
import java.nio.ByteOrder
import kotlin.concurrent.thread

class MicSender(
    private val host: String,
    private val port: Int = 5000,
    private val sampleRate: Int = 48_000
) {
    @Volatile private var running = false
    private var thread: Thread? = null
    private var socket: DatagramSocket? = null

    fun start() {
        if (running) return
        running = true

        thread = thread(name = "SiBMicSender", isDaemon = true) {
            val minBuffer = AudioRecord.getMinBufferSize(
                sampleRate,
                AudioFormat.CHANNEL_IN_MONO,
                AudioFormat.ENCODING_PCM_16BIT
            )
            val frameBytes = sampleRate / 100 * 2          // 10 мс: 480 сэмплов * 2 байта
            val record = AudioRecord(
                MediaRecorder.AudioSource.MIC,
                sampleRate,
                AudioFormat.CHANNEL_IN_MONO,
                AudioFormat.ENCODING_PCM_16BIT,
                maxOf(minBuffer, frameBytes * 4)
            )
            val target = InetAddress.getByName(host)
            socket = DatagramSocket()
            var sequence = 1u
            val frame = ByteArray(frameBytes)

            try {
                record.startRecording()
                while (running) {
                    var filled = 0
                    while (filled < frame.size && running) {
                        val read = record.read(frame, filled, frame.size - filled)
                        if (read <= 0) break
                        filled += read
                    }
                    if (filled < frame.size) continue

                    val header = ByteBuffer.allocate(19).order(ByteOrder.LITTLE_ENDIAN)
                        .put(byteArrayOf(0x53, 0x49, 0x42, 0x4D)) // "SIBM"
                        .put(1.toByte())                            // version
                        .putInt(sequence.toInt())                   // sequence
                        .putLong(System.currentTimeMillis() * 1000) // timestamp, us
                        .putShort(filled.toShort())                 // payload length

                    val datagram = ByteArray(19 + filled)
                    System.arraycopy(header.array(), 0, datagram, 0, 19)
                    System.arraycopy(frame, 0, datagram, 19, filled)
                    socket?.send(DatagramPacket(datagram, datagram.size, target, port))
                    sequence++
                }
            } finally {
                record.stop()
                record.release()
                socket?.close()
            }
        }
    }

    fun stop() {
        running = false
        socket?.close()      // разбудит блокирующие вызовы
        thread?.join(1000)
        thread = null
        socket = null
    }
}
```

Что нужно в Android-проекте:

- `AndroidManifest.xml`: `RECORD_AUDIO`, `INTERNET`, при необходимости `FOREGROUND_SERVICE`
  и `FOREGROUND_SERVICE_MICROPHONE`.
- Запросить `RECORD_AUDIO` в рантайме (Android 6+).
- Для работы в фоне — foreground service с типом `microphone` (Android 14+ требует явного типа).
- Отправлять на **IP ПК** (не `127.0.0.1`), порт как в настройках SiB Mic.
- Телефон и ПК — в одной сети Wi-Fi. Для USB используется TCP через ADB (см. выше),
  USB-тетеринг не требуется; при мобильном интернете без проброса портов пакеты до ПК не дойдут.

Готовое приложение-компаньон в этом репозитории (`android/`) сначала слушает UDP-порт
и начинает отправку только после первого пакета от ПК — см. раздел «Рукопожатие».

## Совместимость

Версия протокола фиксирована в байте 4. При несовместимых изменениях заголовка версия
увеличивается; ПК игнорирует пакеты с чужой версией и пишет предупреждение в журнал.

> Примечание. В первоначальном ТЗ для Android упоминался упрощённый заголовок из 12 байт
> (4 — sequence, 8 — timestamp). Фактически используется полный 19-байтный заголовок `SIBM`:
> он даёт проверку целостности (magic + длина), уже реализован в ПК-клиенте и не зависит от
> порядка байт платформы. Android-приложение в этом проекте отправляет именно его.
