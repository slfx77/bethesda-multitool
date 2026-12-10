using System.Collections.ObjectModel;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Slfx77.Multitool.Core.Documents;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool;

/// <summary>
///     Shows one Assets extraction while it runs: the results table (ExtractionProgressTable), filled up front with a
///     Waiting row per checked file, and the progress bar above the status line (AssetExtractionProgress). The rows'
///     states, outcomes and counts are <see cref="AssetExtractionRun" />'s; this class puts them on screen.
///     <para>
///         A collaborator of <see cref="AssetBrowserTab" />, which creates it with its two named controls. The pane's
///         extraction (ExportSelectedAsync) calls <see cref="Begin" /> before the run starts, hands it each start and
///         result from its 150 ms drain, in the order they were reported, and calls <see cref="End" /> when the run
///         ends. A failure's reason is shown with its local paths named inside the opened source; the log keeps the
///         reason whole. Use on the UI thread.
///     </para>
/// </summary>
internal sealed class AssetExtractionRunView
{
    private readonly Dictionary<AssetExtractionRunRow, ExtractionRow> _shown = new(ReferenceEqualityComparer.Instance);
    private ObservableCollection<ExtractionRow> _rows = [];
    private AssetExtractionRun? _run;

    // The pane's named controls, each under its name in AssetBrowserTab.xaml and required at creation.
    internal required ListView ExtractionProgressTable { get; init; }
    internal required ProgressBar AssetExtractionProgress { get; init; }

    /// <summary>Replaces the table with one Waiting row per checked file and shows the bar at zero.</summary>
    /// <param name="nodes">The checked files, in the order the run extracts them.</param>
    /// <param name="verbose">Whether Verbose output is on.</param>
    /// <param name="sourceRoot">The extracted source's full path, inside which a failure's paths are named.</param>
    /// <returns>The run, for its counts.</returns>
    internal AssetExtractionRun Begin(IReadOnlyList<AssetNode> nodes, bool verbose, string? sourceRoot)
    {
        ArgumentNullException.ThrowIfNull(nodes);
        var run = new AssetExtractionRun(nodes.Select(node => node.VirtualPath).ToArray(), verbose, sourceRoot);
        _run = run;
        _shown.Clear();
        IStringCatalog catalog = Strings.Display;
        var rows = new List<ExtractionRow>(run.Rows.Count);
        foreach (var row in run.Rows)
        {
            rows.Add(Make(run, row, catalog));
        }

        // One new collection rather than one change per row: a selection can hold thousands of files.
        _rows = new ObservableCollection<ExtractionRow>(rows);
        ExtractionProgressTable.ItemsSource = _rows;
        ExtractionProgressTable.Visibility = Visibility.Visible;
        AssetExtractionProgress.Value = 0;
        AssetExtractionProgress.Visibility = Visibility.Visible;
        return run;
    }

    /// <summary>The run started a checked file: the one before it ends and this one shows Working.</summary>
    /// <param name="selection">The file's index in the checked files.</param>
    internal void Start(int selection)
    {
        if (_run is not { } run)
        {
            return;
        }

        IStringCatalog catalog = Strings.Display;
        foreach (var row in run.Start(selection))
        {
            Update(run, row, catalog);
        }
    }

    /// <summary>A result arrived: its row ends, or a recursive archive's member gets a row below its archive.</summary>
    /// <param name="result">The result.</param>
    internal void Finish(AssetExportResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (_run is not { } run)
        {
            return;
        }

        IStringCatalog catalog = Strings.Display;
        var (row, insertedAt) = run.Finish(result);
        if (insertedAt < 0)
        {
            Update(run, row, catalog);
        }
        else
        {
            _rows.Insert(insertedAt, Make(run, row, catalog));
        }

        if (!result.Success && result.Error is { } error &&
            !ReferenceEquals(SourcePathDisplay.Shorten(error, run.SourceRoot), error))
        {
            Logger.Instance.Info("[AssetBrowser] Extraction row shown without its local paths: {0}", error);
        }
    }

    /// <summary>Moves the bar to the run's percent.</summary>
    internal void ShowPercent()
    {
        if (_run is { } run)
        {
            AssetExtractionProgress.Value = run.Percent * AssetExtractionProgress.Maximum;
        }
    }

    /// <summary>
    ///     The run ended: the working file ends (or waits again when the run stopped), and the bar is hidden. The rows
    ///     stay until the next run.
    /// </summary>
    /// <param name="completed">Whether every checked file was extracted, else the run was cancelled or failed.</param>
    internal void End(bool completed)
    {
        if (_run is { } run && run.End(completed) is { } row)
        {
            Update(run, row, Strings.Display);
        }

        ShowPercent();
        AssetExtractionProgress.Visibility = Visibility.Collapsed;
    }

    /// <summary>A new table row for a run row, kept for its later changes.</summary>
    private ExtractionRow Make(AssetExtractionRun run, AssetExtractionRunRow row, IStringCatalog catalog)
    {
        var shown = new ExtractionRow(row.VirtualPath, Resolve(row.StateText, catalog),
            Resolve(run.DetailOf(row), catalog));
        _shown[row] = shown;
        return shown;
    }

    /// <summary>Shows a run row's current texts on its table row.</summary>
    private void Update(AssetExtractionRun run, AssetExtractionRunRow row, IStringCatalog catalog)
    {
        if (_shown.TryGetValue(row, out var shown))
        {
            shown.ShowTexts(Resolve(row.StateText, catalog), Resolve(run.DetailOf(row), catalog));
        }
    }

    private static string? Resolve(DocumentText? text, IStringCatalog catalog) => text?.Resolve(catalog);
}
