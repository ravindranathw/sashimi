using System.Collections.Concurrent;
using System.Text;
using Microsoft.Extensions.Logging;
using Sashimi.Core.Auth;

namespace Sashimi.Mcp;

/// <summary>
/// A minimal, dependency-free file logger that persists diagnostics (including the exception detail the
/// MCP SDK otherwise only writes to stderr) under <c>{StateRoot}/logs</c>. Hosts such as GitHub Copilot
/// surface only a generic "An error occurred invoking '&lt;tool&gt;'" string; this makes the real cause
/// recoverable from disk. Writing goes to a file only — never stdout, which is the MCP stdio channel.
/// </summary>
public sealed class FileLoggerProvider : ILoggerProvider
{
    private readonly string _logDirectory;
    private readonly LogLevel _minLevel;
    private readonly SecretRedactor _redactor;
    private readonly object _writeGate = new();
    private readonly ConcurrentDictionary<string, FileLogger> _loggers = new();

    public FileLoggerProvider(
        string logDirectory, LogLevel minLevel = LogLevel.Information, SecretRedactor? redactor = null)
    {
        _redactor = redactor ?? new SecretRedactor([]);
        _logDirectory = logDirectory ?? throw new ArgumentNullException(nameof(logDirectory));
        _minLevel = minLevel;
    }

    public ILogger CreateLogger(string categoryName) =>
        _loggers.GetOrAdd(categoryName, name => new FileLogger(this, name));

    public void Dispose() => _loggers.Clear();

    /// <summary>Appends one already-formatted line to today's log file. Best-effort: logging must never
    /// throw into the caller, so I/O failures are swallowed.</summary>
    private void Write(string line)
    {
        try
        {
            lock (_writeGate)
            {
                Directory.CreateDirectory(_logDirectory);
                // One file per UTC day keeps logs bounded without a rolling-size dependency.
                var path = Path.Combine(_logDirectory, $"sashimi-mcp-{DateTime.UtcNow:yyyyMMdd}.log");
                File.AppendAllText(path, line, Encoding.UTF8);
            }
        }
        catch
        {
            // Never let diagnostics take down a tool call.
        }
    }

    private sealed class FileLogger : ILogger
    {
        private readonly FileLoggerProvider _provider;
        private readonly string _category;

        public FileLogger(FileLoggerProvider provider, string category)
        {
            _provider = provider;
            _category = category;
        }

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) =>
            logLevel != LogLevel.None && logLevel >= _provider._minLevel;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel))
            {
                return;
            }

            var sb = new StringBuilder();
            sb.Append(DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ"))
              .Append(" [").Append(logLevel).Append("] ")
              .Append(_category)
              .Append(" - ")
              .Append(formatter(state, exception));

            if (exception is not null)
            {
                sb.AppendLine();
                sb.Append(exception); // full type, message, and stack trace
            }

            sb.AppendLine();
            _provider.Write(_provider._redactor.Redact(sb.ToString()));
        }
    }
}
