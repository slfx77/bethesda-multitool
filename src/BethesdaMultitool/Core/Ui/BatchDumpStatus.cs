namespace BethesdaMultitool.Core.Ui;

/// <summary>What a batch row's status says about its dump: waiting, being worked on, or finished one way.</summary>
internal enum BatchDumpStatusKind
{
    Waiting,
    Working,
    Complete,
    Skipped,
    Canceled,
    Failed
}

/// <summary>
///     The status words of a row of the Batch Dump Analysis tab, and their kind, which the row's color follows. The
///     tab sets Analyzing and Extracting while a dump is worked on (it never set the "Processing..." the color once
///     looked for, so both drew gray as if waiting).
/// </summary>
internal static class BatchDumpStatus
{
    internal const string Pending = "Pending";
    internal const string Analyzing = "Analyzing...";
    internal const string Extracting = "Extracting...";
    internal const string Complete = "Complete";
    internal const string Skipped = "Skipped";
    internal const string Canceled = "Canceled";
    private const string ErrorPrefix = "Error";

    /// <summary>The status of a dump whose work failed: "Error: " and the message.</summary>
    internal static string Error(string message) => ErrorPrefix + ": " + message;

    /// <summary>The kind of a status the tab set; any other text is a waiting row.</summary>
    internal static BatchDumpStatusKind KindOf(string? status) => status switch
    {
        Analyzing or Extracting => BatchDumpStatusKind.Working,
        Complete => BatchDumpStatusKind.Complete,
        Skipped => BatchDumpStatusKind.Skipped,
        Canceled => BatchDumpStatusKind.Canceled,
        string text when text.StartsWith(ErrorPrefix, StringComparison.Ordinal) => BatchDumpStatusKind.Failed,
        _ => BatchDumpStatusKind.Waiting
    };
}
