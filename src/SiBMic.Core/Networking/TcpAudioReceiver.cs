using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using SiBMic.Core.Logging;
using SiBMic.Core.Protocol;

namespace SiBMic.Core.Networking;

/// <summary>
/// Приём аудио по TCP в USB-режиме через ADB.
///
/// На ПК выполняется <c>adb forward tcp:&lt;порт&gt; tcp:&lt;порт&gt;</c>, после чего
/// 127.0.0.1:порт на ПК ведёт к TCP-серверу приложения на телефоне.
/// Поток — последовательность обычных пакетов SiB-Mic (заголовок 19 байт + PCM),
/// поэтому формат аудио не меняется. Если телефон ещё не готов, подключение
/// повторяется раз в секунду.
/// </summary>
public sealed class TcpAudioReceiver : IAudioReceiver
{
    private readonly object _lifecycle = new();
    private readonly object _sendGate = new();
    private readonly ILogSink? _log;

    private TcpClient? _client;
    private NetworkStream? _stream;
    private Thread? _thread;
    private volatile bool _running;
    private int _port;

    private long _packetsReceived;
    private long _bytesReceived;
    private long _malformedPackets;
    private long _lastPacketTicks;
    private volatile string? _lastEndpoint;

    public TcpAudioReceiver(ILogSink? log = null)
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
                throw new InvalidOperationException("TCP-приёмник уже запущен.");
            }

            _port = port;
            _running = true;
            _lastEndpoint = $"127.0.0.1:{port} (ADB)";
            _thread = new Thread(() => ConnectLoop(port))
            {
                IsBackground = true,
                Name = "SiBMic.TcpReceiver"
            };
            _thread.Start();

            _log?.Info($"USB (ADB): ожидание TCP-подключения к 127.0.0.1:{port}.");
        }
    }

    public void Stop()
    {
        Thread? thread;
        TcpClient? client;

        lock (_lifecycle)
        {
            if (!_running)
            {
                return;
            }

            _running = false;
            _stream = null;
            client = _client;
            _client = null;
            thread = _thread;
            _thread = null;
        }

        try { client?.Close(); } catch (Exception ex) { _log?.Debug("TCP: " + ex.Message); }
        try { thread?.Join(1500); } catch (Exception ex) { _log?.Debug("TCP: " + ex.Message); }

        _log?.Info("USB (ADB): TCP-приём остановлен.");
    }

    public ReceiverStatistics GetStatistics()
    {
        long lastTicks = Interlocked.Read(ref _lastPacketTicks);
        return new ReceiverStatistics(
            Interlocked.Read(ref _packetsReceived),
            Interlocked.Read(ref _bytesReceived),
            Interlocked.Read(ref _malformedPackets),
            0,
            lastTicks == 0 ? default : new DateTime(lastTicks, DateTimeKind.Utc),
            _lastEndpoint);
    }

    public bool SendProbe(ReadOnlySpan<byte> payload, IPEndPoint target)
    {
        NetworkStream? stream;
        lock (_lifecycle)
        {
            stream = _stream;
        }

        if (stream is null || !_running || payload.Length == 0)
        {
            return false;
        }

        try
        {
            lock (_sendGate)
            {
                stream.Write(payload);
                stream.Flush();
            }

            return true;
        }
        catch (Exception ex)
        {
            _log?.Debug("USB (ADB): PING не отправлен: " + ex.Message);
            return false;
        }
    }

    // Широковещательный режим относится только к UDP.
    public bool SendProbeBroadcast(ReadOnlySpan<byte> payload, int port) => false;

    public void Dispose() => Stop();

    private void ConnectLoop(int port)
    {
        bool loggedFailure = false;

        while (_running)
        {
            TcpClient? client = null;
            try
            {
                client = new TcpClient
                {
                    ReceiveBufferSize = 1024 * 1024,
                    NoDelay = true
                };
                client.Connect(IPAddress.Loopback, port);

                NetworkStream stream = client.GetStream();
                lock (_lifecycle)
                {
                    if (!_running)
                    {
                        client.Dispose();
                        return;
                    }

                    _client = client;
                    _stream = stream;
                }

                loggedFailure = false;
                _log?.Info("USB (ADB): ПК подключён к телефону по TCP.");
                ReadLoop(stream);
            }
            catch (Exception ex)
            {
                if (_running && !loggedFailure)
                {
                    loggedFailure = true;
                    _log?.Info(
                        "USB (ADB): телефон ещё не готов (" + ex.Message +
                        "). Убедитесь, что на телефоне выбран USB и нажата кнопка «Старт». Повторяю…");
                }
            }
            finally
            {
                lock (_lifecycle)
                {
                    _stream = null;
                    _client = null;
                }

                try { client?.Dispose(); } catch { /* уже закрыт */ }
            }

            if (_running)
            {
                Thread.Sleep(1000);
            }
        }
    }

    private void ReadLoop(NetworkStream stream)
    {
        byte[] header = new byte[ProtocolConstants.HeaderSize];

        while (_running)
        {
            if (!ReadExact(stream, header, header.Length))
            {
                if (_running)
                {
                    _log?.Warn("USB (ADB): соединение закрыто телефоном. Переподключение…");
                }

                return;
            }

            if (BinaryPrimitives.ReadUInt32LittleEndian(header) != ProtocolConstants.Magic ||
                header[4] != ProtocolConstants.Version)
            {
                Interlocked.Increment(ref _malformedPackets);
                _log?.Warn("USB (ADB): нарушен заголовок пакета, соединение перезапускается.");
                return;
            }

            int payloadLength = BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(17));
            if (payloadLength == 0 ||
                payloadLength > ProtocolConstants.MaxPayloadBytes ||
                (payloadLength & 1) != 0)
            {
                Interlocked.Increment(ref _malformedPackets);
                _log?.Warn($"USB (ADB): недопустимая длина PCM {payloadLength}, соединение перезапускается.");
                return;
            }

            var payload = new byte[payloadLength];
            if (!ReadExact(stream, payload, payload.Length))
            {
                if (_running)
                {
                    _log?.Warn("USB (ADB): пакет оборван. Переподключение…");
                }

                return;
            }

            var datagram = new byte[header.Length + payloadLength];
            header.CopyTo(datagram, 0);
            payload.CopyTo(datagram, header.Length);

            if (!PacketCodec.TryDecode(datagram, out AudioPacket? packet, out PacketDecodeError error) ||
                packet is null)
            {
                Interlocked.Increment(ref _malformedPackets);
                _log?.Warn("USB (ADB): " + PacketCodec.DescribeError(error) +
                           $", всего некорректных: {Interlocked.Read(ref _malformedPackets)}.");
                continue;
            }

            Interlocked.Increment(ref _packetsReceived);
            Interlocked.Add(ref _bytesReceived, datagram.Length);
            Interlocked.Exchange(ref _lastPacketTicks, DateTime.UtcNow.Ticks);

            try
            {
                PacketReceived?.Invoke(packet, new IPEndPoint(IPAddress.Loopback, _port));
            }
            catch (Exception ex)
            {
                _log?.Error("USB (ADB): ошибка обработки аудиопакета: " + ex.Message);
            }
        }
    }

    private static bool ReadExact(NetworkStream stream, byte[] buffer, int count)
    {
        int offset = 0;
        while (offset < count)
        {
            int read;
            try
            {
                read = stream.Read(buffer, offset, count - offset);
            }
            catch
            {
                return false;
            }

            if (read <= 0)
            {
                return false;
            }

            offset += read;
        }

        return true;
    }
}
