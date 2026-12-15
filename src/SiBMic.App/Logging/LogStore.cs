using System.Collections.Concurrent;
using System.Text;
using SiBMic.Core.Logging;

namespace SiBMic.App.Logging;

public sealed record LogEntry(DateTime TimestampUtc, LogLevel Level, string Message);

/// <summary>
/// Журнал приложения.
///
/// - В памяти хранится кольцевой буфер последних 5000 строк (для окна и «Сохранить логи»).
/// - В файл асинхронно пишутся только WARNING/ERROR, батчами раз в 5 секунд.
///   Это бережёт диск: обычные INFO-события не создают запись на каждый чих.
/// - Ротация: файл больше 5 МБ → сдвиг sibmic.log → sibmic.1.log → sibmic.2.log.
///   Всего не больше трёх файлов.
/// </summary>
public sealed class LogStore : ILogSink, IDisposable
{
    private const int MaxMemoryEntries = 5000;
    private const long MaxFileBytes = 5 * 1024 * 1024;
    private const int FlushIntervalMs = 5000;

    private readonly object _gate = new();
    private readonly Queue<LogEntry> _pendingUi = new();
    private readonly Queue<LogEntry> _pendingFile = new();
    private readonly Queue<LogEntry> _history = new();
    private readonly System.Threading.Timer _flushTimer;

    private volatile bool _disposed;

    public LogStore()
    {
        try
        {
            string directory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "SiBMic",
                "logs");
            Directory.CreateDirectory(directory);
            LogFilePath = Path.Combine(directory, "sibmic.log");
        }
        catch
        {
            // Журнал в файл не критичен для работы программы.
            LogFilePath = null;
        }

        _flushTimer = new System.Threading.Timer(_ => FlushFile(), null, FlushIntervalMs, FlushIntervalMs);
    }

    public string? LogFilePath { get; }

    public void Write(LogLevel level, string message)
    {
        if (_disposed)
        {
            return;
        }

        var entry = new LogEntry(DateTime.UtcNow, level, message);

        lock (_gate)
        {
            _pendingUi.Enqueue(entry);
            _history.Enqueue(entry);
            while (_history.Count > MaxMemoryEntries)
            {
                _history.Dequeue();
            }

            // На диск — только предупреждения и ошибки.
            if (level is LogLevel.Warning or LogLevel.Error)
            {
                _pendingFile.Enqueue(entry);
            }
        }
    }

    /// <summary>Забирает новые строки для окна журнала.</summary>
    public List<LogEntry> Drain(int maxEntries = 300)
    {
        var result = new List<LogEntry>(Math.Min(maxEntries, 64));
        lock (_gate)
        {
            while (result.Count < maxEntries && _pendingUi.TryDequeue(out LogEntry? entry))
            {
                result.Add(entry);
            }
        }

        return result;
    }

    /// <summary>Копия кольцевого буфера — для окна журнала при открытии.</summary>
    public List<LogEntry> GetHistory()
    {
        lock (_gate)
        {
            return new List<LogEntry>(_history);
        }
    }

    /// <summary>Сохраняет кольцевой буфер в выбранный пользователем файл.</summary>
    public bool SaveHistory(string filePath)
    {
        try
        {
            LogEntry[] snapshot;
            lock (_gate)
            {
                snapshot = _history.ToArray();
            }

            using var writer = new StreamWriter(filePath, append: false, new UTF8Encoding(false));
            foreach (LogEntry entry in snapshot)
            {
                writer.WriteLine(Format(entry));
            }

            return true;
        }
        catch
        {
            return false;
        }
    }

    private void FlushFile()
    {
        if (_disposed || LogFilePath is null)
        {
            return;
        }

        LogEntry[] batch;
        lock (_gate)
        {
            if (_pendingFile.Count == 0)
            {
                return;
            }

            batch = _pendingFile.ToArray();
            _pendingFile.Clear();
        }

        try
        {
            if (File.Exists(LogFilePath) && new FileInfo(LogFilePath).Length > MaxFileBytes)
            {
                Rotate();
            }

            using var stream = new FileStream(LogFilePath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
            using var writer = new StreamWriter(stream, new UTF8Encoding(false));
            foreach (LogEntry entry in batch)
            {
                writer.WriteLine(Format(entry));
            }
        }
        catch
        {
            // Ошибка записи журнала не должна ронять приём звука.
        }
    }

    private void Rotate()
    {
        string path = LogFilePath!;
        string? directory = Path.GetDirectoryName(path);
        if (string.IsNullOrEmpty(directory))
        {
            return;
        }

        string name = Path.GetFileNameWithoutExtension(path);
        string extension = Path.GetExtension(path);
        string first = Path.Combine(directory, name + ".1" + extension);
        string second = Path.Combine(directory, name + ".2" + extension);

        try
        {
            if (File.Exists(second))
            {
                File.Delete(second);
            }

            if (File.Exists(first))
            {
                File.Move(first, second);
            }

            if (File.Exists(path))
            {
                File.Move(path, first);
            }
        }
        catch
        {
            // Ротация — вспомогательная операция.
        }
    }

    private static string Format(LogEntry entry) =>
        $"{entry.TimestampUtc.ToLocalTime():yyyy-MM-dd HH:mm:ss.fff} [{entry.Level}] {entry.Message}";

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _flushTimer.Dispose();
        FlushFile();
        _disposed = true;
    }
}
