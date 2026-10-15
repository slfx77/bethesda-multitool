using System.Globalization;
using System.Text;

namespace BethesdaMultitool.Core.Diagnostics;

/// <summary>
///     Formats and bounds the first-chance exception records written while the GUI window closes.
/// </summary>
/// <remarks>
///     After the last window closes, WinUI tears down XAML while the UI dispatcher still runs queued work. A managed
///     exception thrown in such a callback is converted to an error code at the WinRT boundary and ends the process with a
///     stowed-exception fail fast (0xC000027B): XAML can no longer raise <c>Application.UnhandledException</c>, and the
///     AppDomain handler never sees an exception that the boundary caught. A record taken at first chance, while the
///     exception is still managed, is then the only in-process trace of its origin. The UI thread and all other threads
///     have separate budgets, so background noise cannot use up the records the fatal UI-thread callback needs. Recording
///     never throws.
/// </remarks>
internal sealed class ShutdownExceptionRecorder
{
    private readonly Func<Exception, string?>? _describe;
    private readonly int _limitPerClass;
    private readonly int _uiThreadId;
    private readonly Action<string> _write;
    private int _otherRecords;
    private int _sequence;
    private int _uiRecords;

    /// <summary>Creates the recorder for one closing window.</summary>
    /// <param name="write">Receives each finished record; a throwing writer drops only that record.</param>
    /// <param name="uiThreadId">The managed id of the window's UI thread.</param>
    /// <param name="limitPerClass">
    ///     Records written for the UI thread, and separately for all other threads, before one limit notice.
    /// </param>
    /// <param name="describe">Optional extra detail, such as WinRT restricted-error text; a throwing describer adds none.</param>
    /// <exception cref="ArgumentNullException">The writer is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The limit is not positive.</exception>
    internal ShutdownExceptionRecorder(Action<string> write, int uiThreadId, int limitPerClass,
        Func<Exception, string?>? describe = null)
    {
        ArgumentNullException.ThrowIfNull(write);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limitPerClass);
        _write = write;
        _uiThreadId = uiThreadId;
        _limitPerClass = limitPerClass;
        _describe = describe;
    }

    /// <summary>Writes one first-chance exception, or the one-time limit notice for its thread class.</summary>
    /// <param name="exception">The exception being thrown.</param>
    /// <param name="threadId">The managed id of the throwing thread.</param>
    /// <param name="threadName">The throwing thread's name, when it has one.</param>
    /// <param name="stackTrace">Captures the throwing thread's call stack; invoked only when a record is written.</param>
    /// <returns>Whether a record or the limit notice was written.</returns>
    internal bool Record(Exception exception, int threadId, string? threadName, Func<string?>? stackTrace)
    {
        try
        {
            var onUiThread = threadId == _uiThreadId;
            var used = onUiThread ? Interlocked.Increment(ref _uiRecords) : Interlocked.Increment(ref _otherRecords);
            if (used > _limitPerClass + 1)
            {
                return false;
            }

            _write(used > _limitPerClass
                ? LimitNotice(onUiThread)
                : Format(Interlocked.Increment(ref _sequence), onUiThread, threadId, threadName, exception,
                    stackTrace?.Invoke()));
            return true;
        }
        catch
        {
            // A first-chance observer must never throw: this record is dropped.
            return false;
        }
    }

    /// <summary>Builds one record: thread, exception type, HRESULT, message, optional detail and the call stack.</summary>
    /// <param name="sequence">The record's position among all written records.</param>
    /// <param name="onUiThread">Whether the throwing thread is the window's UI thread.</param>
    /// <param name="threadId">The managed id of the throwing thread.</param>
    /// <param name="threadName">The throwing thread's name, when it has one.</param>
    /// <param name="exception">The exception being thrown.</param>
    /// <param name="stackTrace">The captured call stack, or null.</param>
    /// <returns>The record text; the stack follows on its own lines.</returns>
    private string Format(int sequence, bool onUiThread, int threadId, string? threadName, Exception exception,
        string? stackTrace)
    {
        var text = new StringBuilder(512)
            .Append("[ShutdownTrace] #")
            .Append(sequence.ToString(CultureInfo.InvariantCulture));
        if (onUiThread)
        {
            text.Append(" on the UI thread (").Append(threadId.ToString(CultureInfo.InvariantCulture)).Append(')');
        }
        else
        {
            text.Append(" on thread ").Append(threadId.ToString(CultureInfo.InvariantCulture))
                .Append(" (").Append(string.IsNullOrEmpty(threadName) ? "unnamed" : threadName).Append(')');
        }

        var type = exception.GetType();
        text.Append(": ").Append(type.FullName ?? type.Name)
            .Append(" HResult=0x").Append(exception.HResult.ToString("X8", CultureInfo.InvariantCulture))
            .Append(": ").Append(exception.Message);
        if (Describe(exception) is { Length: > 0 } detail)
        {
            text.Append(" | ").Append(detail);
        }

        if (!string.IsNullOrWhiteSpace(stackTrace))
        {
            text.Append(Environment.NewLine).Append(stackTrace.TrimEnd());
        }

        return text.ToString();
    }

    /// <summary>Runs the optional describer, treating its failure as no detail.</summary>
    /// <param name="exception">The exception being recorded.</param>
    /// <returns>The extra detail, or null.</returns>
    private string? Describe(Exception exception)
    {
        if (_describe is null)
        {
            return null;
        }

        try
        {
            return _describe(exception);
        }
        catch
        {
            // Detail is optional; the record keeps its type, HRESULT, message and stack.
            return null;
        }
    }

    /// <summary>Builds the notice written once when a thread class uses up its records.</summary>
    /// <param name="onUiThread">Whether the UI thread's budget, rather than other threads', is used up.</param>
    /// <returns>The notice text.</returns>
    private string LimitNotice(bool onUiThread)
    {
        var scope = onUiThread ? "the UI thread" : "other threads";
        return "[ShutdownTrace] Record limit (" + _limitPerClass.ToString(CultureInfo.InvariantCulture) + ") reached for "
               + scope + "; later first-chance exceptions there are not written.";
    }
}
