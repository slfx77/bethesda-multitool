using BethesdaMultitool.Core.Diagnostics;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Diagnostics;

/// <summary>
///     Pins the first-chance records written while the GUI window closes: one record carries what is needed to match a
///     stowed 0xC000027B exit to its managed origin (type, HRESULT, message, thread, stack), the UI thread keeps a budget
///     that background noise cannot use up, and a failing writer or describer never becomes an exception of its own.
/// </summary>
public sealed class ShutdownExceptionRecorderTests
{
    private const int UiThread = 1;
    private const int Worker = 7;

    [Fact]
    public void Record_CarriesThreadTypeHResultMessageAndStack()
    {
        var lines = new List<string>();
        var recorder = new ShutdownExceptionRecorder(lines.Add, UiThread, limitPerClass: 4);

#pragma warning disable CA2201 // The record must show a NullReferenceException's own type and HResult.
        Assert.True(recorder.Record(new NullReferenceException("queue was null"), UiThread, null,
            () => "   at BethesdaMultitool.RepackerTab.OnProgressUpdate()"));
#pragma warning restore CA2201

        var line = Assert.Single(lines);
        Assert.StartsWith("[ShutdownTrace] #1 on the UI thread (1): ", line, StringComparison.Ordinal);
        // NullReferenceException travels across WinRT as E_POINTER, the code a stowed record reports.
        Assert.Contains("System.NullReferenceException HResult=0x80004003: queue was null", line, StringComparison.Ordinal);
        Assert.EndsWith(Environment.NewLine + "   at BethesdaMultitool.RepackerTab.OnProgressUpdate()", line,
            StringComparison.Ordinal);
    }

    [Fact]
    public void Record_NamesOtherThreadsAndNumbersRecordsInOrder()
    {
        var lines = new List<string>();
        var recorder = new ShutdownExceptionRecorder(lines.Add, UiThread, limitPerClass: 4);

        recorder.Record(new InvalidOperationException("first"), Worker, "ddx-scan", null);
        recorder.Record(new InvalidOperationException("second"), UiThread, null, null);
        recorder.Record(new InvalidOperationException("third"), Worker, null, null);

        Assert.Equal(3, lines.Count);
        Assert.StartsWith("[ShutdownTrace] #1 on thread 7 (ddx-scan): System.InvalidOperationException HResult=0x80131509: first",
            lines[0], StringComparison.Ordinal);
        Assert.StartsWith("[ShutdownTrace] #2 on the UI thread (1): ", lines[1], StringComparison.Ordinal);
        Assert.StartsWith("[ShutdownTrace] #3 on thread 7 (unnamed): ", lines[2], StringComparison.Ordinal);
    }

    [Fact]
    public void Record_KeepsTheUiThreadBudgetApartFromOtherThreads()
    {
        var lines = new List<string>();
        var recorder = new ShutdownExceptionRecorder(lines.Add, UiThread, limitPerClass: 2);
        var noise = new InvalidOperationException("background noise");

        Assert.True(recorder.Record(noise, Worker, null, null));
        Assert.True(recorder.Record(noise, Worker, null, null));
        Assert.True(recorder.Record(noise, Worker, null, null));
        Assert.False(recorder.Record(noise, Worker, null, null));
#pragma warning disable CA2201 // The record must show a NullReferenceException's own type and HResult.
        Assert.True(recorder.Record(new NullReferenceException("fatal"), UiThread, null, null));
#pragma warning restore CA2201

        Assert.Equal(4, lines.Count);
        Assert.Equal("[ShutdownTrace] Record limit (2) reached for other threads; later first-chance exceptions there are not written.",
            lines[2]);
        Assert.Contains("on the UI thread (1): System.NullReferenceException", lines[3], StringComparison.Ordinal);
    }

    [Fact]
    public void Record_WritesTheLimitNoticeOnceAndSkipsTheStackForDroppedRecords()
    {
        var lines = new List<string>();
        var captures = 0;
        var recorder = new ShutdownExceptionRecorder(lines.Add, UiThread, limitPerClass: 1);
        string? Capture()
        {
            captures++;
            return "   at Caller()";
        }

        Assert.True(recorder.Record(new InvalidOperationException("kept"), UiThread, null, Capture));
        Assert.True(recorder.Record(new InvalidOperationException("notice"), UiThread, null, Capture));
        Assert.False(recorder.Record(new InvalidOperationException("dropped"), UiThread, null, Capture));

        Assert.Equal(2, lines.Count);
        Assert.Equal("[ShutdownTrace] Record limit (1) reached for the UI thread; later first-chance exceptions there are not written.",
            lines[1]);
        // A stack is captured only for a record that is written, so an exhausted budget costs no stack walks.
        Assert.Equal(1, captures);
    }

    [Fact]
    public void Record_AppendsDescriberDetail_AndSurvivesAThrowingDescriber()
    {
        var lines = new List<string>();
        var describing = new ShutdownExceptionRecorder(lines.Add, UiThread, 4,
            _ => "RestrictedError: The object has been closed.");
        var throwing = new ShutdownExceptionRecorder(lines.Add, UiThread, 4,
            _ => throw new InvalidOperationException("describer failed"));

        Assert.True(describing.Record(new InvalidOperationException("described"), UiThread, null, null));
        Assert.True(throwing.Record(new InvalidOperationException("undescribed"), UiThread, null, null));

        Assert.EndsWith("HResult=0x80131509: described | RestrictedError: The object has been closed.", lines[0],
            StringComparison.Ordinal);
        Assert.EndsWith("HResult=0x80131509: undescribed", lines[1], StringComparison.Ordinal);
    }

    [Fact]
    public void Record_ReturnsFalseWithoutThrowing_WhenTheWriterThrows()
    {
        var recorder = new ShutdownExceptionRecorder(_ => throw new IOException("disk full"), UiThread, 4);

        Assert.False(recorder.Record(new InvalidOperationException("lost"), UiThread, null, () => "   at Caller()"));
    }

    [Fact]
    public void Constructor_RejectsAMissingWriterAndANonPositiveLimit()
    {
        Assert.Throws<ArgumentNullException>(() => new ShutdownExceptionRecorder(null!, UiThread, 4));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ShutdownExceptionRecorder(_ => { }, UiThread, 0));
    }
}
