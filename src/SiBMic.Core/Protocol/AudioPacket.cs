namespace SiBMic.Core.Protocol;

/// <summary>Один аудиопакет: PCM 16-bit mono little-endian в Payload.</summary>
public sealed class AudioPacket
{
    public required uint Sequence { get; init; }

    /// <summary>Метка времени отправителя в микросекундах (Unix epoch или монотонное время — для статистики).</summary>
    public required ulong TimestampMicroseconds { get; init; }

    public required byte[] Payload { get; init; }

    public int PayloadLength => Payload.Length;

    /// <summary>Длительность звука в пакете для заданной частоты дискретизации.</summary>
    public TimeSpan GetDuration(int sampleRate) =>
        TimeSpan.FromSeconds(Payload.Length / 2.0 / sampleRate);
}
