using System.Diagnostics;
using System.Runtime.ExceptionServices;

namespace BethesdaMultitool.Core.Diagnostics;

/// <summary>
///     Process-wide first-chance exception records, armed when the GUI window starts closing.
/// </summary>
/// <remarks>
///     Closing is terminal, so the trace stays armed until the process exits. Each record carries the throwing thread's
///     call stack, so the origin of a callback failure that ends the process with a stowed exception (0xC000027B)
///     survives in the GUI log even when no crash dump is written. The first frames of each stack are the recorder's own.
///     See <see cref="ShutdownExceptionRecorder" />.
/// </remarks>
internal static class ShutdownExceptionTrace
{
    /// <summary>Records written for the UI thread, and separately for all other threads.</summary>
    private const int RecordsPerThreadClass = 48;

    [ThreadStatic] private static bool t_recording;

    private static ShutdownExceptionRecorder? _recorder;

    /// <summary>Starts recording on the first call; later calls change nothing.</summary>
    /// <remarks>Call on the window's UI thread: the calling thread is the one recorded as the UI thread.</remarks>
    /// <param name="write">Receives each record, for example the GUI log's warning writer.</param>
    /// <param name="describe">Optional extra detail per exception, such as WinRT restricted-error text.</param>
    /// <returns>Whether this call armed the trace.</returns>
    /// <exception cref="ArgumentNullException">The writer is null.</exception>
    internal static bool Arm(Action<string> write, Func<Exception, string?>? describe = null)
    {
        var recorder = new ShutdownExceptionRecorder(write, Environment.CurrentManagedThreadId, RecordsPerThreadClass,
            describe);
        if (Interlocked.CompareExchange(ref _recorder, recorder, null) is not null)
        {
            return false;
        }

        AppDomain.CurrentDomain.FirstChanceException += OnFirstChanceException;
        return true;
    }

    /// <summary>Writes one record on the throwing thread, ignoring exceptions thrown while it records.</summary>
    /// <param name="sender">The application domain.</param>
    /// <param name="e">The exception being thrown.</param>
    private static void OnFirstChanceException(object? sender, FirstChanceExceptionEventArgs e)
    {
        if (t_recording || Volatile.Read(ref _recorder) is not { } recorder)
        {
            return;
        }

        t_recording = true;
        try
        {
            recorder.Record(e.Exception, Environment.CurrentManagedThreadId, Thread.CurrentThread.Name, CaptureStack);
        }
        finally
        {
            t_recording = false;
        }
    }

    /// <summary>Captures the current thread's call stack with file and line information where symbols are present.</summary>
    /// <returns>The stack text, or null when it cannot be captured.</returns>
    private static string? CaptureStack()
    {
        try
        {
            return new StackTrace(true).ToString();
        }
        catch
        {
            // The record keeps the exception's type, HRESULT and message without a stack.
            return null;
        }
    }
}
