using System.Net;
using SiBMic.Core.Protocol;

namespace SiBMic.Core.Networking;

/// <summary>
/// Общий интерфейс приёмника аудио.
/// UDP используется для Wi-Fi, TCP — для USB-режима через adb forward.
/// </summary>
public interface IAudioReceiver : IDisposable
{
    event Action<AudioPacket, IPEndPoint>? PacketReceived;

    bool IsRunning { get; }

    int Port { get; }

    void Start(int port, string? expectedSourceIp);

    void Stop();

    ReceiverStatistics GetStatistics();

    /// <summary>Отправить PING/рукопожатие конкретному адресату.</summary>
    bool SendProbe(ReadOnlySpan<byte> payload, IPEndPoint target);

    /// <summary>Широковещательный PING (только UDP; в TCP-режиме не используется).</summary>
    bool SendProbeBroadcast(ReadOnlySpan<byte> payload, int port);
}
