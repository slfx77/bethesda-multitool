using BethesdaMultitool.Core.Vfs;
using Slfx77.Multitool.Core.Documents;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     One row of an Assets extraction run (<see cref="AssetExtractionRun" />): a selected file, or a member of a
///     selected archive that recursion expanded, with its state and, once it ended, its outcome.
/// </summary>
internal sealed class AssetExtractionRunRow
{
    /// <summary>A waiting row.</summary>
    /// <param name="virtualPath">The path the row shows.</param>
    /// <param name="selection">The index of the selection it belongs to, or -1 for a result outside every selection.</param>
    /// <param name="isMember">Whether it is a member of a selected archive rather than a selection.</param>
    internal AssetExtractionRunRow(string virtualPath, int selection, bool isMember)
    {
        ArgumentNullException.ThrowIfNull(virtualPath);
        VirtualPath = virtualPath;
        Selection = selection;
        IsMember = isMember;
    }

    /// <summary>The path the row shows: the selected file's, or the member's below its archive.</summary>
    internal string VirtualPath { get; }

    /// <summary>The index of the selection the row belongs to, or -1 for a result outside every selection.</summary>
    internal int Selection { get; }

    /// <summary>Whether the row is a member of a selected archive (added when its result arrived).</summary>
    internal bool IsMember { get; }

    /// <summary>Where the row stands.</summary>
    internal AssetExtractionRowState State { get; private set; }

    /// <summary>Whether the row's own result arrived (a selected archive ends without one when its members do).</summary>
    internal bool HasResult { get; private set; }

    /// <summary>The written files, one per line, or null.</summary>
    internal string? OutputPath { get; private set; }

    /// <summary>Why the row failed, as the extraction wrote it, or null.</summary>
    internal string? Error { get; private set; }

    /// <summary>What the person should know about a written row, or null.</summary>
    internal DocumentText? Note { get; private set; }

    /// <summary>The state while the row has not ended (Waiting, Working); null once it has.</summary>
    internal DocumentText? StateText => State switch
    {
        AssetExtractionRowState.Waiting => DocumentText.Resource("AssetExtract_RowWaiting"),
        AssetExtractionRowState.Working => DocumentText.Resource("AssetExtract_RowWorking"),
        _ => null
    };

    /// <summary>
    ///     The outcome of an ended row; null while it has not ended. A written row shows its output path with Verbose
    ///     output on and "Extracted" with it off, its notes after either; a failed row shows "Failed: " and its reason,
    ///     with every local path in it named inside the opened source (<see cref="SourcePathDisplay" />). A selected
    ///     archive that ended with its members shows nothing: its members' rows show their outcomes.
    /// </summary>
    /// <param name="verbose">Whether Verbose output is on.</param>
    /// <param name="sourceRoot">The opened source's full path, or null.</param>
    /// <returns>The text, or null.</returns>
    internal DocumentText? Detail(bool verbose, string? sourceRoot)
    {
        switch (State)
        {
            case AssetExtractionRowState.Done when !HasResult:
                return null;
            case AssetExtractionRowState.Done:
                var written = verbose && !string.IsNullOrEmpty(OutputPath)
                    ? DocumentText.Raw(OutputPath)
                    : DocumentText.Resource("AssetExtract_Written");
                return Note is { } note ? DocumentText.Resource("AssetExtract_RowNotes", written, note) : written;
            case AssetExtractionRowState.Failed:
                return DocumentText.Resource("AssetExtract_RowFailed",
                    DocumentText.Raw(SourcePathDisplay.Shorten(Error ?? string.Empty, sourceRoot)));
            default:
                return null;
        }
    }

    /// <summary>Starts the row.</summary>
    internal void Start() => State = AssetExtractionRowState.Working;

    /// <summary>Puts a row that did not end back to waiting (the run stopped while it worked).</summary>
    internal void Stop() => State = AssetExtractionRowState.Waiting;

    /// <summary>Ends a selected archive whose members ended; its own result never arrives.</summary>
    internal void EndExpanded() => State = AssetExtractionRowState.Done;

    /// <summary>Ends the row with its result.</summary>
    /// <param name="result">The extraction's result for the row.</param>
    internal void Finish(AssetExportResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        HasResult = true;
        State = result.Success ? AssetExtractionRowState.Done : AssetExtractionRowState.Failed;
        OutputPath = result.OutputPath;
        Error = result.Success ? null : result.Error;
        Note = result.Success ? result.Note : null;
    }
}
