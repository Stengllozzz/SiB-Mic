using SiBMic.Core.Audio;

namespace SiBMic.Core.Tests;

public class JitterBufferTests
{
    private static readonly byte[] Frame10Ms = new byte[960]; // 48 кГц, mono, 16 бит = 10 мс

    [Fact]
    public void DeliversContiguousPacketsInOrder()
    {
        long now = 1000;
        var delivered = new List<uint>();
        using var buffer = CreateBuffer(delivered, () => now, prebufferMs: 0);

        buffer.Add(1, Tag(1));
        buffer.Add(2, Tag(2));
        buffer.Add(3, Tag(3));
        buffer.Pump();

        Assert.Equal(new uint[] { 1, 2, 3 }, delivered.Select(FirstSample));
        Assert.Equal(3, buffer.GetStatistics().Delivered);
        Assert.Equal(0, buffer.GetStatistics().Lost);
    }

    [Fact]
    public void ReordersPacketsInsideHoldWindow()
    {
        long now = 1000;
        var delivered = new List<uint>();
        using var buffer = CreateBuffer(delivered, () => now, prebufferMs: 0);

        buffer.Add(1, Tag(1));
        buffer.Pump();
        buffer.Add(3, Tag(3));
        buffer.Pump();
        Assert.Single(delivered); // 3 ещё ждёт 2

        buffer.Add(2, Tag(2));
        buffer.Pump();

        Assert.Equal(new uint[] { 1, 2, 3 }, delivered.Select(FirstSample));
        Assert.Equal(0, buffer.GetStatistics().Lost);
    }

    [Fact]
    public void SkipsGapAfterHoldTimeout_AndCountsLoss()
    {
        long now = 1000;
        var delivered = new List<uint>();
        using var buffer = CreateBuffer(delivered, () => now, prebufferMs: 0, holdMs: 50);

        buffer.Add(1, Tag(1));
        buffer.Add(3, Tag(3));
        buffer.Pump();
        Assert.Single(delivered);

        now += 60;
        buffer.Pump();

        Assert.Equal(new uint[] { 1, 3 }, delivered.Select(FirstSample));
        Assert.Equal(1, buffer.GetStatistics().Lost);
    }

    [Fact]
    public void DropsDuplicates()
    {
        long now = 1000;
        var delivered = new List<uint>();
        using var buffer = CreateBuffer(delivered, () => now, prebufferMs: 0);

        buffer.Add(1, Tag(1));
        buffer.Pump();
        buffer.Add(1, Tag(1));
        buffer.Pump();

        Assert.Single(delivered);
        Assert.Equal(1, buffer.GetStatistics().Duplicate);
    }

    [Fact]
    public void DropsLatePacket()
    {
        long now = 1000;
        var delivered = new List<uint>();
        using var buffer = CreateBuffer(delivered, () => now, prebufferMs: 0);

        buffer.Add(1, Tag(1));
        buffer.Add(2, Tag(2));
        buffer.Pump();
        buffer.Add(2, Tag(2)); // опоздал/дубль

        Assert.Equal(2, buffer.GetStatistics().Delivered);
        Assert.True(buffer.GetStatistics().Late + buffer.GetStatistics().Duplicate >= 1);
    }

    [Fact]
    public void WaitsForPrebufferBeforeStarting()
    {
        long now = 1000;
        var delivered = new List<uint>();
        using var buffer = CreateBuffer(delivered, () => now, prebufferMs: 20);

        buffer.Add(1, Tag(1));
        buffer.Pump();
        Assert.Empty(delivered); // накоплено только 10 мс из 20

        buffer.Add(2, Tag(2));
        buffer.Pump();
        Assert.Equal(new uint[] { 1, 2 }, delivered.Select(FirstSample));
    }

    [Fact]
    public void HandlesSequenceWrapAround()
    {
        long now = 1000;
        var delivered = new List<uint>();
        using var buffer = CreateBuffer(delivered, () => now, prebufferMs: 0);

        buffer.Add(uint.MaxValue - 1, Tag(1));
        buffer.Pump();
        buffer.Add(uint.MaxValue, Tag(2));
        buffer.Add(0, Tag(3));
        buffer.Add(1, Tag(4));
        buffer.Pump();

        Assert.Equal(new uint[] { 1, 2, 3, 4 }, delivered.ToArray());
        Assert.Equal(0, buffer.GetStatistics().Lost);
    }

    [Fact]
    public void ResyncsWhenSenderRestartsSequence()
    {
        long now = 1000;
        var delivered = new List<uint>();
        using var buffer = CreateBuffer(delivered, () => now, prebufferMs: 0);

        for (uint seq = 100; seq <= 103; seq++)
        {
            buffer.Add(seq, Tag(seq));
        }
        buffer.Pump();
        Assert.Equal(new uint[] { 100, 101, 102, 103 }, delivered.Select(FirstSample));

        for (uint seq = 1; seq <= 100; seq++)
        {
            buffer.Add(seq, Tag(seq));
        }

        buffer.Pump();

        Assert.Equal(100u, delivered[^1]);
        Assert.Equal(5, buffer.GetStatistics().Delivered);
    }

    private static JitterBuffer CreateBuffer(
        List<uint> delivered,
        Func<long> clock,
        int prebufferMs,
        int holdMs = 50)
    {
        return new JitterBuffer(
            payload => delivered.Add(BitConverter.ToUInt32(payload, 0)),
            new JitterBufferOptions
            {
                AutoPump = false,
                PrebufferMilliseconds = prebufferMs,
                HoldMilliseconds = holdMs,
                BytesPerSecond = 96000
            },
            clockMilliseconds: clock);
    }

    private static byte[] Tag(uint sequence)
    {
        var payload = (byte[])Frame10Ms.Clone();
        BitConverter.GetBytes(sequence).CopyTo(payload, 0);
        return payload;
    }

    private static uint FirstSample(uint _) => _;
}
