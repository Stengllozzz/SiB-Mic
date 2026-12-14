using System.Diagnostics;
using System.Text;
using SiBMic.Core.Logging;

namespace SiBMic.Core.Networking;

/// <summary>
/// Работа с adb.exe для USB-режима.
///
/// Порядок поиска:
///   1. &lt;папка программы&gt;\platform-tools\adb.exe
///   2. &lt;папка программы&gt;\adb.exe
///   3. adb.exe из PATH.
///
/// Все команды выполняются с таймаутом 5 секунд. Зависший процесс убивается.
/// </summary>
public sealed class AdbManager
{
    private const int CommandTimeoutMs = 5000;

    private readonly ILogSink _log;
    private string? _adbPath;

    public AdbManager(ILogSink log)
    {
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    /// <summary>Серийный номер выбранного телефона (для adb -s).</summary>
    public string? Serial { get; set; }

    /// <summary>Путь к adb.exe или null, если не найден.</summary>
    public string? FindAdb()
    {
        if (!string.IsNullOrWhiteSpace(_adbPath) && File.Exists(_adbPath))
        {
            return _adbPath;
        }

        string baseDir = AppContext.BaseDirectory;

        var candidates = new[]
        {
            Path.Combine(baseDir, "platform-tools", "adb.exe"),
            Path.Combine(baseDir, "adb.exe")
        };

        foreach (string candidate in candidates)
        {
            if (File.Exists(candidate))
            {
                _adbPath = candidate;
                _log.Info($"ADB: найден {candidate}.");
                return candidate;
            }
        }

        string? pathVariable = Environment.GetEnvironmentVariable("PATH");
        if (!string.IsNullOrWhiteSpace(pathVariable))
        {
            foreach (string rawDir in pathVariable.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                try
                {
                    string candidate = Path.Combine(rawDir.Trim(), "adb.exe");
                    if (File.Exists(candidate))
                    {
                        _adbPath = candidate;
                        _log.Info($"ADB: найден в PATH: {candidate}.");
                        return candidate;
                    }
                }
                catch
                {
                    // Некорректный элемент PATH — пропускаем.
                }
            }
        }

        _log.Warn("ADB не найден. Положите platform-tools\\adb.exe рядом с программой.");
        return null;
    }

    public bool StartServer()
    {
        _adbPath ??= FindAdb();
        bool ok = Run("start-server", out _, out string error);
        if (ok)
        {
            _log.Info("ADB: сервер запущен.");
        }
        else
        {
            _log.Warn("ADB: не удалось запустить сервер. " + error.Trim());
        }

        return ok;
    }

    /// <summary>Серийные номера устройств в состоянии device.</summary>
    public List<string> ListDevices()
    {
        return ListDeviceStates()
            .Where(device => string.Equals(device.State, "device", StringComparison.OrdinalIgnoreCase))
            .Select(device => device.Serial)
            .ToList();
    }

    /// <summary>Все подключённые устройства и их состояния (device, unauthorized, offline).</summary>
    public List<AdbDevice> ListDeviceStates()
    {
        _adbPath ??= FindAdb();
        var result = new List<AdbDevice>();

        if (!Run("devices", out string output, out string error))
        {
            _log.Warn("ADB devices: " + error.Trim());
            return result;
        }

        foreach (string rawLine in output.Split('\n'))
        {
            string line = rawLine.Trim();
            if (line.Length == 0 ||
                line.StartsWith("List of devices", StringComparison.OrdinalIgnoreCase) ||
                line.StartsWith('*'))
            {
                continue;
            }

            string[] parts = line.Split(new[] { '\t', ' ' }, 2, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2)
            {
                result.Add(new AdbDevice(parts[0], parts[1].Trim()));
            }
        }

        _log.Info(result.Count == 0
            ? "ADB: устройств не найдено."
            : "ADB: " + string.Join(", ", result.Select(d => $"{d.Serial} [{d.State}]")));

        return result;
    }

    /// <summary>Создаёт проброс tcp:порт на ПК → tcp:порт на телефоне.</summary>
    public bool Forward(int port)
    {
        _adbPath ??= FindAdb();

        // Старый проброс мог остаться от предыдущего запуска — снимаем.
        if (_adbPath is not null)
        {
            Run(WithSerial($"forward --remove tcp:{port}"), out _, out _);
        }

        bool ok = Run(WithSerial($"forward tcp:{port} tcp:{port}"), out _, out string error);
        if (ok)
        {
            _log.Info($"ADB: проброс tcp:{port} → tcp:{port} установлен.");
        }
        else
        {
            _log.Warn("ADB: не удалось создать проброс порта. " + error.Trim());
        }

        return ok;
    }

    public void RemoveForward(int port)
    {
        if (_adbPath is null)
        {
            return;
        }

        Run(WithSerial($"forward --remove tcp:{port}"), out _, out _);
        _log.Info($"ADB: проброс tcp:{port} снят.");
    }

    private string WithSerial(string arguments) =>
        string.IsNullOrWhiteSpace(Serial) ? arguments : $"-s {Serial} {arguments}";

    private bool Run(string arguments, out string stdout, out string stderr)
    {
        stdout = string.Empty;
        stderr = string.Empty;

        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = _adbPath ?? "adb",
                Arguments = arguments,
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };

            using Process? process = Process.Start(startInfo);
            if (process is null)
            {
                stderr = "не удалось запустить процесс adb";
                return false;
            }

            Task<string> outTask = process.StandardOutput.ReadToEndAsync();
            Task<string> errTask = process.StandardError.ReadToEndAsync();

            if (!process.WaitForExit(CommandTimeoutMs))
            {
                try { process.Kill(entireProcessTree: true); } catch { /* уже завершился */ }
                stderr = $"adb {arguments}: превышено время ожидания ({CommandTimeoutMs} мс).";
                _log.Warn(stderr);
                return false;
            }

            stdout = outTask.GetAwaiter().GetResult();
            stderr = errTask.GetAwaiter().GetResult();
            return process.ExitCode == 0;
        }
        catch (Exception ex)
        {
            stderr = ex.Message;
            _log.Warn($"ADB: ошибка запуска команды «{arguments}»: {ex.Message}");
            return false;
        }
    }
}

/// <summary>Строка из вывода adb devices.</summary>
public readonly record struct AdbDevice(string Serial, string State);
