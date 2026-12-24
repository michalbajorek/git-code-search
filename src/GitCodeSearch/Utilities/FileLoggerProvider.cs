using Microsoft.Extensions.Logging;
using System;

namespace GitCodeSearch.Utilities;

/// <summary>
/// Writes the log into a <see cref="LogFile"/>; Microsoft.Extensions.Logging has no provider for files.
/// </summary>
[ProviderAlias("File")]
internal sealed class FileLoggerProvider(LogFile file) : ILoggerProvider
{
    public ILogger CreateLogger(string categoryName) => new FileLogger(file, categoryName);

    public void Dispose()
    {
        // the file is open only while an entry is written
    }

    private sealed class FileLogger(LogFile file, string categoryName) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel))
                return;

            string text = $"[{logLevel}] {categoryName}: {formatter(state, exception)}";
            file.Write(exception == null ? text : $"{text}{Environment.NewLine}{exception}");
        }
    }
}
