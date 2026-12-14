using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using SiBMic.Core.Logging;
using SiBMic.Core.Protocol;

namespace SiBMic.Core.Networking;

/// <summary>
/// UDP-приёмник аудиопакетов. Работает в фоновом потоке, проверяет заголовок
/// и (опционально) адрес отправителя, затем отдаёт пакет через событие PacketReceived.
/// </summary>
public sealed class UdpAudioReceiver : IAudioReceiver
{
    private const long LogThrottleTicks = 5_000; // предупреждения не чаще раза в 5 секунд

    /// <summary>Собственный широковещательный PING приходит и на наш порт — его не считаем ошибкой.</summary>
    private static readonly byte[] HandshakeBytes = Encoding.ASCII.GetBytes(ProtocolConstants.HandshakePayload);

    private readonly object _lifecycle = new();
    private readonly ILogSink? _log;

    private UdpClient? _client;
    private Thread? _thread;
    private volatile bool _running;
    private IPAddress? _expectedAddress;
    private int _port;

    private long _packetsReceived;
    private long _bytesReceived;
    private long _malformedPackets;
    private long _foreignPackets;
    private long _lastPacketTicks;
    private volatile string? _lastEndpoint;
    private long _lastForeignLogTicks;
    private long _lastMalformedLogTicks;
    private long _lastSocketErrorLogTicks;

    public UdpAudioReceiver(ILogSink? log = null)
    {
        _log = log;
    }

    public event Action<AudioPacket, IPEndPoint>? PacketReceived;

    public bool IsRunning => _running;

    public int Port => _port;

    public void Start(int port, string? expectedSourceIp)
    {
        if (port is < 1 or > 65535)
        {
            throw new ArgumentOutOfRangeException(nameof(port), "Порт должен быть в диапазоне 1..65535.");
        }

        lock (_lifecycle)
        {
            if (_running)
            {
                throw new InvalidOperationException("UDP-приёмник уже запущен.");
            }

            IPAddress? expected = null;
            if (!string.IsNullOrWhiteSpace(expectedSourceIp))
            {
                if (!IPAddress.TryParse(expectedSourceIp.Trim(), out var parsed) ||
                    parsed.AddressFamily != AddressFamily.InterNetwork)
                {
                    throw new ArgumentException($"Некорректный IPv4-адрес: {expectedSourceIp}.", nameof(expectedSourceIp));
                }

                expected = parsed;
            }

            var client = new UdpClient(AddressFamily.InterNetwork);
            try
            {
                // Большой буфер сокета спасает при коротких подвисаниях планировщика.
                client.Client.ReceiveBufferSize = 4 * 1024 * 1024;
                // Автопоиск: широковещательные пакеты рукопожатия.
                client.EnableBroadcast = true;
                client.Client.Bind(new IPEndPoint(IPAddress.Any, port));
            }
            catch
            {
                client.Dispose();
                throw;
            }

            _client = client;
            _expectedAddress = expected;
            _port = port;
            _running = true;

            _thread = new Thread(() => ReceiveLoop(client))
            {
                IsBackground = true,
                Name = "SiBMic.UdpReceiver"
            };
            _thread.Start();

            _log.Info(expected is null
                ? $"UDP-порт {port} открыт. Фильтр по IP отключён (принимаются пакеты с любого адреса)."
                : $"UDP-порт {port} открыт. Ожидаем пакеты от {expected}.");
        }
    }

    public void Stop()
    {
        UdpClient? client;
        Thread? thread;

        lock (_lifecycle)
        {
            if (!_running)
            {
                return;
            }

            _running = false;
            client = _client;
            thread = _thread;
            _client = null;
            _thread = null;
        }

        try
        {
            client?.Dispose();
        }
        catch (Exception ex)
        {
            _log.Debug("Ошибка при закрытии UDP-сокета: " + ex.Message);
        }

        try
        {
            thread?.Join(1500);
        }
        catch (Exception ex)
        {
            _log.Debug("Ошибка при остановке потока приёмника: " + ex.Message);
        }

        _log.Info("UDP-приём остановлен.");
    }

    public ReceiverStatistics GetStatistics()
    {
        long lastTicks = Interlocked.Read(ref _lastPacketTicks);
        return new ReceiverStatistics(
            Interlocked.Read(ref _packetsReceived),
            Interlocked.Read(ref _bytesReceived),
            Interlocked.Read(ref _malformedPackets),
            Interlocked.Read(ref _foreignPackets),
            lastTicks == 0 ? default : new DateTime(lastTicks, DateTimeKind.Utc),
            _lastEndpoint);
    }

    /// <summary>
    /// Отправляет служебный пакет (рукопожатие "START") с того же сокета, на котором идёт приём,
    /// чтобы телефон отвечал именно на этот UDP-порт.
    /// </summary>
    public bool SendProbe(ReadOnlySpan<byte> payload, IPEndPoint target)
    {
        UdpClient? client = _client;
        if (client is null || !_running || payload.Length == 0)
        {
            return false;
        }

        try
        {
            byte[] buffer = payload.ToArray();
            client.Send(buffer, buffer.Length, target);
            return true;
        }
        catch (Exception ex)
        {
            _log.Debug($"Не удалось отправить рукопожатие на {target}: {ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// Автопоиск: отправляет рукопожатие на широковещательные адреса всех активных
    /// IPv4-интерфейсов (Wi-Fi, USB-тетеринг, Ethernet). Телефон сам запомнит адрес ПК,
    /// поэтому вводить IP вручную не нужно.
    /// </summary>
    public bool SendProbeBroadcast(ReadOnlySpan<byte> payload, int port)
    {
        UdpClient? client = _client;
        if (client is null || !_running || payload.Length == 0 || port is < 1 or > 65535)
        {
            return false;
        }

        byte[] buffer = payload.ToArray();
        bool sent = false;
        foreach (IPEndPoint target in GetBroadcastTargets(port))
        {
            try
            {
                client.Send(buffer, buffer.Length, target);
                sent = true;
            }
            catch (Exception ex)
            {
                _log.Debug($"Широковещательный пакет на {target} не отправлен: {ex.Message}");
            }
        }

        return sent;
    }

    /// <summary>Глобальный broadcast + направленный broadcast каждой подсети (192.168.x.255 и т.п.).</summary>
    private static IEnumerable<IPEndPoint> GetBroadcastTargets(int port)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);

        if (seen.Add(IPAddress.Broadcast.ToString()))
        {
            yield return new IPEndPoint(IPAddress.Broadcast, port);
        }

        NetworkInterface[] interfaces;
        try
        {
            interfaces = NetworkInterface.GetAllNetworkInterfaces();
        }
        catch
        {
            yield break;
        }

        foreach (NetworkInterface nic in interfaces)
        {
            if (nic.OperationalStatus != OperationalStatus.Up ||
                nic.NetworkInterfaceType == NetworkInterfaceType.Loopback)
            {
                continue;
            }

            IPInterfaceProperties properties;
            try
            {
                properties = nic.GetIPProperties();
            }
            catch
            {
                continue;
            }

            foreach (UnicastIPAddressInformation unicast in properties.UnicastAddresses)
            {
                if (unicast.Address.AddressFamily != AddressFamily.InterNetwork ||
                    IPAddress.IsLoopback(unicast.Address))
                {
                    continue;
                }

                IPAddress? mask = unicast.IPv4Mask;
                if (mask is null)
                {
                    continue;
                }

                byte[] addressBytes = unicast.Address.GetAddressBytes();
                byte[] maskBytes = mask.GetAddressBytes();
                if (addressBytes.Length != 4 || maskBytes.Length != 4)
                {
                    continue;
                }

                var broadcast = new byte[4];
                bool differs = false;
                for (int i = 0; i < 4; i++)
                {
                    broadcast[i] = (byte)(addressBytes[i] | (byte)~maskBytes[i]);
                    differs |= broadcast[i] != addressBytes[i];
                }

                // Маска /32 (VPN, петля) — направленного broadcast нет.
                if (!differs)
                {
                    continue;
                }

                string key = new IPAddress(broadcast).ToString();
                if (seen.Add(key))
                {
                    yield return new IPEndPoint(new IPAddress(broadcast), port);
                }
            }
        }
    }

    private void ReceiveLoop(UdpClient client)
    {
        var remote = new IPEndPoint(IPAddress.Any, 0);

        while (_running)
        {
            byte[] datagram;
            try
            {
                datagram = client.Receive(ref remote);
            }
            catch (SocketException) when (!_running)
            {
                break;
            }
            catch (ObjectDisposedException)
            {
                break;
            }
            catch (SocketException ex)
            {
                if (!_running)
                {
                    break;
                }

                // ConnectionReset приходит от Windows, когда телефон закрыл UDP-сокет:
                // наш PING ушёл, а порт больше не слушается. Это штатное «телефон не в сети»,
                // а не сбой приёма — не засоряем журнал, ждём следующий пакет.
                if (ex.SocketErrorCode == SocketError.ConnectionReset)
                {
                    Thread.Sleep(100);
                    continue;
                }

                LogThrottled(ref _lastSocketErrorLogTicks,
                    () => _log.Warn($"Ошибка UDP-приёма: {ex.SocketErrorCode} ({ex.Message}). Повтор через 100 мс."),
                    $"Ошибки UDP-приёма повторяются: {ex.SocketErrorCode}.");
                Thread.Sleep(100);
                continue;
            }
            catch (Exception ex)
            {
                if (!_running)
                {
                    break;
                }

                _log.Error("Неожиданная ошибка UDP-приёма: " + ex.Message);
                Thread.Sleep(100);
                continue;
            }

            // Широковещательный PING автопоиска приходит и на собственный порт ПК.
            // Это не мусор и не потеря — просто пропускаем без статистики.
            if (datagram.Length == HandshakeBytes.Length &&
                datagram.AsSpan().SequenceEqual(HandshakeBytes))
            {
                continue;
            }

            Interlocked.Increment(ref _packetsReceived);
            Interlocked.Add(ref _bytesReceived, datagram.Length);

            if (_expectedAddress is not null && !remote.Address.Equals(_expectedAddress))
            {
                Interlocked.Increment(ref _foreignPackets);
                LogThrottled(ref _lastForeignLogTicks,
                    () => _log.Warn($"Пакет с чужого адреса {remote} проигнорирован (ожидается {_expectedAddress})."),
                    $"Пакеты с чужого адреса игнорируются, всего: {Interlocked.Read(ref _foreignPackets)}.");
                continue;
            }

            if (!PacketCodec.TryDecode(datagram, out var packet, out var error) || packet is null)
            {
                Interlocked.Increment(ref _malformedPackets);
                LogThrottled(ref _lastMalformedLogTicks,
                    () => _log.Warn($"Отброшен некорректный пакет от {remote}: {PacketCodec.DescribeError(error)}."),
                    $"Некорректные пакеты: {Interlocked.Read(ref _malformedPackets)}.");
                continue;
            }

            Interlocked.Exchange(ref _lastPacketTicks, DateTime.UtcNow.Ticks);
            _lastEndpoint = remote.ToString();

            try
            {
                PacketReceived?.Invoke(packet, remote);
            }
            catch (Exception ex)
            {
                _log.Error("Ошибка обработки аудиопакета: " + ex.Message);
            }
        }
    }

    private void LogThrottled(ref long lastTicksField, Action firstMessage, string repeatSummary)
    {
        long now = Environment.TickCount64;
        long previous = Interlocked.Read(ref lastTicksField);
        if (now - previous < LogThrottleTicks)
        {
            return;
        }

        Interlocked.Exchange(ref lastTicksField, now);
        if (previous == 0)
        {
            firstMessage();
        }
        else
        {
            _log.Warn(repeatSummary);
        }
    }

    public void Dispose() => Stop();
}
