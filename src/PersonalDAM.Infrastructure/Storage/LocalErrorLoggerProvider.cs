using System.Diagnostics;
using Microsoft.Extensions.Logging;

namespace PersonalDAM.Infrastructure.Storage;

public sealed class LocalErrorLoggerProvider(AppPaths paths) : ILoggerProvider
{
    private readonly object _sync = new();

    public ILogger CreateLogger(string categoryName) => new LocalLogger(this, categoryName);
    public void Dispose() { }

    private void Write(string category, LogLevel level, EventId eventId, Exception? exception)
    {
        lock (_sync)
        {
            try
            {
                var path = Path.Combine(paths.LogDirectory, "library-errors.log");
                if (new FileInfo(path) is { Exists: true, Length: > 1_000_000 })
                    File.Move(path, path + ".previous", overwrite: true);
                var details = exception is null ? string.Empty :
                    $"{exception.GetType().FullName} (0x{exception.HResult:X8}){Environment.NewLine}{new StackTrace(exception, false)}";
                // Exception messages and formatted state can contain private paths and media names.
                var line = FormattableString.Invariant($"{DateTimeOffset.UtcNow:O} {level} {category} [{eventId.Id}:{eventId.Name}] {details}");
                File.AppendAllText(path, line + Environment.NewLine);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Debug.WriteLine(ex.GetType().Name);
            }
        }
    }

    private sealed class LocalLogger(LocalErrorLoggerProvider owner, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => logLevel is >= LogLevel.Warning and < LogLevel.None &&
            category.StartsWith("PersonalDAM.", StringComparison.Ordinal);
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel)) owner.Write(category, logLevel, eventId, exception);
        }
    }
}
