using BethesdaMultitool.Core.Minidump;
using BethesdaMultitool.Core.Ui;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Ui;

/// <summary>
///     The Batch Dump Analysis tab's row statuses and the folder each dump's files go to. The row color follows the
///     status's kind; the tab sets Analyzing and Extracting while it works on a dump.
/// </summary>
public sealed class BatchDumpStatusTests
{
    /// <summary>
    ///     Analyzing and Extracting are work in progress (drawn blue); Complete, Skipped, Canceled and an error are
    ///     their own kinds. Near miss: the old color rule, which looked for "Processing..." (a status the tab never
    ///     sets) and drew both working statuses gray, as waiting.
    /// </summary>
    [Fact]
    public void EachStatusTheTabSetsHasItsKind()
    {
        Assert.Equal(BatchDumpStatusKind.Waiting, BatchDumpStatus.KindOf(BatchDumpStatus.Pending));
        Assert.Equal(BatchDumpStatusKind.Working, BatchDumpStatus.KindOf(BatchDumpStatus.Analyzing));
        Assert.Equal(BatchDumpStatusKind.Working, BatchDumpStatus.KindOf(BatchDumpStatus.Extracting));
        Assert.Equal(BatchDumpStatusKind.Complete, BatchDumpStatus.KindOf(BatchDumpStatus.Complete));
        Assert.Equal(BatchDumpStatusKind.Skipped, BatchDumpStatus.KindOf(BatchDumpStatus.Skipped));
        Assert.Equal(BatchDumpStatusKind.Canceled, BatchDumpStatus.KindOf(BatchDumpStatus.Canceled));
        Assert.Equal(BatchDumpStatusKind.Waiting, BatchDumpStatus.KindOf("Processing..."));
        Assert.Equal(BatchDumpStatusKind.Waiting, BatchDumpStatus.KindOf(null));
    }

    /// <summary>A failure reads "Error: " and its message, and is a failure; a canceled row is not an error.</summary>
    [Fact]
    public void AnErrorStatusCarriesItsMessage()
    {
        var failed = BatchDumpStatus.Error("The file is locked.");

        Assert.Equal("Error: The file is locked.", failed);
        Assert.Equal(BatchDumpStatusKind.Failed, BatchDumpStatus.KindOf(failed));
        Assert.NotEqual(BatchDumpStatusKind.Failed, BatchDumpStatus.KindOf(BatchDumpStatus.Canceled));
    }

    /// <summary>
    ///     A dump's files go to one folder under the output folder, named after the dump with invalid characters
    ///     replaced; the batch passes its output folder and finds the dump's files there. Near miss: the folder
    ///     named twice (output\xex23\xex23), as the batch used to write it.
    /// </summary>
    [Fact]
    public void ADumpsFilesGoToOneFolderNamedAfterIt()
    {
        var output = Path.Combine("out", "batch");

        Assert.Equal(Path.Combine(output, "xex23 (copy)"),
            MinidumpExtractor.OutputFolderFor(output, Path.Combine("dumps", "xex23 (copy).dmp")));
        Assert.Equal(Path.Combine(output, "a_b"), MinidumpExtractor.OutputFolderFor(output, "a?b.dmp"));
    }
}
