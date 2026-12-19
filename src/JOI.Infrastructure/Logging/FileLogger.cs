using Microsoft.Extensions.Logging;

namespace JOI.Infrastructure.Logging;

/// <summary>
/// Minimal thread-safe file logger (appends, rotates at 5 MB, never logs secrets —
/// callers must not pass API keys into log messages).
/// </summary>
public sealed class FileLoggerProvider : ILoggerProvider
{
    private readonly string _path;
    private readonly long _maxBytes;
    private readonly object _gate = new();

    public FileLoggerProvider(string path, long maxBytes = 5 * 1024 * 1024)
    {
        _path = path;
        _maxBytes = maxBytes;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    }

    public ILogger CreateLogger(string categoryName) => new FileLogger(this, categoryName);

    internal void Write(string level, string category, string message, Exception? exception)
    {
        var line = $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff} [{level}] {category}: {message}";
        if (exception is not null) line += Environment.NewLine + exception;

        lock (_gate)
        {
            try
            {
                if (File.Exists(_path) && new FileInfo(_path).Length > _maxBytes)
                {
                    var rotated = _path + ".1";
                    if (File.Exists(rotated)) File.Delete(rotated);
                    File.Move(_path, rotated);
                }
                File.AppendAllText(_path, line + Environment.NewLine);
            }
            catch
            {
                // Logging must never crash the app.
            }
        }
    }

    public void Dispose()
    {
    }

    private sealed class FileLogger(FileLoggerProvider provider, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Information;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel)) return;
            provider.Write(logLevel.ToString(), category, formatter(state, exception), exception);
        }
    }
}

public static class FileLoggerExtensions
{
    public static ILoggingBuilder AddFileLogging(this ILoggingBuilder builder, string path, long maxBytes = 5 * 1024 * 1024)
    {
        builder.AddProvider(new FileLoggerProvider(path, maxBytes));
        return builder;
    }
}
