using System.Globalization;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Localization;
using Slfx77.Multitool.Core.Documents;
using Slfx77.Multitool.Core.Localization;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     The rows and counts of an Assets extraction while it runs (<see cref="AssetExtractionRun" />): Waiting rows up
///     front, Working at its start, Done or Failed with its result, a recursive archive's members below it, and the
///     percent over the selections.
/// </summary>
public sealed class AssetExtractionRunTests
{
    private static readonly IStringCatalog English = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));

    [Fact]
    public void EverySelectionWaitsUpFront()
    {
        var run = new AssetExtractionRun([@"meshes\a.nif", @"textures\b.dds"], false, null);

        Assert.Equal([@"meshes\a.nif", @"textures\b.dds"], run.Rows.Select(row => row.VirtualPath));
        Assert.All(run.Rows, row => Assert.Equal(AssetExtractionRowState.Waiting, row.State));
        Assert.All(run.Rows, row => Assert.Equal("Waiting", Text(row.StateText)));
        Assert.All(run.Rows, row => Assert.Null(run.DetailOf(row)));
        Assert.Equal((0, 2, 0d), (run.Completed, run.Total, run.Percent));
    }

    /// <summary>Starting the next selection ends nothing that already has its result; the percent follows the results.</summary>
    [Fact]
    public void StartAndFinishMoveTheRowsAndThePercent()
    {
        var run = new AssetExtractionRun([@"meshes\a.nif", @"meshes\b.nif", @"meshes\c.nif", @"meshes\d.nif"], false,
            null);

        var started = run.Start(0);
        Assert.Same(run.Rows[0], Assert.Single(started));
        Assert.Equal("Working", Text(run.Rows[0].StateText));
        var (row, inserted) = run.Finish(Written(@"meshes\a.nif", @"C:\out\meshes\a.nif"));
        Assert.Same(run.Rows[0], row);
        Assert.Equal(-1, inserted);
        Assert.Null(row.StateText);
        Assert.Equal("Extracted", Text(run.DetailOf(row)));
        Assert.Equal(0.25, run.Percent);

        Assert.Same(run.Rows[1], Assert.Single(run.Start(1)));
        run.Finish(new AssetExportResult(@"meshes\b.nif", null, false, "The destination already exists: x"));
        Assert.Equal(AssetExtractionRowState.Failed, run.Rows[1].State);
        Assert.Equal("Failed: The destination already exists: x", Text(run.DetailOf(run.Rows[1])));
        Assert.Equal((2, 1, 1, 0.5), (run.Completed, run.Succeeded, run.Failed, run.Percent));
        Assert.Equal(AssetExtractionRowState.Waiting, run.Rows[2].State);
    }

    /// <summary>
    ///     A selected archive's members get rows below it in arrival order, the next selection's row keeps its place
    ///     after them, and the archive counts once, when the next selection starts. Near miss: members appended after
    ///     every selection, or counted in the percent.
    /// </summary>
    [Fact]
    public void ArchiveMembersGoBelowTheirArchiveAndCountOnce()
    {
        var run = new AssetExtractionRun(["Outer.zip", "loose.txt"], false, null);

        run.Start(0);
        var first = run.Finish(Written("Outer.zip/a.txt", @"C:\out\Outer.zip\a.txt"));
        var second = run.Finish(new AssetExportResult("Outer.zip/b.txt", null, false, "Bad entry"));

        Assert.Equal((1, 2), (first.InsertedAt, second.InsertedAt));
        Assert.True(first.Row.IsMember);
        Assert.Equal(0, first.Row.Selection);
        Assert.Equal(["Outer.zip", "Outer.zip/a.txt", "Outer.zip/b.txt", "loose.txt"],
            run.Rows.Select(row => row.VirtualPath));
        Assert.Equal(0, run.Completed);
        Assert.Equal(AssetExtractionRowState.Working, run.Rows[0].State);

        var changed = run.Start(1);
        Assert.Equal([run.Rows[0], run.Rows[3]], changed);
        Assert.Equal(AssetExtractionRowState.Done, run.Rows[0].State);
        Assert.Null(run.DetailOf(run.Rows[0]));
        Assert.Equal((1, 1, 1, 0.5), (run.Completed, run.Succeeded, run.Failed, run.Percent));

        var third = run.Finish(Written("loose.txt", @"C:\out\loose.txt"));
        Assert.Equal(-1, third.InsertedAt);
        Assert.Same(run.Rows[3], third.Row);
        Assert.Equal(1d, run.Percent);
    }

    /// <summary>A second archive's members go below it, after the first archive's members and its own row.</summary>
    [Fact]
    public void ASecondArchivesMembersGoBelowIt()
    {
        var run = new AssetExtractionRun(["one.bsa", "two.bsa", "three.dds"], false, null);

        run.Start(0);
        run.Finish(Written("one.bsa/x.dds", "x"));
        run.Start(1);
        var member = run.Finish(Written("two.bsa/y.dds", "y"));

        Assert.Equal(3, member.InsertedAt);
        Assert.Equal(["one.bsa", "one.bsa/x.dds", "two.bsa", "two.bsa/y.dds", "three.dds"],
            run.Rows.Select(row => row.VirtualPath));
    }

    /// <summary>A selected archive that failed as a whole after some members ends Failed and counts once.</summary>
    [Fact]
    public void AnArchiveThatFailsAfterItsMembersEndsFailed()
    {
        var run = new AssetExtractionRun(["outer.zip"], false, null);

        run.Start(0);
        run.Finish(Written("outer.zip/a.bin", "a"));
        var own = run.Finish(new AssetExportResult("outer.zip", null, false, "Archive nesting exceeds 16 levels."));

        Assert.Same(run.Rows[0], own.Row);
        Assert.Equal(AssetExtractionRowState.Failed, run.Rows[0].State);
        Assert.Null(run.End(true));
        Assert.Equal((1, 1d), (run.Completed, run.Percent));
    }

    /// <summary>Separators and case do not decide whose result it is (an empty archive reports its normalized path).</summary>
    [Fact]
    public void TheSelectionsOwnResultMatchesWhateverItsSeparators()
    {
        var run = new AssetExtractionRun([@"Data\Empty.BSA"], false, null);

        run.Start(0);
        var own = run.Finish(Written("data/empty.bsa", null));

        Assert.Equal(-1, own.InsertedAt);
        Assert.Single(run.Rows);
    }

    [Fact]
    public void VerboseOutputShowsThePathAndNotesFollowIt()
    {
        var run = new AssetExtractionRun([@"meshes\a.nif", @"meshes\b.nif"], true, null);
        var note = DocumentText.Raw("block 2: 2 nonfinite UV component(s) replaced with zero");

        run.Start(0);
        run.Finish(Written(@"meshes\a.nif", @"C:\out\meshes\a.nif") with { Note = note });
        run.Start(1);
        run.Finish(Written(@"meshes\b.nif", @"C:\out\meshes\b.nif"));

        Assert.Equal(@"C:\out\meshes\a.nif, with notes: block 2: 2 nonfinite UV component(s) replaced with zero",
            Text(run.DetailOf(run.Rows[0])));
        Assert.Equal(@"C:\out\meshes\b.nif", Text(run.DetailOf(run.Rows[1])));
        Assert.Equal((2, 1), (run.Succeeded, run.WithNotes));

        var quiet = new AssetExtractionRun([@"meshes\a.nif"], false, null);
        quiet.Start(0);
        quiet.Finish(Written(@"meshes\a.nif", @"C:\out\meshes\a.nif") with { Note = note });
        Assert.Equal("Extracted, with notes: block 2: 2 nonfinite UV component(s) replaced with zero",
            Text(quiet.DetailOf(quiet.Rows[0])));
    }

    /// <summary>A failure names a local path inside the opened source (SourcePathDisplay), never by its drive path.</summary>
    [Fact]
    public void AFailureNamesItsLocalPathsInsideTheSource()
    {
        var source = Path.Combine(Path.GetTempPath(), "bmt-run-source");
        var run = new AssetExtractionRun(["x.dds"], false, source);

        run.Start(0);
        run.Finish(new AssetExportResult("x.dds", null, false,
            "Could not read " + Path.Combine(source, "textures", "x.dds")));

        var detail = Text(run.DetailOf(run.Rows[0]));
        Assert.StartsWith("Failed: Could not read ", detail, StringComparison.Ordinal);
        Assert.DoesNotContain(Path.GetTempPath(), detail, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>A run that stopped puts its working selection back to Waiting; a completed one ends it.</summary>
    [Fact]
    public void EndStopsOrCompletesTheWorkingSelection()
    {
        var stopped = new AssetExtractionRun(["a.bsa", "b.bsa"], false, null);
        stopped.Start(0);
        Assert.Same(stopped.Rows[0], stopped.End(false));
        Assert.Equal(AssetExtractionRowState.Waiting, stopped.Rows[0].State);
        Assert.Equal(0, stopped.Completed);

        var completed = new AssetExtractionRun(["a.bsa"], false, null);
        completed.Start(0);
        Assert.Same(completed.Rows[0], completed.End(true));
        Assert.Equal((AssetExtractionRowState.Done, 1, 1d),
            (completed.Rows[0].State, completed.Completed, completed.Percent));
    }

    /// <summary>A start out of order or out of range changes nothing.</summary>
    [Fact]
    public void AStartThatIsNotAfterTheWorkingOneChangesNothing()
    {
        var run = new AssetExtractionRun(["a", "b"], false, null);

        run.Start(1);

        Assert.Empty(run.Start(0));
        Assert.Empty(run.Start(1));
        Assert.Empty(run.Start(2));
        Assert.Equal(AssetExtractionRowState.Waiting, run.Rows[0].State);
        Assert.Equal(AssetExtractionRowState.Working, run.Rows[1].State);
    }

    [Fact]
    public void AnEmptyRunIsComplete()
    {
        var run = new AssetExtractionRun([], false, null);

        Assert.Equal((0, 0, 1d), (run.Completed, run.Total, run.Percent));
        Assert.Null(run.End(true));
    }

    private static AssetExportResult Written(string path, string? output) => new(path, output, true, null);

    private static string? Text(DocumentText? text) => text?.Resolve(English);
}
