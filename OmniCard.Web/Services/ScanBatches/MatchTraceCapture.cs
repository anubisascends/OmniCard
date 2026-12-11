using System.Collections.Concurrent;
using System.Globalization;

namespace OmniCard.Web.Services.ScanBatches;

/// <summary>
/// Collects the log lines written by the code running inside <see cref="Begin"/>, and only that code: the
/// capture rides an <see cref="AsyncLocal{T}"/>, so the background matcher or another request logging at
/// the same time is never mixed in. The scan diagnostics export uses it to record what the matcher did
/// for one image (OCR reads, candidates, the deciding phase), debug lines included.
/// </summary>
public sealed class MatchTraceCapture
{
    /// <summary>Lines kept per capture; a runaway loop can't fill memory.</summary>
    public const int MaxLines = 5000;

    private static readonly AsyncLocal<MatchTraceCapture?> CurrentCapture = new();
    private readonly ConcurrentQueue<string> _lines = new();
    private readonly DateTime _started = DateTime.UtcNow;
    private int _count;

    /// <summary>The capture the calling code runs under, if any.</summary>
    public static MatchTraceCapture? Current => CurrentCapture.Value;

    /// <summary>Lines captured so far, in the order they were written.</summary>
    public IReadOnlyList<string> Lines => [.. _lines];

    /// <summary>Whether lines were dropped past <see cref="MaxLines"/>.</summary>
    public bool Truncated => Volatile.Read(ref _count) > MaxLines;

    /// <summary>Capture the log lines of the code that runs until the returned scope is disposed.</summary>
    public static Scope Begin()
    {
        var capture = new MatchTraceCapture();
        var previous = CurrentCapture.Value;
        CurrentCapture.Value = capture;
        return new Scope(capture, previous);
    }

    internal void Add(LogLevel level, string category, string message, Exception? exception)
    {
        if (Interlocked.Increment(ref _count) > MaxLines)
            return;
        var elapsed = (DateTime.UtcNow - _started).TotalMilliseconds;
        // The short category (the class name) is enough to tell the services apart.
        var shortCategory = category[(category.LastIndexOf('.') + 1)..];
        var line = string.Create(CultureInfo.InvariantCulture,
            $"+{elapsed,7:0}ms [{LevelName(level)}] {shortCategory}: {message}");
        if (exception is not null)
            line += Environment.NewLine + exception;
        _lines.Enqueue(line);
    }

    private static string LevelName(LogLevel level) => level switch
    {
        LogLevel.Trace => "TRC",
        LogLevel.Debug => "DBG",
        LogLevel.Information => "INF",
        LogLevel.Warning => "WRN",
        LogLevel.Error => "ERR",
        LogLevel.Critical => "CRT",
        _ => "???",
    };

    /// <summary>Ends a capture, putting back whatever capture was active before.</summary>
    public readonly struct Scope(MatchTraceCapture capture, MatchTraceCapture? previous) : IDisposable
    {
        public MatchTraceCapture Capture => capture;

        public void Dispose() => CurrentCapture.Value = previous;
    }
}

/// <summary>
/// Hands log lines to the active <see cref="MatchTraceCapture"/>; writes nothing anywhere else, and reports
/// itself disabled when no capture is active so other logging pays nothing for it. Registered with a
/// Debug filter for OmniCard's own categories (Program.cs), so a capture also sees the debug lines the
/// console and log files leave out.
/// </summary>
[ProviderAlias("MatchTrace")]
public sealed class MatchTraceLoggerProvider : ILoggerProvider
{
    public ILogger CreateLogger(string categoryName) => new TraceLogger(categoryName);

    public void Dispose() { }

    private sealed class TraceLogger(string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None && MatchTraceCapture.Current is not null;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (MatchTraceCapture.Current is { } capture && logLevel != LogLevel.None)
                capture.Add(logLevel, category, formatter(state, exception), exception);
        }
    }
}

public static class MatchTraceLoggingExtensions
{
    /// <summary>Add the <see cref="MatchTraceLoggerProvider"/>: debug and up from OmniCard's own code, only
    /// warnings from everything else (EF's SQL lines and the like would bury the matcher's).</summary>
    public static ILoggingBuilder AddMatchTrace(this ILoggingBuilder builder)
    {
        builder.AddProvider(new MatchTraceLoggerProvider());
        builder.AddFilter<MatchTraceLoggerProvider>("OmniCard", LogLevel.Debug);
        builder.AddFilter<MatchTraceLoggerProvider>((string?)null, LogLevel.Warning);
        return builder;
    }
}
