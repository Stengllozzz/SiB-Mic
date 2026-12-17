using NAudio.CoreAudioApi;
using NAudio.Wave;
using SiBMic.Core.Localization;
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
            throw new ArgumentOutOfRangeException(nameof(sampleRate), L.Get("Audio.Output.SampleRateRange"));
        }

        if (bufferMilliseconds is < 20 or > 5000)
        {
            throw new ArgumentOutOfRangeException(nameof(bufferMilliseconds), L.Get("Audio.Output.BufferRange"));
        }

        lock (_gate)
        {
            if (IsRunning)
            {
                throw new InvalidOperationException(L.Get("Audio.Output.AlreadyRunning"));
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
                    (log ?? _log).Error(L.Format("Audio.Output.PlaybackStoppedError", args.Exception.Message));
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
                L.Format("Audio.Output.Opened", DeviceName, sampleRate, bufferMilliseconds));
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
                _log.Warn(L.Format("Audio.Output.BufferOverflow", _overflowCount));
            }

            return;
        }

        try
        {
            buffer.AddSamples(pcm, offset, count);
        }
        catch (InvalidOperationException ex)
        {
            _log.Warn(L.Format("Audio.Output.AddFailed", ex.Message));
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
            _log.Debug(L.Format("Audio.Output.StopError", ex.Message));
        }

        try
        {
            output?.Dispose();
        }
        catch (Exception ex)
        {
            _log.Debug(L.Format("Audio.Output.DisposeError", ex.Message));
        }

        try
        {
            buffer?.ClearBuffer();
        }
        catch
        {
            // Буфер больше не нужен.
        }

        _log.Info(L.Get("Audio.Output.Stopped"));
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

                log.Warn(L.Get("Audio.Output.SavedDeviceUnavailable"));
            }
            catch (Exception ex)
            {
                log.Warn(L.Format("Audio.Output.SavedDeviceOpenFailed", ex.Message));
            }
        }

        try
        {
            return enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Communications);
        }
        catch (Exception ex)
        {
            log.Warn(L.Format("Audio.Output.CommunicationDeviceUnavailable", ex.Message));
            return enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
        }
    }
}
