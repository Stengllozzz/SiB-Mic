using System.Text.Json;
using System.Text.Json.Serialization;
using SiBMic.Core.Logging;

namespace SiBMic.Core.Settings;

/// <summary>Чтение/запись JSON-конфигурации с атомарной заменой файла.</summary>
public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public SettingsStore(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        FilePath = filePath;
    }

    public string FilePath { get; }

    public static SettingsStore CreateDefault()
    {
        string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        return new SettingsStore(Path.Combine(appData, "SiBMic", "settings.json"));
    }

    public AppSettings Load(ILogSink? log = null)
    {
        try
        {
            if (!File.Exists(FilePath))
            {
                return new AppSettings();
            }

            string json = File.ReadAllText(FilePath);
            var settings = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
            settings.Sanitize();
            return settings;
        }
        catch (Exception ex)
        {
            log.Warn($"Не удалось прочитать настройки ({FilePath}): {ex.Message}. Используются значения по умолчанию.");
            return new AppSettings();
        }
    }

    public bool Save(AppSettings settings, ILogSink? log = null)
    {
        ArgumentNullException.ThrowIfNull(settings);

        try
        {
            string? directory = Path.GetDirectoryName(FilePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            string json = JsonSerializer.Serialize(settings, JsonOptions);
            string tempPath = FilePath + ".tmp";
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, FilePath, overwrite: true);
            return true;
        }
        catch (Exception ex)
        {
            log.Warn($"Не удалось сохранить настройки: {ex.Message}");
            return false;
        }
    }
}
