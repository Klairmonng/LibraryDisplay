using System.Globalization;
using System.Text;
using Microsoft.Extensions.Logging;

namespace LibraryDisplay.Game.App;

/// <summary>
/// Rolling file log (one file per process kind per day in <c>logs\</c>, files older than 7 days deleted at start)
/// plus Godot console output in debug builds. Never pass secrets, mouse events or API payloads to a logger.
/// </summary>
public sealed class FileLogSink : ILoggerProvider
{
    public const int KeepDays = 7;

    private readonly object _gate = new();
    private readonly string _directory;
    private readonly string _prefix;
    private readonly bool _echoToConsole;
    private readonly LogLevel _minimum;
    private string? _currentPath;
    private StreamWriter? _writer;

    public FileLogSink(string directory, string prefix, bool echoToConsole, LogLevel minimum = LogLevel.Information)
    {
        _directory = directory;
        _prefix = prefix;
        _echoToConsole = echoToConsole;
        _minimum = minimum;
        Directory.CreateDirectory(directory);
        DeleteOldFiles(TimeProvider.System.GetUtcNow());
    }

    public ILogger CreateLogger(string categoryName) => new SinkLogger(this, ShortCategory(categoryName));

    public void Dispose()
    {
        lock (_gate)
        {
            _writer?.Dispose();
            _writer = null;
        }
    }

    internal bool IsEnabled(LogLevel level) => level >= _minimum && level != LogLevel.None;

    internal void Write(LogLevel level, string category, string message, Exception? exception)
    {
        var now = TimeProvider.System.GetLocalNow();
        var line = new StringBuilder()
            .Append(now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture))
            .Append(" [").Append(LevelTag(level)).Append("] ")
            .Append(category).Append(": ")
            .Append(message);
        if (exception is not null)
        {
            line.AppendLine().Append(exception);
        }

        var text = line.ToString();
        lock (_gate)
        {
            try
            {
                WriterFor(now).WriteLine(text);
            }
            catch (IOException)
            {
                // A log write must never take the app down; the console line below still shows it in debug.
            }
        }

        if (_echoToConsole)
        {
            if (level >= LogLevel.Error)
            {
                Godot.GD.PushError(text);
            }
            else
            {
                Godot.GD.Print(text);
            }
        }
    }

    private StreamWriter WriterFor(DateTimeOffset now)
    {
        var path = Path.Combine(_directory, $"{_prefix}-{now:yyyyMMdd}.log");
        if (_writer is null || _currentPath != path)
        {
            _writer?.Dispose();
            var stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
            _writer = new StreamWriter(stream, new UTF8Encoding(false)) { AutoFlush = true };
            _currentPath = path;
        }

        return _writer;
    }

    private void DeleteOldFiles(DateTimeOffset now)
    {
        foreach (var file in Directory.EnumerateFiles(_directory, "*.log"))
        {
            try
            {
                if (File.GetLastWriteTimeUtc(file) < now.UtcDateTime.AddDays(-KeepDays))
                {
                    File.Delete(file);
                }
            }
            catch (IOException)
            {
                // Another process may hold it open; try again next start.
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }

    private static string LevelTag(LogLevel level) => level switch
    {
        LogLevel.Trace => "TRC",
        LogLevel.Debug => "DBG",
        LogLevel.Information => "INF",
        LogLevel.Warning => "WRN",
        LogLevel.Error => "ERR",
        LogLevel.Critical => "CRT",
        _ => "---",
    };

    private static string ShortCategory(string category)
    {
        var dot = category.LastIndexOf('.');
        return dot >= 0 ? category[(dot + 1)..] : category;
    }

    private sealed class SinkLogger(FileLogSink sink, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => sink.IsEnabled(logLevel);

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel))
            {
                return;
            }

            sink.Write(logLevel, category, formatter(state, exception), exception);
        }
    }
}

/// <summary>Minimal <see cref="ILoggerFactory"/> over one provider (the full Microsoft.Extensions.Logging is not needed).</summary>
public sealed class SinkLoggerFactory(ILoggerProvider provider) : ILoggerFactory
{
    public ILogger CreateLogger(string categoryName) => provider.CreateLogger(categoryName);

    public void AddProvider(ILoggerProvider provider) => throw new NotSupportedException("One provider only.");

    public void Dispose() => provider.Dispose();
}
