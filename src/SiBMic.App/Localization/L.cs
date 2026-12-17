using System.Globalization;
using System.Resources;
using CoreL = SiBMic.Core.Localization.L;

namespace SiBMic.App.Localization;

/// <summary>
/// Локализация интерфейса Windows-приложения: английский — нейтральный ресурс,
/// русский — сателлит Strings.ru.resx. Язык хранится в AppSettings.Language.
/// </summary>
public static class L
{
    private static readonly ResourceManager Resources = new(
        "SiBMic.App.Localization.Strings",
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

        // Core формирует статусы и журнал на том же языке.
        CoreL.SetLanguage(_language);
    }

    public static string Get(string key) =>
        Resources.GetString(key, GetCulture(_language)) ?? key;

    /// <summary>
    /// В режиме InvariantGlobalization культуры недоступны — используем английский
    /// нейтральный ресурс, чтобы приложение и самотесты не падали.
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

    /// <summary>Обновляет тексты дочерних контролов, у которых Tag содержит ключ ресурса.</summary>
    public static void Apply(Control root)
    {
        if (root.Tag is string rootKey)
        {
            root.Text = Get(rootKey);
        }

        foreach (Control child in root.Controls)
        {
            if (child.Tag is string key)
            {
                child.Text = Get(key);
            }

            if (child is ToolStrip strip)
            {
                ApplyMenu(strip);
            }

            Apply(child);
        }
    }

    /// <summary>Обновляет пункты меню, у которых Tag содержит ключ ресурса.</summary>
    public static void ApplyMenu(ToolStrip menu)
    {
        foreach (ToolStripItem item in menu.Items)
        {
            if (item.Tag is string key)
            {
                item.Text = Get(key);
            }

            if (item is ToolStripDropDownItem dropDown)
            {
                ApplyMenu(dropDown.DropDown);
            }
        }
    }
}
