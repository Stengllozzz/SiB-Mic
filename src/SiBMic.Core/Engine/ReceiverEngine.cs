using System.Net;
using System.Net.Sockets;
using System.Text;
using SiBMic.Core.Audio;
using SiBMic.Core.Logging;
using SiBMic.Core.Networking;
using SiBMic.Core.Protocol;

namespace SiBMic.Core.Engine;

public enum EngineState
{
    Stopped,
    Listening,
    Receiving,
    NoSignal,
    Paused,
    Faulted
}

public sealed record EngineStatus(EngineState State, string Message);

public sealed record ReceiverOptions
{
    public int Port { get; init; } = ProtocolConstants.DefaultPort;

    /// <summary>IPv4 телефона. Пусто/одна звёздочка — принимать с любого адреса.</summary>
    public string? ExpectedSourceIp { get; init; }

    /// <summary>
    /// Автопоиск телефона: ПК шлёт широковещательное рукопожатие во все подсети,
    /// телефон отвечает звуком. IP вводить не нужно (работает по Wi-Fi и USB-тетерингу).
    /// </summary>
    public bool AutoDiscover { get; init; }

    /// <summary>
    /// USB-режим через ADB: приём по TCP с 127.0.0.1:порт (adb forward),
    /// вместо UDP. IP и USB-тетеринг не нужны.
    /// </summary>
    public bool UseTcp { get; init; }

    public int SampleRate { get; init; } = ProtocolConstants.StandardSampleRate;

    public int BufferMilliseconds { get; init; } = 120;

    /// <summary>MMDevice ID устройства воспроизведения ("CABLE Input").</summary>
    public string? OutputDeviceId { get; init; }

    public int JitterHoldMilliseconds { get; init; } = 60;

    /// <summary>
    /// Порт на телефоне, куда отправляется рукопожатие "START".
    /// Если не задан — используется <see cref="Port"/> (телефон и ПК слушают один и тот же порт).
    /// </summary>
    public int? HandshakePort { get; init; }
}

public sealed record ReceiverSnapshot(
    long PacketsReceived,
    long BytesReceived,
    long MalformedPackets,
    long ForeignPackets,
    long DeliveredFrames,
    long LostPackets,
    long DuplicatePackets,
    long LatePackets,
    long ReorderedPackets,
    long DroppedPackets,
    int PacketsPerSecond,
    int BufferedMilliseconds,
    int JitterPendingMilliseconds,
    DateTime LastPacketUtc,
    string? LastEndpoint)
{
    public static ReceiverSnapshot Empty { get; } = new(
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, default, null);
}

/// <summary>
/// Связывает UDP-приём, jitter-буфер и аудиовыход. UI работает только с этим классом.
/// </summary>
public sealed class ReceiverEngine : IDisposable
{
    private readonly object _gate = new();
    private readonly object _statusGate = new();
    private readonly ILogSink _log;

    private IAudioReceiver? _receiver;
    private JitterBuffer? _jitter;
    private AudioOutput? _audio;
    private ReceiverOptions? _options;
    private Timer? _timer;
    private Timer? _probeTimer;
    private byte[]? _probePayload;
    private IPEndPoint? _probeTarget;
    private int _probePort;
    private bool _probeBroadcast;
    private int _probeTick;

    private volatile bool _running;
    private volatile bool _audioActive;
    private volatile bool _hasEverReceived;

    private ReceiverSnapshot _snapshot = ReceiverSnapshot.Empty;
    private long _previousPackets;
    private long _previousSnapshotTick;
    private EngineState _lastState = EngineState.Stopped;
    private string? _lastMessage;

    public ReceiverEngine(ILogSink log)
    {
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public event Action<EngineStatus>? StatusChanged;

    public bool IsRunning => _running;

    public bool IsAudioActive => _audioActive;

    public ReceiverSnapshot CurrentSnapshot => Volatile.Read(ref _snapshot);

    public void Start(ReceiverOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (options.Port is < 1 or > 65535)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "Порт должен быть в диапазоне 1..65535.");
        }

        if (options.SampleRate is < 8000 or > 192000)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "Некорректная частота дискретизации.");
        }

        if (options.BufferMilliseconds is < 20 or > 2000)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "Буфер должен быть в диапазоне 20..2000 мс.");
        }

        // В TCP-режиме (USB через ADB) IP не нужен: подключаемся к 127.0.0.1.
        string? sourceIp = options.UseTcp ? null : NormalizeSourceIp(options.ExpectedSourceIp);

        lock (_gate)
        {
            if (_running)
            {
                throw new InvalidOperationException("Приём уже запущен.");
            }

            var audio = new AudioOutput(_log);
            var jitter = CreateJitter(audio, options);
            IAudioReceiver receiver = options.UseTcp
                ? new TcpAudioReceiver(_log)
                : new UdpAudioReceiver(_log);
            receiver.PacketReceived += OnPacketReceived;

            try
            {
                audio.Start(options.OutputDeviceId, options.SampleRate, options.BufferMilliseconds, _log);
                receiver.Start(options.Port, sourceIp);
            }
            catch
            {
                receiver.PacketReceived -= OnPacketReceived;
                try { receiver.Dispose(); } catch { /* уже остановлен */ }
                jitter.Dispose();
                audio.Dispose();
                throw;
            }

            _options = options with { ExpectedSourceIp = sourceIp };
            _receiver = receiver;
            _jitter = jitter;
            _audio = audio;
            _running = true;
            _audioActive = true;
            _hasEverReceived = false;
            _previousPackets = 0;
            _previousSnapshotTick = Environment.TickCount64;
            Volatile.Write(ref _snapshot, ReceiverSnapshot.Empty);
            _timer = new Timer(OnTimer, null, 250, 250);

            // Рукопожатие и keepalive: телефон начинает передачу только после пакета от ПК
            // и ставит её на паузу, если ПК молчит. Поэтому шлём пакет раз в секунду
            // ВСЕГДА (а не только при тишине), иначе телефон периодически «засыпает».
            // Отправляем с того же сокета, чтобы звук вернулся на наш порт.
            int probePort = options.HandshakePort ?? options.Port;
            bool canProbe = probePort is >= 1 and <= 65535 &&
                            (options.UseTcp || sourceIp is not null || options.AutoDiscover);
            if (canProbe)
            {
                _probePort = probePort;
                _probeBroadcast = !options.UseTcp && sourceIp is null;
                _probeTarget = options.UseTcp
                    ? new IPEndPoint(IPAddress.Loopback, probePort)
                    : sourceIp is null
                        ? null
                        : new IPEndPoint(IPAddress.Parse(sourceIp), probePort);
                _probePayload = Encoding.ASCII.GetBytes(ProtocolConstants.HandshakePayload);
                _probeTimer = new Timer(OnProbeTimer, null, 300, 1000);
                _log.Info(options.UseTcp
                    ? $"USB (ADB): PING раз в секунду на 127.0.0.1:{probePort}."
                    : _probeBroadcast
                        ? $"Автопоиск: широковещательное рукопожатие \"{ProtocolConstants.HandshakePayload}\" на порт {probePort}."
                        : $"Рукопожатие: отправляю \"{ProtocolConstants.HandshakePayload}\" на {_probeTarget}.");
            }

            _log.Info("Приём запущен.");
        }

        PublishStatus(EngineState.Listening, BuildWaitingMessage(options, sourceIp));
    }

    /// <summary>Пауза/возобновление вывода звука. UDP-сокет при паузе остаётся открытым.</summary>
    public void SetAudioActive(bool active)
    {
        AudioOutput? audioToStop = null;
        JitterBuffer? jitterToStop = null;
        Exception? resumeError = null;

        lock (_gate)
        {
            if (!_running || _audioActive == active)
            {
                return;
            }

            if (!active)
            {
                _audioActive = false;
                audioToStop = _audio;
                jitterToStop = _jitter;
                _audio = null;
                _jitter = null;
            }
            else
            {
                try
                {
                    var options = _options!;
                    var audio = new AudioOutput(_log);
                    audio.Start(options.OutputDeviceId, options.SampleRate, options.BufferMilliseconds, _log);
                    _audio = audio;
                    _jitter = CreateJitter(audio, options);
                    _audioActive = true;
                    _hasEverReceived = false;
                    _log.Info("Вывод звука возобновлён.");
                }
                catch (Exception ex)
                {
                    resumeError = ex;
                    _log.Error("Не удалось возобновить аудиовыход: " + ex.Message);
                }
            }
        }

        try { jitterToStop?.Dispose(); } catch { /* ignore */ }
        try { audioToStop?.Stop(); } catch { /* ignore */ }
        try { audioToStop?.Dispose(); } catch { /* ignore */ }

        if (resumeError is not null)
        {
            PublishStatus(EngineState.Faulted, "Ошибка аудиовыхода: " + resumeError.Message);
            return;
        }

        if (active)
        {
            PublishStatus(EngineState.Listening, "Ожидание аудиопакетов...");
        }
        else
        {
            PublishStatus(EngineState.Paused, "Пауза: звук не выводится, UDP-порт продолжает слушаться.");
        }
    }

    public float ReadLevel()
    {
        AudioOutput? audio = _audio;
        return audio is not null && _audioActive ? audio.ReadLevel() : 0f;
    }

    public void Stop()
    {
        Timer? timer;
        Timer? probeTimer;
        IAudioReceiver? receiver;
        JitterBuffer? jitter;
        AudioOutput? audio;

        lock (_gate)
        {
            if (!_running)
            {
                return;
            }

            _running = false;
            _audioActive = false;
            timer = _timer;
            probeTimer = _probeTimer;
            receiver = _receiver;
            jitter = _jitter;
            audio = _audio;
            _timer = null;
            _probeTimer = null;
            _probeTarget = null;
            _probePayload = null;
            _probePort = 0;
            _probeBroadcast = false;
            _receiver = null;
            _jitter = null;
            _audio = null;
            _options = null;
        }

        timer?.Dispose();
        probeTimer?.Dispose();

        if (receiver is not null)
        {
            receiver.PacketReceived -= OnPacketReceived;
            try { receiver.Dispose(); } catch (Exception ex) { _log.Debug("Ошибка остановки приёмника: " + ex.Message); }
        }

        try { jitter?.Dispose(); } catch (Exception ex) { _log.Debug("Ошибка jitter-буфера: " + ex.Message); }
        try { audio?.Dispose(); } catch (Exception ex) { _log.Debug("Ошибка аудиовыхода: " + ex.Message); }

        Volatile.Write(ref _snapshot, ReceiverSnapshot.Empty);
        PublishStatus(EngineState.Stopped, "Отключено.");
    }

    public void Dispose()
    {
        Stop();
        GC.SuppressFinalize(this);
    }

    private JitterBuffer CreateJitter(AudioOutput audio, ReceiverOptions options) =>
        new(
            payload => audio.AddSamples(payload, 0, payload.Length),
            new JitterBufferOptions
            {
                HoldMilliseconds = Math.Max(20, options.JitterHoldMilliseconds),
                PrebufferMilliseconds = options.BufferMilliseconds,
                BytesPerSecond = options.SampleRate * 2,
                AutoPump = true
            },
            _log);

    private void OnPacketReceived(AudioPacket packet, IPEndPoint remote)
    {
        if (!_running || !_audioActive)
        {
            return;
        }

        _hasEverReceived = true;
        _jitter?.Add(packet.Sequence, packet.Payload);
    }

    private void OnTimer(object? state)
    {
        try
        {
            IAudioReceiver? receiver = _receiver;
            JitterBuffer? jitter = _jitter;
            AudioOutput? audio = _audio;
            ReceiverOptions? options = _options;

            if (!_running || receiver is null || jitter is null || audio is null || options is null)
            {
                return;
            }

            ReceiverStatistics r = receiver.GetStatistics();
            JitterStatistics j = jitter.GetStatistics();

            long nowTick = Environment.TickCount64;
            double elapsedSeconds = Math.Max(0.001, (nowTick - _previousSnapshotTick) / 1000.0);
            int packetsPerSecond = (int)Math.Round((r.PacketsReceived - _previousPackets) / elapsedSeconds);
            _previousPackets = r.PacketsReceived;
            _previousSnapshotTick = nowTick;

            var snapshot = new ReceiverSnapshot(
                r.PacketsReceived,
                r.BytesReceived,
                r.MalformedPackets,
                r.ForeignPackets,
                j.Delivered,
                j.Lost,
                j.Duplicate,
                j.Late,
                j.Reordered,
                j.Dropped,
                packetsPerSecond,
                audio.BufferedMilliseconds,
                j.BufferedMilliseconds,
                r.LastPacketUtc,
                r.LastEndpoint);

            Volatile.Write(ref _snapshot, snapshot);

            TimeSpan silence = r.LastPacketUtc == default
                ? TimeSpan.MaxValue
                : DateTime.UtcNow - r.LastPacketUtc;

            if (!_audioActive)
            {
                PublishStatus(EngineState.Paused, "Пауза: звук не выводится, UDP-порт продолжает слушаться.");
            }
            else if (silence.TotalMilliseconds < 2500)
            {
                PublishStatus(
                    EngineState.Receiving,
                    $"Подключено: {r.LastEndpoint} → «{audio.DeviceName}»");
            }
            else if (silence.TotalSeconds < 6)
            {
                // Короткий пропуск: не пугаем пользователя, просто ждём.
                PublishStatus(
                    EngineState.Listening,
                    $"Ожидание данных от телефона… ({(int)silence.TotalSeconds} с без пакетов)");
            }
            else if (_hasEverReceived || r.PacketsReceived > 0)
            {
                PublishStatus(
                    EngineState.NoSignal,
                    $"Связь потеряна: нет пакетов {(int)silence.TotalSeconds} с. " +
                    "Проверьте телефон, кабель/ADB и Wi-Fi — приём продолжается автоматически.");
            }
            else
            {
                PublishStatus(
                    EngineState.Listening,
                    BuildWaitingMessage(options, options.ExpectedSourceIp));
            }
        }
        catch (Exception ex)
        {
            _log.Error("Ошибка в цикле статистики: " + ex.Message);
        }
    }

    private void OnProbeTimer(object? state)
    {
        try
        {
            IAudioReceiver? receiver = _receiver;
            IPEndPoint? target = _probeTarget;
            byte[]? payload = _probePayload;

            if (!_running || receiver is null || payload is null)
            {
                return;
            }

            if (_probeBroadcast)
            {
                _probeTick++;

                // Телефон уже отвечает — шлём keepalive точечно на его IP:порт прослушивания.
                // Раз в 5 секунд повторяем broadcast: телефон мог перезапуститься и сменить адрес.
                string? lastEndpoint = receiver.GetStatistics().LastEndpoint;
                if (_probeTick % 5 != 0 &&
                    lastEndpoint is not null &&
                    IPEndPoint.TryParse(lastEndpoint, out IPEndPoint? peer))
                {
                    receiver.SendProbe(payload, new IPEndPoint(peer.Address, _probePort));
                }
                else
                {
                    receiver.SendProbeBroadcast(payload, _probePort);
                }

                return;
            }

            if (target is not null)
            {
                receiver.SendProbe(payload, target);
            }
        }
        catch (Exception ex)
        {
            _log.Debug("Ошибка рукопожатия: " + ex.Message);
        }
    }

    private void PublishStatus(EngineState state, string message)
    {
        lock (_statusGate)
        {
            if (_lastState == state && string.Equals(_lastMessage, message, StringComparison.Ordinal))
            {
                return;
            }

            _lastState = state;
            _lastMessage = message;
        }

        try
        {
            StatusChanged?.Invoke(new EngineStatus(state, message));
        }
        catch (Exception ex)
        {
            _log.Debug("Ошибка обработчика статуса: " + ex.Message);
        }
    }

    private static string BuildWaitingMessage(ReceiverOptions options, string? sourceIp)
    {
        if (options.UseTcp)
        {
            return $"USB (ADB): ожидание соединения на порту {options.Port}. " +
                   "На телефоне выберите USB и нажмите «Старт».";
        }

        if (options.AutoDiscover)
        {
            return $"Автопоиск телефона на UDP-порту {options.Port}. " +
                   "Нажмите «Старт» в приложении на телефоне — адрес определится сам.";
        }

        string source = string.IsNullOrWhiteSpace(sourceIp) || sourceIp == "*"
            ? "любого адреса"
            : sourceIp;
        return $"Ожидание пакетов от {source} на UDP-порту {options.Port}. Запустите отправитель на телефоне.";
    }

    private static string? NormalizeSourceIp(string? sourceIp)
    {
        if (string.IsNullOrWhiteSpace(sourceIp) || sourceIp.Trim() == "*")
        {
            return null;
        }

        string trimmed = sourceIp.Trim();
        if (!IPAddress.TryParse(trimmed, out IPAddress? parsed) || parsed.AddressFamily != AddressFamily.InterNetwork)
        {
            throw new ArgumentException($"Некорректный IPv4-адрес телефона: {sourceIp}.", nameof(sourceIp));
        }

        return parsed.ToString();
    }
}
