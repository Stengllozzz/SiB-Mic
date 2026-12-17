using SiBMic.Core.Protocol;

namespace SiBMic.Core.Settings;

public enum TransportKind
{
    WiFi,
    Usb
}

/// <summary>Настройки, которые сохраняются в %APPDATA%\SiBMic\settings.json.</summary>
public sealed class AppSettings
{
    public string PhoneIp { get; set; } = string.Empty;

    /// <summary>Автопоиск телефона широковещательным рукопожатием (IP вводить не нужно).</summary>
    public bool AutoDiscover { get; set; } = true;

    public TransportKind Transport { get; set; } = TransportKind.WiFi;

    /// <summary>Язык интерфейса: "ru" или "en". null — ещё не выбран, берём язык системы.</summary>
    public string? Language { get; set; }

    public int Port { get; set; } = ProtocolConstants.DefaultPort;

    public int SampleRate { get; set; } = ProtocolConstants.StandardSampleRate;

    public int BufferMilliseconds { get; set; } = 120;

    /// <summary>MMDevice ID устройства воспроизведения (для VB-CABLE это "CABLE Input").</summary>
    public string? OutputDeviceId { get; set; }

    public string? OutputDeviceName { get; set; }

    public void Sanitize()
    {
        PhoneIp = (PhoneIp ?? string.Empty).Trim();

        if (!Enum.IsDefined(Transport))
        {
            Transport = TransportKind.WiFi;
        }

        Language = Language?.Trim().ToLowerInvariant() switch
        {
            "ru" => "ru",
            "en" => "en",
            _ => null
        };

        if (Port is < 1024 or > 65535)
        {
            Port = ProtocolConstants.DefaultPort;
        }

        if (SampleRate is not (16000 or 44100 or 48000))
        {
            SampleRate = ProtocolConstants.StandardSampleRate;
        }

        BufferMilliseconds = Math.Clamp(BufferMilliseconds, 20, 1000);
    }

    public AppSettings Clone() => (AppSettings)MemberwiseClone();
}
