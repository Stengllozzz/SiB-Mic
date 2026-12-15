using Microsoft.Win32;

namespace SiBMic.App;

/// <summary>
/// Автозапуск при входе в Windows через ветку реестра HKCU\...\Run.
/// Для single-file сборки используется Environment.ProcessPath (реальный путь к EXE).
/// </summary>
internal static class AutoStart
{
    private const string ValueName = "SiB-Mic";
    private const string LegacyValueName = "SiBMic";
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";

    private static string ExecutablePath =>
        Environment.ProcessPath ?? Application.ExecutablePath;

    public static bool IsEnabled()
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunKeyPath);
            return (key?.GetValue(ValueName) is string value && value.Length > 0) ||
                   (key?.GetValue(LegacyValueName) is string legacy && legacy.Length > 0);
        }
        catch
        {
            return false;
        }
    }

    public static bool SetEnabled(bool enabled)
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);
            if (key is null)
            {
                return false;
            }

            // Старое имя значения (без дефиса) могло остаться от ранних версий.
            key.DeleteValue(LegacyValueName, throwOnMissingValue: false);

            if (enabled)
            {
                key.SetValue(ValueName, "\"" + ExecutablePath + "\"");
            }
            else
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
            }

            return true;
        }
        catch
        {
            return false;
        }
    }
}
