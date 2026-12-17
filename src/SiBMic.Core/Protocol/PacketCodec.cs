using System.Buffers.Binary;
using SiBMic.Core.Localization;

namespace SiBMic.Core.Protocol;

public enum PacketDecodeError
{
    None = 0,
    TooShort,
    BadMagic,
    UnsupportedVersion,
    InvalidLength,
    PayloadTooLarge,
    EmptyPayload,
    OddPayloadLength
}

/// <summary>
/// Кодирование и разбор UDP-пакетов SiB-Mic.
///
/// Layout (little-endian):
///   0  .. 3   magic "SIBM"
///   4         version (1)
///   5  .. 8   sequence (uint32)
///   9  .. 16  timestamp, микросекунды (uint64)
///   17 .. 18  длина PCM-данных (uint16)
///   19 ..     PCM 16-bit mono
/// </summary>
public static class PacketCodec
{
    public static byte[] Encode(AudioPacket packet)
    {
        ArgumentNullException.ThrowIfNull(packet);
        ValidatePayload(packet.Payload);

        var buffer = new byte[ProtocolConstants.HeaderSize + packet.Payload.Length];
        Encode(packet, buffer);
        return buffer;
    }

    /// <summary>Пишет пакет в буфер и возвращает длину записанных байт.</summary>
    public static int Encode(AudioPacket packet, Span<byte> destination)
    {
        ArgumentNullException.ThrowIfNull(packet);
        ValidatePayload(packet.Payload);

        int total = ProtocolConstants.HeaderSize + packet.Payload.Length;
        if (destination.Length < total)
        {
            throw new ArgumentException(L.Format("Protocol.BufferTooSmall", total), nameof(destination));
        }

        BinaryPrimitives.WriteUInt32LittleEndian(destination, ProtocolConstants.Magic);
        destination[4] = ProtocolConstants.Version;
        BinaryPrimitives.WriteUInt32LittleEndian(destination[5..], packet.Sequence);
        BinaryPrimitives.WriteUInt64LittleEndian(destination[9..], packet.TimestampMicroseconds);
        BinaryPrimitives.WriteUInt16LittleEndian(destination[17..], (ushort)packet.Payload.Length);
        packet.Payload.CopyTo(destination[ProtocolConstants.HeaderSize..]);

        return total;
    }

    public static bool TryDecode(
        ReadOnlySpan<byte> datagram,
        out AudioPacket? packet,
        out PacketDecodeError error)
    {
        packet = null;

        if (datagram.Length < ProtocolConstants.HeaderSize)
        {
            error = PacketDecodeError.TooShort;
            return false;
        }

        if (BinaryPrimitives.ReadUInt32LittleEndian(datagram) != ProtocolConstants.Magic)
        {
            error = PacketDecodeError.BadMagic;
            return false;
        }

        if (datagram[4] != ProtocolConstants.Version)
        {
            error = PacketDecodeError.UnsupportedVersion;
            return false;
        }

        int payloadLength = BinaryPrimitives.ReadUInt16LittleEndian(datagram[17..]);
        if (payloadLength != datagram.Length - ProtocolConstants.HeaderSize)
        {
            error = PacketDecodeError.InvalidLength;
            return false;
        }

        if (payloadLength == 0)
        {
            error = PacketDecodeError.EmptyPayload;
            return false;
        }

        if (payloadLength > ProtocolConstants.MaxPayloadBytes)
        {
            error = PacketDecodeError.PayloadTooLarge;
            return false;
        }

        if ((payloadLength & 1) != 0)
        {
            error = PacketDecodeError.OddPayloadLength;
            return false;
        }

        packet = new AudioPacket
        {
            Sequence = BinaryPrimitives.ReadUInt32LittleEndian(datagram[5..]),
            TimestampMicroseconds = BinaryPrimitives.ReadUInt64LittleEndian(datagram[9..]),
            Payload = datagram[ProtocolConstants.HeaderSize..].ToArray()
        };

        error = PacketDecodeError.None;
        return true;
    }

    public static string DescribeError(PacketDecodeError error) => error switch
    {
        PacketDecodeError.TooShort => L.Get("Protocol.Describe.TooShort"),
        PacketDecodeError.BadMagic => L.Get("Protocol.Describe.BadMagic"),
        PacketDecodeError.UnsupportedVersion => L.Get("Protocol.Describe.UnsupportedVersion"),
        PacketDecodeError.InvalidLength => L.Get("Protocol.Describe.InvalidLength"),
        PacketDecodeError.PayloadTooLarge => L.Get("Protocol.Describe.PayloadTooLarge"),
        PacketDecodeError.EmptyPayload => L.Get("Protocol.Describe.EmptyPayload"),
        PacketDecodeError.OddPayloadLength => L.Get("Protocol.Describe.OddPayloadLength"),
        _ => L.Get("Protocol.Describe.Unknown")
    };

    private static void ValidatePayload(byte[] payload)
    {
        ArgumentNullException.ThrowIfNull(payload);

        if (payload.Length == 0)
        {
            throw new ArgumentException(L.Get("Protocol.PayloadEmpty"), nameof(payload));
        }

        if (payload.Length > ProtocolConstants.MaxPayloadBytes)
        {
            throw new ArgumentException(
                L.Format("Protocol.PayloadTooLarge", ProtocolConstants.MaxPayloadBytes), nameof(payload));
        }

        if ((payload.Length & 1) != 0)
        {
            throw new ArgumentException(L.Get("Protocol.PayloadOdd"), nameof(payload));
        }
    }
}
