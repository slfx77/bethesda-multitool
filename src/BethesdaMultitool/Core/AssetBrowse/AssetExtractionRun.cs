using Slfx77.Multitool.Core.Documents;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     The rows and counts of one Assets extraction while it runs, from the selection's paths
///     (<see cref="AssetSelectionExtraction.RunAsync" />): one Waiting row per selection up front; a selection turns
///     Working when the extraction starts it (<see cref="Start" />) and Done or Failed with its result
///     (<see cref="Finish" />). A recursive archive's members, which are not in the selection, get rows of their own
///     below their archive as their results arrive (<see cref="Add" />); the archive itself ends when the next selection
///     starts or the run ends (<see cref="End" />).
///     <para>
///         <see cref="Percent" /> counts the selections, not their members: a selected archive counts once, when its
///         members ended. <see cref="Succeeded" />, <see cref="Failed" /> and <see cref="WithNotes" /> count the results,
///         members included. Not thread-safe: one owner feeds it the starts and results in the order they were made.
///     </para>
/// </summary>
internal sealed class AssetExtractionRun
{
    private readonly AssetExtractionRunRow[] _selections;
    private readonly List<AssetExtractionRunRow> _rows;
    private int _working = -1;
    private int _membersBefore;
    private int _workingMembers;

    /// <summary>Makes one Waiting row per selection, in the selection's order.</summary>
    /// <param name="selections">The selected files' paths as the results name them.</param>
    /// <param name="verbose">Whether Verbose output is on (<see cref="AssetExtractionRunRow.Detail" />).</param>
    /// <param name="sourceRoot">The opened source's full path, or null.</param>
    /// <exception cref="ArgumentNullException">The selections are null.</exception>
    internal AssetExtractionRun(IReadOnlyList<string> selections, bool verbose, string? sourceRoot)
    {
        ArgumentNullException.ThrowIfNull(selections);
        _selections = new AssetExtractionRunRow[selections.Count];
        for (var index = 0; index < _selections.Length; index++)
        {
            _selections[index] = new AssetExtractionRunRow(selections[index], index, false);
        }

        _rows = [.. _selections];
        Verbose = verbose;
        SourceRoot = sourceRoot;
    }

    /// <summary>Every row in display order: each selection followed by its archive members.</summary>
    internal IReadOnlyList<AssetExtractionRunRow> Rows => _rows;

    /// <summary>Whether a written row shows its output path rather than "Extracted".</summary>
    internal bool Verbose { get; }

    /// <summary>The opened source's full path, inside which a failure's local paths are named, or null.</summary>
    internal string? SourceRoot { get; }

    /// <summary>How many selections there are.</summary>
    internal int Total => _selections.Length;

    /// <summary>How many selections ended, written or failed.</summary>
    internal int Completed { get; private set; }

    /// <summary>The part of the selections that ended, from 0 to 1; 1 for an empty run.</summary>
    internal double Percent => Total == 0 ? 1 : (double)Completed / Total;

    /// <summary>How many results were written, members included.</summary>
    internal int Succeeded { get; private set; }

    /// <summary>How many results failed, members included.</summary>
    internal int Failed { get; private set; }

    /// <summary>How many written results carry a note.</summary>
    internal int WithNotes { get; private set; }

    /// <summary>A row's outcome under this run's Verbose output and source (<see cref="AssetExtractionRunRow.Detail" />).</summary>
    /// <param name="row">A row of this run.</param>
    /// <returns>The text, or null while the row has not ended.</returns>
    internal DocumentText? DetailOf(AssetExtractionRunRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return row.Detail(Verbose, SourceRoot);
    }

    /// <summary>
    ///     The extraction starts a selection: the one working before it ends (<see cref="End" />'s rule) and this one
    ///     turns Working. An index outside the selections, or not after the working one, changes nothing.
    /// </summary>
    /// <param name="selection">The selection's index.</param>
    /// <returns>The rows that changed in place.</returns>
    internal IReadOnlyList<AssetExtractionRunRow> Start(int selection)
    {
        if (selection < 0 || selection >= _selections.Length || selection <= _working)
        {
            return [];
        }

        var changed = new List<AssetExtractionRunRow>(2);
        if (EndWorking(true) is { } ended)
        {
            changed.Add(ended);
        }

        _working = selection;
        var row = _selections[selection];
        row.Start();
        changed.Add(row);
        return changed;
    }

    /// <summary>
    ///     A result arrives: the working selection's own result ends its row; any other result is a member of the working
    ///     archive and gets a row (<see cref="Add" />). With no selection working, a Waiting selection of that path takes
    ///     it.
    /// </summary>
    /// <param name="result">The result.</param>
    /// <returns>The row, and the index it was inserted at in <see cref="Rows" />, or -1 when it changed in place.</returns>
    /// <exception cref="ArgumentNullException">The result is null.</exception>
    internal (AssetExtractionRunRow Row, int InsertedAt) Finish(AssetExportResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        var own = _working >= 0
            ? !_selections[_working].HasResult && SamePath(_selections[_working].VirtualPath, result.VirtualPath)
                ? _selections[_working]
                : null
            : Array.Find(_selections, row => row.State == AssetExtractionRowState.Waiting &&
                                             SamePath(row.VirtualPath, result.VirtualPath));
        if (own is null)
        {
            return Add(result);
        }

        // A selection has one result at most: its row had none, so it was not counted as ended yet.
        own.Finish(result);
        Count(result);
        Completed++;
        return (own, -1);
    }

    /// <summary>
    ///     A result that is no selection's own: a member of the working archive, inserted after the archive's row and
    ///     the members before it. With no selection working it goes last.
    /// </summary>
    /// <param name="result">The member's result.</param>
    /// <returns>The new row and the index it was inserted at in <see cref="Rows" />.</returns>
    /// <exception cref="ArgumentNullException">The result is null.</exception>
    internal (AssetExtractionRunRow Row, int InsertedAt) Add(AssetExportResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        var row = new AssetExtractionRunRow(result.VirtualPath, _working, true);
        row.Finish(result);
        Count(result);
        int at;
        if (_working < 0)
        {
            // After every selection, so no selection's place moves.
            at = _rows.Count;
        }
        else
        {
            // The working selection's row is at _working + _membersBefore; its members follow it in arrival order.
            at = _working + _membersBefore + 1 + _workingMembers;
            _workingMembers++;
        }

        _rows.Insert(at, row);
        return (row, at);
    }

    /// <summary>
    ///     The run ended: the working selection ends as written when the run completed (a selected archive whose
    ///     members ended), else it waits again, since the run stopped while it worked.
    /// </summary>
    /// <param name="completed">Whether every selection was extracted, else the run was cancelled or failed.</param>
    /// <returns>The row that changed, or null.</returns>
    internal AssetExtractionRunRow? End(bool completed) => EndWorking(completed);

    /// <summary>Ends the working selection, if any, and moves its members into the count before the next one.</summary>
    /// <param name="completed">Whether it ended as written, else it waits again.</param>
    /// <returns>The row that changed, or null when none was working or it already had its result.</returns>
    private AssetExtractionRunRow? EndWorking(bool completed)
    {
        if (_working < 0)
        {
            return null;
        }

        var row = _selections[_working];
        _membersBefore += _workingMembers;
        _workingMembers = 0;
        if (row.State != AssetExtractionRowState.Working)
        {
            return null;
        }

        if (completed)
        {
            row.EndExpanded();
            Completed++;
        }
        else
        {
            row.Stop();
        }

        return row;
    }

    /// <summary>Adds a result to the counts.</summary>
    /// <param name="result">The result.</param>
    private void Count(AssetExportResult result)
    {
        if (!result.Success)
        {
            Failed++;
        }
        else
        {
            Succeeded++;
            if (result.Note is not null)
            {
                WithNotes++;
            }
        }
    }

    /// <summary>Whether two paths name the same file, whatever their separators and case.</summary>
    private static bool SamePath(string left, string right) =>
        string.Equals(left.Replace('\\', '/').Trim('/'), right.Replace('\\', '/').Trim('/'),
            StringComparison.OrdinalIgnoreCase);
}
