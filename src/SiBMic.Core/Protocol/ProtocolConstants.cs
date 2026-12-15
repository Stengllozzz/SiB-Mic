namespace SiBMic.Core.Protocol;

/// <summary>
/// Константы протокола SiB-Mic. Все многобайтовые поля передаются little-endian.
/// </summary>
public static class ProtocolConstants
{
    /// <summary>Заголовок: magic(4) + version(1) + sequence(4) + timestampUs(8) + payloadLength(2).</summary>
    public const int HeaderSize = 19;

    /// <summary>Байты "SIBM" (0x53 0x49 0x42 0x4D), прочитанные как uint little-endian.</summary>
    public const uint Magic = 0x4D424953;

    public const byte Version = 1;

    public const int DefaultPort = 5000;

    /// <summary>Защитный лимит: 8 КБ PCM — это ~85 мс при 48 кГц mono 16 бит.</summary>
    public const int MaxPayloadBytes = 8192;

    /// <summary>Рекомендуемый размер кадра для отправителя (не попадает под фрагментацию IP).</summary>
    public const int RecommendedFrameMilliseconds = 10;

    public const int StandardSampleRate = 48000;

    /// <summary>
    /// Служебный пакет рукопожатия: ПК отправляет его на телефон, телефон запоминает
    /// адрес отправителя и начинает передачу звука. Содержимое для телефона не важно.
    /// </summary>
    public const string HandshakePayload = "START";
}
