using SiBMic.Core.Protocol;

namespace SiBMic.Core.Tests;

public class PacketCodecTests
{
    [Fact]
    public void Encode_ThenDecode_RoundTrips()
    {
        var payload = new byte[] { 1, 2, 3, 4, 5, 6 };
        var original = new AudioPacket
        {
            Sequence = 42,
            TimestampMicroseconds = 1234567890123,
            Payload = payload
        };

        byte[] datagram = PacketCodec.Encode(original);

        Assert.True(PacketCodec.TryDecode(datagram, out var decoded, out var error));
        Assert.Equal(PacketDecodeError.None, error);
        Assert.NotNull(decoded);
        Assert.Equal(42u, decoded!.Sequence);
        Assert.Equal(1234567890123ul, decoded.TimestampMicroseconds);
        Assert.Equal(payload, decoded.Payload);
        Assert.Equal(datagram.Length, ProtocolConstants.HeaderSize + payload.Length);
    }

    [Fact]
    public void Decode_RejectsForeignMagic()
    {
        byte[] datagram = PacketCodec.Encode(NewPacket(1));
        datagram[0] = 0x00;

        Assert.False(PacketCodec.TryDecode(datagram, out var decoded, out var error));
        Assert.Null(decoded);
        Assert.Equal(PacketDecodeError.BadMagic, error);
    }

    [Fact]
    public void Decode_RejectsShortDatagram()
    {
        Assert.False(PacketCodec.TryDecode(new byte[5], out _, out var error));
        Assert.Equal(PacketDecodeError.TooShort, error);
    }

    [Fact]
    public void Decode_RejectsUnsupportedVersion()
    {
        byte[] datagram = PacketCodec.Encode(NewPacket(7));
        datagram[4] = 99;

        Assert.False(PacketCodec.TryDecode(datagram, out _, out var error));
        Assert.Equal(PacketDecodeError.UnsupportedVersion, error);
    }

    [Fact]
    public void Decode_RejectsLengthMismatch()
    {
        byte[] datagram = PacketCodec.Encode(NewPacket(8));
        Array.Resize(ref datagram, datagram.Length - 2);

        Assert.False(PacketCodec.TryDecode(datagram, out _, out var error));
        Assert.Equal(PacketDecodeError.InvalidLength, error);
    }

    [Fact]
    public void Encode_RejectsOddPayload()
    {
        var packet = new AudioPacket
        {
            Sequence = 1,
            TimestampMicroseconds = 0,
            Payload = new byte[] { 1, 2, 3 }
        };

        Assert.Throws<ArgumentException>(() => PacketCodec.Encode(packet));
    }

    [Fact]
    public void Encode_RejectsEmptyPayload()
    {
        var packet = new AudioPacket
        {
            Sequence = 1,
            TimestampMicroseconds = 0,
            Payload = Array.Empty<byte>()
        };

        Assert.Throws<ArgumentException>(() => PacketCodec.Encode(packet));
    }

    private static AudioPacket NewPacket(uint sequence) => new()
    {
        Sequence = sequence,
        TimestampMicroseconds = 1000,
        Payload = new byte[960]
    };
}
