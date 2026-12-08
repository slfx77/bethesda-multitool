using System.Globalization;
using Spectre.Console;

namespace BethesdaMultitool.Core.Diagnostics;

/// <summary>
///     Simple logger with verbosity levels. Thread-safe singleton pattern.
///     Uses Spectre.Console for output to integrate with CLI formatting.
/// </summary>
#pragma warning disable CA1001 // Logger is a singleton that manages its own disposable StreamWriter lifetime
public sealed class Logger
#pragma warning restore CA1001
{
    private static Logger? _instance;
    private static readonly Lock SyncLock = new();

    /// <summary>
    ///     Custom output writer for testing. Uses AsyncLocal so each test's async context
    ///     gets its own writer, allowing Logger-dependent tests to run in parallel.
    /// </summary>
    private static readonly AsyncLocal<TextWriter?> CustomOutput = new();

    /// <summary>Serializes writes to <see cref="_logFileWriter" /> (StreamWriter is not thread-safe).</summary>
    private readonly Lock _logFileLock = new();

    /// <summary>
    ///     Optional file writer for logging to file (useful for GUI apps).
    /// </summary>
    private StreamWriter? _logFileWriter;

    private Logger()
    {
    }

    /// <summary>
    ///     Whether to use Spectre.Console for output (default: true).
    ///     When false, falls back to Console.Out.
    /// </summary>
    public bool UseSpectre { get; set; } = true;

    /// <summary>
    ///     Gets the singleton logger instance.
    /// </summary>
    public static Logger Instance
    {
        get
        {
            if (_instance == null)
            {
                lock (SyncLock)
                {
                    _instance ??= new Logger();
                }
            }

            return _instance;
        }
    }

    /// <summary>
    ///     Current log level. Messages at or below this level are output.
    /// </summary>
    public LogLevel Level { get; set; } = LogLevel.Info;

    /// <summary>
    ///     Whether to include timestamps in log output.
    /// </summary>
    public bool IncludeTimestamp { get; set; }

    /// <summary>
    ///     Whether to include the log level prefix in output.
    /// </summary>
    public bool IncludeLevel { get; set; } = true;

    /// <summary>
    ///     True when a file sink is currently open (see <see cref="SetLogFile" />). Lets late
    ///     call sites (e.g. window constructors) open a fallback log WITHOUT re-opening — and
    ///     thereby disposing — a sink the process entry path already established.
    /// </summary>
    public bool HasLogFile => _logFileWriter is not null;

    /// <summary>
    ///     The full path of the open log file (see <see cref="SetLogFile" />), or null when none is open; the GUI's
    ///     Diagnostics page shows it, since a GUI-subsystem process has no console to print it to.
    /// </summary>
    public string? LogFilePath { get; private set; }

    /// <summary>
    ///     Configure logger from verbose flag (maps to Debug level).
    /// </summary>
    public void SetVerbose(bool verbose)
    {
        Level = verbose ? LogLevel.Debug : LogLevel.Info;
    }

    /// <summary>
    ///     Set a custom output writer (for testing). When set, bypasses Spectre.Console.
    /// </summary>
    public static void SetOutput(TextWriter writer)
    {
        CustomOutput.Value = writer;
    }

    /// <summary>
    ///     Enable logging to a file. Useful for GUI apps where console isn't visible.
    /// </summary>
    public void SetLogFile(string filePath)
    {
        // Forget the old sink before opening the new one: a path that fails to open leaves no sink, so HasLogFile and
        // LogFilePath agree and a caller can still open a fallback.
        _logFileWriter?.Dispose();
        _logFileWriter = null;
        LogFilePath = null;
        _logFileWriter = new StreamWriter(
                new FileStream(filePath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite))
            { AutoFlush = true };
        LogFilePath = Path.GetFullPath(filePath);
    }

    /// <summary>
    ///     Disable file logging.
    /// </summary>
    public void CloseLogFile()
    {
        _logFileWriter?.Dispose();
        _logFileWriter = null;
        LogFilePath = null;
    }

    /// <summary>
    ///     Check if a given level would be logged.
    /// </summary>
    public bool IsEnabled(LogLevel level)
    {
        return level <= Level && level != LogLevel.None;
    }

    /// <summary>
    ///     Log an error message.
    /// </summary>
    public void Error(string message)
    {
        Log(LogLevel.Error, message);
    }

    /// <summary>
    ///     Log an error message with format args.
    /// </summary>
    public void Error(string format, params object?[] args)
    {
        Log(LogLevel.Error, string.Format(CultureInfo.InvariantCulture, format, args));
    }

    /// <summary>
    ///     Log a warning message.
    /// </summary>
    public void Warn(string message)
    {
        Log(LogLevel.Warn, message);
    }

    /// <summary>
    ///     Log a warning message with format args.
    /// </summary>
    public void Warn(string format, params object?[] args)
    {
        Log(LogLevel.Warn, string.Format(CultureInfo.InvariantCulture, format, args));
    }

    /// <summary>
    ///     Log an informational message.
    /// </summary>
    public void Info(string message)
    {
        Log(LogLevel.Info, message);
    }

    /// <summary>
    ///     Log an informational message with format args.
    /// </summary>
    public void Info(string format, params object?[] args)
    {
        Log(LogLevel.Info, string.Format(CultureInfo.InvariantCulture, format, args));
    }

    /// <summary>
    ///     Log a debug/verbose message.
    /// </summary>
    public void Debug(string message)
    {
        Log(LogLevel.Debug, message);
    }

    /// <summary>
    ///     Log a debug/verbose message with format args.
    /// </summary>
    public void Debug(string format, params object?[] args)
    {
        // Formatted only when the line would be written.
        if (IsEnabled(LogLevel.Debug))
        {
            Log(LogLevel.Debug, string.Format(CultureInfo.InvariantCulture, format, args));
        }
    }

    /// <summary>
    ///     Log a trace message (most verbose).
    /// </summary>
    public void Trace(string message)
    {
        Log(LogLevel.Trace, message);
    }

    /// <summary>
    ///     Log a trace message with format args.
    /// </summary>
    public void Trace(string format, params object?[] args)
    {
        // Formatted only when the line would be written.
        if (IsEnabled(LogLevel.Trace))
        {
            Log(LogLevel.Trace, string.Format(CultureInfo.InvariantCulture, format, args));
        }
    }

    /// <summary>
    ///     Log a message at the specified level.
    /// </summary>
    public void Log(LogLevel level, string message)
    {
        if (!IsEnabled(level))
        {
            return;
        }

        // Always write to file if file logging is enabled.
        // Capture the writer into a local to tolerate concurrent Dispose/Close from
        // other threads, then swallow ObjectDisposedException (the stream can be
        // closed between the null-check and the write when tests run in parallel).
        // The write itself is serialized: StreamWriter is not thread-safe, and the GUI
        // logs from the UI thread and load-window workers concurrently — unsynchronized
        // WriteLine can poison the writer's internal buffer position and throw, or
        // interleave/garble lines.
        var fileWriter = _logFileWriter;
        if (fileWriter != null)
        {
            try
            {
                var prefix = BuildPlainPrefix(level);
                lock (_logFileLock)
                {
                    fileWriter.WriteLine(prefix + message);
                }
            }
            catch (ObjectDisposedException)
            {
                // Stream was closed by another thread; drop the message.
            }
        }

        // If custom output is set (for testing), use plain text output
        var customWriter = CustomOutput.Value;
        if (customWriter != null)
        {
            var prefix = BuildPlainPrefix(level);
            customWriter.WriteLine(prefix + message);
            return;
        }

        // Escape any Spectre markup characters in the message
        var escapedMessage = Markup.Escape(message);

        if (UseSpectre)
        {
            var (color, prefix) = GetLevelStyle(level);
            var timestamp = IncludeTimestamp
                ? $"[grey]{DateTime.Now:HH:mm:ss.fff}[/] "
                : "";
            var levelPrefix = IncludeLevel ? $"[{color}]{Markup.Escape(prefix)}[/] " : "";

            AnsiConsole.MarkupLine($"{timestamp}{levelPrefix}{escapedMessage}");
        }
        else
        {
            var prefix = BuildPlainPrefix(level);
            Console.WriteLine(prefix + message);
        }
    }

    private static (string color, string prefix) GetLevelStyle(LogLevel level)
    {
        return level switch
        {
            LogLevel.Error => ("red", "[ERR]"),
            LogLevel.Warn => ("yellow", "[WRN]"),
            LogLevel.Info => ("blue", "[INF]"),
            LogLevel.Debug => ("grey", "[DBG]"),
            LogLevel.Trace => ("dim grey", "[TRC]"),
            _ => ("white", "")
        };
    }

    private string BuildPlainPrefix(LogLevel level)
    {
        var parts = new List<string>(2);

        if (IncludeTimestamp)
        {
            parts.Add(string.Format(CultureInfo.InvariantCulture, "[{0:HH:mm:ss.fff}]", DateTime.Now));
        }

        if (IncludeLevel)
        {
            parts.Add(level switch
            {
                LogLevel.Error => "[ERR]",
                LogLevel.Warn => "[WRN]",
                LogLevel.Info => "[INF]",
                LogLevel.Debug => "[DBG]",
                LogLevel.Trace => "[TRC]",
                _ => ""
            });
        }

        return parts.Count > 0 ? string.Join(" ", parts) + " " : "";
    }

    /// <summary>
    ///     Reset logger to defaults (for testing).
    /// </summary>
    public void Reset()
    {
        CloseLogFile();
        Level = LogLevel.Info;
        UseSpectre = true;
        IncludeTimestamp = false;
        IncludeLevel = true;
        CustomOutput.Value = null;
    }
}
