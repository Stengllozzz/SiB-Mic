using System.Globalization;
using System.Resources;

namespace SiBMic.Core.Localization;

/// <summary>
/// Локализация сообщений ядра: английский — нейтральный ресурс,
/// русский — сателлит Strings.ru.resx. Интерфейс приложения синхронизирует язык через L.SetLanguage.
/// </summary>
public static class L
{
    private static readonly ResourceManager Resources = new(
        "SiBMic.Core.Localization.Strings",
        typeof(L).Assembly);

    private static string _language = DetectSystemLanguage();

    public static string Language => _language;

    public static string DetectSystemLanguage() =>
        CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("ru", StringComparison.OrdinalIgnoreCase)
            ? "ru"
            : "en";

    public static string NormalizeLanguage(string? language) =>
        string.Equals(language, "ru", StringComparison.OrdinalIgnoreCase) ? "ru" : "en";

    public static void SetLanguage(string? language)
    {
        _language = NormalizeLanguage(language);

        CultureInfo culture = GetCulture(_language);
        CultureInfo.CurrentCulture = culture;
        CultureInfo.CurrentUICulture = culture;
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
    }

    public static string Get(string key) =>
        Resources.GetString(key, GetCulture(_language)) ?? key;

    /// <summary>
    /// В режиме InvariantGlobalization (например, в самотестах) культуры недоступны.
    /// Тогда безопасно откатываемся к инвариантной культуре и английским строкам.
    /// </summary>
    private static CultureInfo GetCulture(string language)
    {
        try
        {
            return CultureInfo.GetCultureInfo(language);
        }
        catch (Exception)
        {
            return CultureInfo.InvariantCulture;
        }
    }

    public static string Format(string key, params object?[] args) =>
        string.Format(CultureInfo.CurrentCulture, Get(key), args);
}
