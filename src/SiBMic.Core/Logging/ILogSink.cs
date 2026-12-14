namespace SiBMic.Core.Logging;

public enum LogLevel
{
    Debug,
    Info,
    Warning,
    Error
}

/// <summary>Минимальный интерфейс журнала, чтобы Core не зависел от UI.</summary>
public interface ILogSink
{
    void Write(LogLevel level, string message);
}

public sealed class NullLogSink : ILogSink
{
    public static readonly NullLogSink Instance = new();

    private NullLogSink()
    {
    }

    public void Write(LogLevel level, string message)
    {
    }
}

public static class LogSinkExtensions
{
    public static void Debug(this ILogSink? sink, string message) => sink?.Write(LogLevel.Debug, message);

    public static void Info(this ILogSink? sink, string message) => sink?.Write(LogLevel.Info, message);

    public static void Warn(this ILogSink? sink, string message) => sink?.Write(LogLevel.Warning, message);

    public static void Error(this ILogSink? sink, string message) => sink?.Write(LogLevel.Error, message);
}
