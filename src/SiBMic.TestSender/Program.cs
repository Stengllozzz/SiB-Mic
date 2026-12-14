using System.Buffers.Binary;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using SiBMic.Core.Audio;
using SiBMic.Core.Engine;
using SiBMic.Core.Logging;
using SiBMic.Core.Networking;
using SiBMic.Core.Protocol;

namespace SiBMic.TestSender;

/// <summary>
/// Тестовый отправитель: генерирует синусоиду и шлёт её UDP-пакетами SiB Mic.
/// Позволяет проверить ПК-клиент без Android-телефона.
///
/// Примеры:
///   SiBMic.TestSender --host 127.0.0.1 --port 5000 --seconds 30
///   SiBMic.TestSender --selftest
///   SiBMic.TestSender --handshake-selftest
/// </summary>
internal static class Program
{
    private static int Main(string[] args)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;

        try
        {
            if (args.Any(a => a.Equals("--handshake-selftest", StringComparison.OrdinalIgnoreCase)))
            {
                return RunHandshakeSelfTest(ParseOptions(args));
            }

            if (args.Any(a => a.Equals("--tcp-selftest", StringComparison.OrdinalIgnoreCase)))
            {
                return RunTcpSelfTest(ParseOptions(args));
            }

            if (args.Any(a => a.Equals("--selftest", StringComparison.OrdinalIgnoreCase)))
            {
                return RunSelfTest(ParseOptions(args));
            }

            var options = ParseOptions(args);
            PrintHelp(options);
            SendTone(options, CancellationToken.None);
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("ERROR: " + ex.Message);
            return 1;
        }
    }

    private static int RunSelfTest(SenderOptions options)
    {
        const int rate = 48000;
        const int frameMs = 10;
        const double seconds = 1.5;
        int port = options.Port == ProtocolConstants.DefaultPort ? 5077 : options.Port;

        Console.WriteLine("=== SiB Mic self-test ===");
        Console.WriteLine($"UDP 127.0.0.1:{port}, {rate} Hz, {frameMs} ms frames, {seconds} s tone");

        var devices = AudioDeviceEnumerator.GetRenderDevices();
        Console.WriteLine($"Audio render devices: {devices.Count}");
        foreach (var device in devices.Take(5))
        {
            Console.WriteLine($"  - {device}");
        }

        AudioOutput? audio = null;
        try
        {
            audio = new AudioOutput();
            audio.Start(null, rate, 200);
            Console.WriteLine($"Audio output: {audio.DeviceName}");
        }
        catch (Exception ex)
        {
            Console.WriteLine("Audio output skipped (network/jitter will still be tested): " + ex.Message);
            audio?.Dispose();
            audio = null;
        }

        long receivedBytes = 0;
        var meter = new AudioLevelMeter();
        using var jitter = new JitterBuffer(
            payload =>
            {
                meter.Process(payload);
                Interlocked.Add(ref receivedBytes, payload.Length);
                audio?.AddSamples(payload, 0, payload.Length);
            },
            new JitterBufferOptions
            {
                HoldMilliseconds = 60,
                PrebufferMilliseconds = 100,
                BytesPerSecond = rate * 2
            });

        using var receiver = new UdpAudioReceiver();
        receiver.PacketReceived += (packet, _) => jitter.Add(packet.Sequence, packet.Payload);
        receiver.Start(port, "127.0.0.1");

        int sentPackets = 0;
        try
        {
            sentPackets = SendTone(
                options with { Host = "127.0.0.1", Port = port, Rate = rate, FrameMs = frameMs, Seconds = seconds, Amplitude = 0.05 },
                CancellationToken.None,
                quiet: true);

            Thread.Sleep(400);

            // Проверяем, что мусорные датаграммы не ломают приёмник.
            using (var junk = new UdpClient())
            {
                for (int i = 0; i < 5; i++)
                {
                    byte[] garbage = { 1, 2, 3, 4, 5, 6, 7 };
                    junk.Send(garbage, garbage.Length, new IPEndPoint(IPAddress.Loopback, port));
                }
            }

            Thread.Sleep(300);

            ReceiverStatistics rs = receiver.GetStatistics();
            JitterStatistics js = jitter.GetStatistics();
            float peak = meter.ReadPeak();
            int expectedPackets = (int)(seconds * 1000 / frameMs);

            Console.WriteLine();
            Console.WriteLine($"Packets received : {rs.PacketsReceived} (sent {sentPackets}, expected ~{expectedPackets})");
            Console.WriteLine($"Malformed dropped: {rs.MalformedPackets}");
            Console.WriteLine($"Frames delivered : {js.Delivered}");
            Console.WriteLine($"Lost / duplicate : {js.Lost} / {js.Duplicate}");
            Console.WriteLine($"Audio bytes      : {Interlocked.Read(ref receivedBytes)}");
            Console.WriteLine($"Peak level       : {peak:0.0000}");
            if (audio is not null)
            {
                Console.WriteLine($"Device buffer    : {audio.BufferedMilliseconds} ms");
            }

            bool pass = rs.PacketsReceived >= expectedPackets * 0.9
                        && rs.MalformedPackets >= 5
                        && js.Delivered > 0
                        && Interlocked.Read(ref receivedBytes) > 0
                        && peak > 0.01;

            Console.WriteLine();
            Console.WriteLine(pass ? "RESULT: PASS" : "RESULT: FAIL");
            return pass ? 0 : 1;
        }
        finally
        {
            audio?.Dispose();
        }
    }

    /// <summary>
    /// Проверяет TCP-приём для USB-режима через ADB: «телефон» — TCP-сервер,
    /// ПК подключается как клиент, получает PING и пакеты SiB Mic,
    /// затем переподключается после разрыва.
    /// </summary>
    private static int RunTcpSelfTest(SenderOptions options)
    {
        const int rate = 48000;
        const int frameMs = 10;
        int port = options.Port == ProtocolConstants.DefaultPort ? 5079 : options.Port;

        Console.WriteLine("=== SiB Mic TCP (USB/ADB) self-test ===");
        Console.WriteLine($"PC connects to 127.0.0.1:{port}, mock phone streams SIBM frames");

        using var listener = new TcpListener(IPAddress.Loopback, port);
        listener.Start();

        var probeReceived = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        int connectionCount = 0;
        int sentPackets = 0;
        Exception? serverError = null;

        var server = new Thread(() =>
        {
            try
            {
                // Два подключения: первое и повторное после разрыва.
                for (int round = 0; round < 2; round++)
                {
                    using TcpClient client = listener.AcceptTcpClient();
                    Interlocked.Increment(ref connectionCount);
                    client.NoDelay = true;
                    NetworkStream stream = client.GetStream();

                    var reader = new Thread(() =>
                    {
                        try
                        {
                            byte[] buffer = new byte[64];
                            int read = stream.Read(buffer, 0, buffer.Length);
                            if (read > 0)
                            {
                                probeReceived.TrySetResult(true);
                            }
                        }
                        catch
                        {
                            // Соединение закрылось — для теста это нормально.
                        }
                    })
                    { IsBackground = true };
                    reader.Start();

                    byte[] payload = new byte[rate / 100 * 2];
                    int frames = round == 0 ? 80 : 40;
                    for (int i = 0; i < frames; i++)
                    {
                        for (int s = 0; s < payload.Length / 2; s++)
                        {
                            short sample = (short)(Math.Sin(2 * Math.PI * 440 * s / rate) * 2000);
                            BinaryPrimitives.WriteInt16LittleEndian(payload.AsSpan(s * 2), sample);
                        }

                        var packet = new AudioPacket
                        {
                            Sequence = (uint)Interlocked.Increment(ref sentPackets),
                            TimestampMicroseconds = (ulong)Environment.TickCount64 * 1000,
                            Payload = payload
                        };

                        byte[] datagram = PacketCodec.Encode(packet);
                        stream.Write(datagram, 0, datagram.Length);
                        Thread.Sleep(frameMs);
                    }

                    stream.Flush();
                }
            }
            catch (Exception ex)
            {
                serverError = ex;
                probeReceived.TrySetResult(false);
            }
        })
        { IsBackground = true };
        server.Start();

        int delivered = 0;
        using var receiver = new TcpAudioReceiver(new ConsoleLog());
        receiver.PacketReceived += (_, _) => Interlocked.Increment(ref delivered);
        receiver.Start(port, null);

        byte[] probePayload = Encoding.ASCII.GetBytes(ProtocolConstants.HandshakePayload);
        bool probeSent = false;
        DateTime probeDeadline = DateTime.UtcNow.AddSeconds(5);
        while (!probeSent && DateTime.UtcNow < probeDeadline)
        {
            probeSent = receiver.SendProbe(probePayload, new IPEndPoint(IPAddress.Loopback, port));
            if (!probeSent)
            {
                Thread.Sleep(50);
            }
        }

        bool probeSeen = probeReceived.Task.Wait(TimeSpan.FromSeconds(5));
        server.Join(TimeSpan.FromSeconds(10));
        Thread.Sleep(300);

        ReceiverStatistics stats = receiver.GetStatistics();
        int totalSent = Interlocked.CompareExchange(ref sentPackets, 0, 0);

        Console.WriteLine();
        Console.WriteLine($"Connections      : {connectionCount} (expected 2)");
        Console.WriteLine($"PING sent/seen   : {probeSent} / {probeSeen}");
        Console.WriteLine($"Packets received : {stats.PacketsReceived} (sent {totalSent})");
        Console.WriteLine($"Malformed dropped: {stats.MalformedPackets}");
        Console.WriteLine($"Frames delivered : {delivered}");

        bool pass = serverError is null
                    && connectionCount == 2
                    && probeSent
                    && probeSeen
                    && delivered >= totalSent * 0.9
                    && stats.MalformedPackets == 0;

        if (serverError is not null)
        {
            Console.WriteLine("Server error: " + serverError.Message);
        }

        Console.WriteLine();
        Console.WriteLine(pass ? "RESULT: PASS" : "RESULT: FAIL");
        return pass ? 0 : 1;
    }

    /// <summary>
    /// Проверяет рукопожатие как в Android-приложении: ПК-движок шлёт "START" на «телефон»,
    /// тот запоминает адрес и отправляет звук обратно на порт ПК.
    /// </summary>
    private static int RunHandshakeSelfTest(SenderOptions options)
    {
        const int rate = 48000;
        const int frameMs = 10;
        const double seconds = 1.5;

        int pcPort = options.Port == ProtocolConstants.DefaultPort ? 5077 : options.Port;
        int phonePort = pcPort < 65535 ? pcPort + 1 : pcPort - 1;

        Console.WriteLine("=== SiB Mic handshake self-test ===");
        Console.WriteLine($"PC listens on UDP {pcPort}, mock phone on {phonePort}, {rate} Hz, {frameMs} ms frames");

        using var phone = new UdpClient(new IPEndPoint(IPAddress.Loopback, phonePort));
        phone.Client.ReceiveTimeout = 5000;

        using var engine = new ReceiverEngine(new ConsoleLog());
        try
        {
            engine.Start(new ReceiverOptions
            {
                Port = pcPort,
                ExpectedSourceIp = "127.0.0.1",
                SampleRate = rate,
                BufferMilliseconds = 100,
                HandshakePort = phonePort
            });
        }
        catch (Exception ex)
        {
            Console.WriteLine("FAIL: cannot start engine: " + ex.Message);
            return 1;
        }

        var pcEndpoint = new IPEndPoint(IPAddress.Any, 0);
        byte[] probe;
        try
        {
            probe = phone.Receive(ref pcEndpoint);
        }
        catch (Exception ex)
        {
            Console.WriteLine("FAIL: PC did not send handshake: " + ex.Message);
            return 1;
        }

        string probeText = Encoding.ASCII.GetString(probe);
        Console.WriteLine($"Phone received \"{probeText}\" from {pcEndpoint}");

        int packets = SendTone(
            options with
            {
                Host = "127.0.0.1",
                Port = pcEndpoint.Port,
                Rate = rate,
                FrameMs = frameMs,
                Seconds = seconds,
                Amplitude = 0.05
            },
            CancellationToken.None,
            quiet: true,
            client: phone);

        Thread.Sleep(600);

        ReceiverSnapshot snapshot = engine.CurrentSnapshot;
        int expected = (int)(seconds * 1000 / frameMs);

        Console.WriteLine();
        Console.WriteLine($"Handshake payload : {probeText}");
        Console.WriteLine($"Reply endpoint    : {pcEndpoint.Port} (PC listen port {pcPort})");
        Console.WriteLine($"Packets received  : {snapshot.PacketsReceived} (sent {packets}, expected ~{expected})");
        Console.WriteLine($"Frames delivered  : {snapshot.DeliveredFrames}");
        Console.WriteLine($"Lost / duplicate  : {snapshot.LostPackets} / {snapshot.DuplicatePackets}");

        bool pass = probeText == ProtocolConstants.HandshakePayload
                    && pcEndpoint.Port == pcPort
                    && snapshot.PacketsReceived >= expected * 0.8
                    && snapshot.DeliveredFrames > 0;

        Console.WriteLine();
        Console.WriteLine(pass ? "RESULT: PASS" : "RESULT: FAIL");
        return pass ? 0 : 1;
    }

    /// <summary>Отправляет синусоиду в реальном времени. Возвращает число отправленных пакетов.</summary>
    private static int SendTone(SenderOptions options, CancellationToken token, bool quiet = false, UdpClient? client = null)
    {
        IPAddress address = IPAddress.Parse(options.Host);
        var endpoint = new IPEndPoint(address, options.Port);
        bool ownsClient = client is null;
        client ??= new UdpClient(address.AddressFamily);
        try
        {
            int frameSamples = Math.Max(1, options.Rate * options.FrameMs / 1000);
            long maxSamples = options.Seconds <= 0 ? long.MaxValue : (long)(options.Seconds * options.Rate);
            long samplesSent = 0;
            uint sequence = 1;
            int packets = 0;
            double phase = 0;
            var stopwatch = Stopwatch.StartNew();
            long lastReport = 0;

            while (samplesSent < maxSamples && !token.IsCancellationRequested)
            {
                long target = (long)(stopwatch.Elapsed.TotalSeconds * options.Rate);
                if (target <= samplesSent)
                {
                    Thread.Sleep(1);
                    continue;
                }

                int count = (int)Math.Min(frameSamples, maxSamples - samplesSent);
                count &= ~1;
                if (count <= 0)
                {
                    break;
                }

                byte[] payload = BuildSineFrame(count, options.Rate, options.Frequency, options.Amplitude, ref phase);
                var packet = new AudioPacket
                {
                    Sequence = sequence++,
                    TimestampMicroseconds = (ulong)(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() * 1000),
                    Payload = payload
                };

                byte[] datagram = PacketCodec.Encode(packet);
                client.Send(datagram, datagram.Length, endpoint);

                samplesSent += count;
                packets++;

                long now = stopwatch.ElapsedMilliseconds;
                if (!quiet && now - lastReport >= 1000)
                {
                    lastReport = now;
                    Console.WriteLine(
                        $"sent {packets} packets ({samplesSent / (double)options.Rate:0.0} s), " +
                        $"seq={sequence - 1}, bytes={datagram.Length}");
                }
            }

            if (!quiet)
            {
                Console.WriteLine($"Done: {packets} packets in {stopwatch.Elapsed.TotalSeconds:0.0} s.");
            }

            return packets;
        }
        catch (SocketException ex)
        {
            Console.Error.WriteLine($"UDP send failed: {ex.SocketErrorCode} ({ex.Message})");
            return 0;
        }
        finally
        {
            if (ownsClient)
            {
                client.Dispose();
            }
        }
    }

    private static byte[] BuildSineFrame(int sampleCount, int sampleRate, double frequency, double amplitude, ref double phase)
    {
        var payload = new byte[sampleCount * 2];
        double step = 2 * Math.PI * frequency / sampleRate;
        double gain = Math.Clamp(amplitude, 0, 0.95) * short.MaxValue;

        for (int i = 0; i < sampleCount; i++)
        {
            short sample = (short)(Math.Sin(phase) * gain);
            payload[i * 2] = (byte)(sample & 0xFF);
            payload[i * 2 + 1] = (byte)((sample >> 8) & 0xFF);

            phase += step;
            if (phase >= 2 * Math.PI)
            {
                phase -= 2 * Math.PI;
            }
        }

        return payload;
    }

    private static SenderOptions ParseOptions(string[] args)
    {
        string host = "127.0.0.1";
        int port = ProtocolConstants.DefaultPort;
        int rate = ProtocolConstants.StandardSampleRate;
        double frequency = 440;
        double seconds = 30;
        int frameMs = ProtocolConstants.RecommendedFrameMilliseconds;
        double amplitude = 0.2;

        for (int i = 0; i < args.Length; i++)
        {
            string key = args[i].ToLowerInvariant();
            string? Next() => i + 1 < args.Length ? args[++i] : null;

            switch (key)
            {
                case "--host":
                    host = Next() ?? host;
                    break;
                case "--port":
                    port = int.TryParse(Next(), out int p) ? p : port;
                    break;
                case "--rate":
                    rate = int.TryParse(Next(), out int r) ? r : rate;
                    break;
                case "--freq":
                    frequency = double.TryParse(Next(), out double f) ? f : frequency;
                    break;
                case "--seconds":
                    seconds = double.TryParse(Next(), out double s) ? s : seconds;
                    break;
                case "--frame-ms":
                    frameMs = int.TryParse(Next(), out int fm) ? fm : frameMs;
                    break;
                case "--amplitude":
                    amplitude = double.TryParse(Next(), out double a) ? a : amplitude;
                    break;
            }
        }

        if (rate is not (16000 or 44100 or 48000))
        {
            throw new ArgumentException("--rate must be 16000, 44100 or 48000.");
        }

        if (port is < 1 or > 65535)
        {
            throw new ArgumentException("--port must be 1..65535.");
        }

        frameMs = Math.Clamp(frameMs, 5, 60);
        if (rate * frameMs / 1000 * 2 + ProtocolConstants.HeaderSize > 1400)
        {
            throw new ArgumentException("Frame too large for one UDP datagram; reduce --frame-ms.");
        }

        return new SenderOptions(host, port, rate, frequency, seconds, frameMs, amplitude);
    }

    private static void PrintHelp(SenderOptions options)
    {
        Console.WriteLine("SiB Mic test sender (PCM16 mono over UDP)");
        Console.WriteLine($"Target {options.Host}:{options.Port}, {options.Rate} Hz, {options.FrameMs} ms, " +
                          $"{options.Frequency} Hz, {options.Seconds:0.#} s, amp {options.Amplitude:0.00}");
        Console.WriteLine("Press Ctrl+C to stop.");
        Console.WriteLine();
    }

    private sealed class ConsoleLog : ILogSink
    {
        public void Write(LogLevel level, string message)
        {
            if (level >= LogLevel.Warning)
            {
                Console.WriteLine($"[{level}] {message}");
            }
        }
    }

    private sealed record SenderOptions(
        string Host,
        int Port,
        int Rate,
        double Frequency,
        double Seconds,
        int FrameMs,
        double Amplitude);
}
