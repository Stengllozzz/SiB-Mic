using NAudio.CoreAudioApi;
using NAudio.Wave;
using SiBMic.Core.Logging;

namespace SiBMic.Core.Audio;

/// <summary>
/// Вывод входящего PCM в выбранное устройство Windows через WASAPI (shared mode).
/// Для виртуального микрофона выбирается устройство воспроизведения "CABLE Input":
/// Windows затем показывает парное устройство записи "CABLE Output" как микрофон.
///
/// WASAPI shared mode сам конвертирует частоту/каналы (AUDCLNT_STREAMFLAGS_AUTOCONVERTPCM),
/// поэтому на вход подаётся простой PCM 16-bit mono.
/// </summary>
public sealed class AudioOutput : IDisposable
{
    private readonly object _gate = new();
    private readonly AudioLevelMeter _meter = new();
    private readonly ILogSink? _log;

    private WasapiOut? _output;
    private BufferedWaveProvider? _buffer;
    private long _lastOverflowLogTicks;
    private long _overflowCount;

    public AudioOutput(ILogSink? log = null)
    {
        _log = log;
    }

    public bool IsRunning { get; private set; }

    public string? DeviceName { get; private set; }

    public string? DeviceId { get; private set; }

    public int BufferedMilliseconds
    {
        get
        {
            lock (_gate)
            {
                return _buffer is null ? 0 : (int)_buffer.BufferedDuration.TotalMilliseconds;
            }
        }
    }

    public void Start(string? deviceId, int sampleRate, int bufferMilliseconds, ILogSink? log = null)
    {
        if (sampleRate is < 8000 or > 192000)
        {
            throw new ArgumentOutOfRangeException(nameof(sampleRate), "Частота должна быть в диапазоне 8000..192000 Гц.");
        }

        if (bufferMilliseconds is < 20 or > 5000)
        {
            throw new ArgumentOutOfRangeException(nameof(bufferMilliseconds), "Буфер должен быть в диапазоне 20..5000 мс.");
        }

        lock (_gate)
        {
            if (IsRunning)
            {
                throw new InvalidOperationException("Аудиовыход уже запущен.");
            }

            MMDevice device = ResolveDevice(deviceId, log ?? _log);
            var inputFormat = new WaveFormat(sampleRate, 16, 1);

            var buffer = new BufferedWaveProvider(inputFormat)
            {
                // Запас сверх пользовательского буфера, чтобы пребуфер не переполнял его сразу.
                BufferDuration = TimeSpan.FromMilliseconds(bufferMilliseconds + 500),
                DiscardOnBufferOverflow = true,
                ReadFully = true
            };

            var wasapi = new WasapiOut(device, AudioClientShareMode.Shared, useEventSync: true, latency: 50);
            wasapi.PlaybackStopped += (_, args) =>
            {
                if (args.Exception is not null)
                {
                    (log ?? _log).Error("Аудиовыход остановлен с ошибкой: " + args.Exception.Message);
                }
            };

            try
            {
                wasapi.Init(buffer);
                wasapi.Play();
            }
            catch
            {
                wasapi.Dispose();
                throw;
            }

            _output = wasapi;
            _buffer = buffer;
            IsRunning = true;
            DeviceName = device.FriendlyName;
            DeviceId = device.ID;
            _overflowCount = 0;

            (log ?? _log).Info(
                $"Аудиовыход открыт: «{DeviceName}», {sampleRate} Гц, PCM 16-bit mono " +
                $"(буфер {bufferMilliseconds} мс).");
        }
    }

    public void AddSamples(byte[] pcm, int offset, int count)
    {
        if (count <= 0)
        {
            return;
        }

        BufferedWaveProvider? buffer;
        lock (_gate)
        {
            buffer = _buffer;
        }

        if (buffer is null)
        {
            return;
        }

        _meter.Process(pcm.AsSpan(offset, count));

        if (buffer.BufferedBytes >= buffer.BufferLength)
        {
            _overflowCount++;
            long now = Environment.TickCount64;
            if (now - Interlocked.Read(ref _lastOverflowLogTicks) > 5000)
            {
                Interlocked.Exchange(ref _lastOverflowLogTicks, now);
                _log.Warn(
                    $"Аудиобуфер переполнен ({_overflowCount} раз): пакеты отбрасываются. " +
                    "Увеличьте буфер или проверьте сеть.");
            }

            return;
        }

        try
        {
            buffer.AddSamples(pcm, offset, count);
        }
        catch (InvalidOperationException ex)
        {
            _log.Warn("Не удалось добавить аудио в буфер: " + ex.Message);
        }
    }

    /// <summary>Пиковый уровень с прошлого вызова (0..1).</summary>
    public float ReadLevel() => _meter.ReadPeak();

    public void ClearBuffer()
    {
        lock (_gate)
        {
            _buffer?.ClearBuffer();
        }
    }

    public void Stop()
    {
        WasapiOut? output;
        BufferedWaveProvider? buffer;

        lock (_gate)
        {
            if (!IsRunning)
            {
                return;
            }

            IsRunning = false;
            output = _output;
            buffer = _buffer;
            _output = null;
            _buffer = null;
        }

        try
        {
            output?.Stop();
        }
        catch (Exception ex)
        {
            _log.Debug("Ошибка остановки WASAPI: " + ex.Message);
        }

        try
        {
            output?.Dispose();
        }
        catch (Exception ex)
        {
            _log.Debug("Ошибка освобождения WASAPI: " + ex.Message);
        }

        try
        {
            buffer?.ClearBuffer();
        }
        catch
        {
            // Буфер больше не нужен.
        }

        _log.Info("Аудиовыход остановлен.");
    }

    public void Dispose() => Stop();

    private static MMDevice ResolveDevice(string? deviceId, ILogSink? log)
    {
        using var enumerator = new MMDeviceEnumerator();

        if (!string.IsNullOrWhiteSpace(deviceId))
        {
            try
            {
                MMDevice? device = enumerator.GetDevice(deviceId);
                if (device is not null && device.State == DeviceState.Active)
                {
                    return device;
                }

                log.Warn("Сохранённое аудиоустройство недоступно. Используется устройство по умолчанию.");
            }
            catch (Exception ex)
            {
                log.Warn($"Не удалось открыть сохранённое аудиоустройство: {ex.Message}");
            }
        }

        try
        {
            return enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Communications);
        }
        catch (Exception ex)
        {
            log.Warn("Устройство связи по умолчанию недоступно: " + ex.Message);
            return enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
        }
    }
}
