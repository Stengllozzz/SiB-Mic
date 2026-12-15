using SiBMic.Core.Audio;

namespace SiBMic.Core.Tests;

public class AudioLevelMeterTests
{
    [Fact]
    public void Process_HandlesMinusFullScaleWithoutOverflow()
    {
        // -32768 (0x8000) — минимальное значение short, исторически вызывало OverflowException.
        byte[] pcm = { 0x00, 0x80, 0x00, 0x00, 0x00, 0x00 };
        var meter = new AudioLevelMeter();

        meter.Process(pcm);

        Assert.Equal(1f, meter.ReadPeak());
    }

    [Fact]
    public void Process_ReturnsSilenceForZeroSamples()
    {
        byte[] pcm = new byte[8];
        var meter = new AudioLevelMeter();

        meter.Process(pcm);

        Assert.Equal(0f, meter.ReadPeak());
    }

    [Fact]
    public void ReadPeak_ResetsAfterRead()
    {
        byte[] pcm = { 0x00, 0x40 }; // 16384 = половина шкалы
        var meter = new AudioLevelMeter();

        meter.Process(pcm);
        float first = meter.ReadPeak();
        float second = meter.ReadPeak();

        Assert.Equal(0.5f, first);
        Assert.Equal(0f, second);
    }
}
