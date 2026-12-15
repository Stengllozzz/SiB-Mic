namespace SiBMic.Core.Audio;

/// <summary>Потокобезопасный измеритель пикового уровня PCM 16-bit.</summary>
public sealed class AudioLevelMeter
{
    private readonly object _gate = new();
    private float _peak;

    public void Process(ReadOnlySpan<byte> pcm16)
    {
        float peak = 0f;

        for (int i = 0; i + 1 < pcm16.Length; i += 2)
        {
            short sample = (short)(pcm16[i] | (pcm16[i + 1] << 8));
            // Приводим к int: Math.Abs(short.MinValue) переполняется и бросает исключение
            // ровно на пике 0 дБ. int.MinValue здесь невозможен, диапазон short.
            float value = Math.Abs((int)sample) / 32768f;
            if (value > peak)
            {
                peak = value;
            }
        }

        if (peak <= 0f)
        {
            return;
        }

        lock (_gate)
        {
            if (peak > _peak)
            {
                _peak = peak;
            }
        }
    }

    /// <summary>Возвращает пик с прошлого вызова и сбрасывает его.</summary>
    public float ReadPeak()
    {
        lock (_gate)
        {
            float value = _peak;
            _peak = 0f;
            return value;
        }
    }
}
