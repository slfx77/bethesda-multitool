using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Orchestration;
using BethesdaMultitool.Core.Vfs;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Slfx77.Multitool.Core.Browsing;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool;

/// <summary>
///     Select console files, the source's default console checks and the census line under the Assets commands.
///     <para>
///         The command (<see cref="SelectConsoleFilesAsync" />) waits for the source's header census
///         (<see cref="AssetConsoleFormatPresenter.RequestAsync" />), then REPLACES the checks: it clears them and checks
///         the console models and DDX textures among the rows it was given (<see cref="AssetConsoleSelection" />), so
///         afterwards exactly those are checked. It then turns on their conversion
///         (<see cref="AssetExtractionSettingsPane.TurnOnConsoleConversion" />) and opens the extraction settings page,
///         so the person sees what will run. A second click while the census reads is ignored.
///     </para>
///     <para>
///         The default checks (<see cref="CheckByDefault" />), as Model Tools and the DDX page checked the convertible
///         files after their scan: when a source's census is published and no command waits for it, the presenter hands
///         over the source's default set (<see cref="AssetConsoleFormatPresenter.TakeDefaultChecks" />: every console
///         model and DDX texture of the whole source, only while nothing is checked and no check changed since the
///         source was attached). They are checked and their conversion turned on with the command's rule, but the
///         settings page is not opened: the person did not ask. The line says what was checked and, when it happened,
///         that Convert meshes was turned off.
///     </para>
///     <para>
///         The census's reading progress goes to the window's status line (<see cref="ShowProgress" />), as all work in
///         progress does: it changes every <see cref="AssetConsoleFormatCensus.ProgressStep" /> files. Its result is a
///         part of the page's one status line (<see cref="ShortStatus" /> in the line, <see cref="WholeStatus" /> in its
///         tooltip), set once when the census or the command ends, never during it: the census's counts (over the whole
///         source, or over the command's rows), then what the command checked. A failure's text names local paths inside
///         the opened source (<see cref="SourcePathDisplay.Shorten(string, string?)" />). SelectConsoleButton is shown
///         only while the attached source's columns include Format, and hidden once its census finds nothing in console
///         form.
///     </para>
///     <para>
///         A collaborator of <see cref="AssetBrowserTab" />, which creates it with its named controls after the census
///         presenter and the extraction settings page. Use on the UI thread.
///     </para>
/// </summary>
internal sealed class AssetConsoleChecks
{
    private const string FailedKey = "AssetConsole_Failed";

    private readonly AssetConsoleFormatPresenter _formats;
    private readonly AssetExtractionSettingsPane _extraction;
    private readonly Func<AssetTreeSelection?> _currentSelection;
    private bool _waiting;
    private bool _progressShown;
    private Func<IStringCatalog, string?>? _short;
    private Func<IStringCatalog, string>? _whole;

    /// <summary>Follows the census presenter's source, progress and results; changes no control until they arrive.</summary>
    /// <param name="formats">The Assets pane's census presenter.</param>
    /// <param name="extraction">The extraction settings page, whose conversion options the command turns on.</param>
    /// <param name="currentSelection">The pane's current-source selection owner, or null while none is attached.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    internal AssetConsoleChecks(AssetConsoleFormatPresenter formats, AssetExtractionSettingsPane extraction,
        Func<AssetTreeSelection?> currentSelection)
    {
        ArgumentNullException.ThrowIfNull(formats);
        ArgumentNullException.ThrowIfNull(extraction);
        ArgumentNullException.ThrowIfNull(currentSelection);
        _formats = formats;
        _extraction = extraction;
        _currentSelection = currentSelection;
        formats.SourceChanged += FormatsSourceChanged;
        formats.Progressed += FormatsProgressed;
        formats.Published += FormatsPublished;
        formats.Failed += FormatsFailed;
    }

    // The pane's named control, under its name in AssetBrowserTab.xaml and required at creation.
    internal required Button SelectConsoleButton { get; init; }

    /// <summary>Shows how many headers the census has read on the window's status line, or clears it with null.</summary>
    internal required Action<WorkProgress?> ShowProgress { get; init; }

    /// <summary>Tells the page that the census part of its status line changed (<see cref="ShortStatus" />).</summary>
    internal required Action StatusChanged { get; init; }

    /// <summary>The census part of the page's status line, in short; null while it shows none.</summary>
    /// <param name="catalog">The display catalog.</param>
    /// <returns>The short text, or null.</returns>
    internal string? ShortStatus(IStringCatalog catalog) => _short?.Invoke(catalog);

    /// <summary>The census part of the status line's tooltip, as whole sentences; null while it shows none.</summary>
    /// <param name="catalog">The display catalog.</param>
    /// <returns>The whole text, or null.</returns>
    internal string? WholeStatus(IStringCatalog catalog) => _whole?.Invoke(catalog);

    /// <summary>
    ///     Select console files: waits for the census, then checks exactly the console files among the rows, turns on
    ///     their conversion and opens the extraction settings page.
    /// </summary>
    /// <param name="selection">The current source's selection owner.</param>
    /// <param name="shown">The files the gallery shows while its search or type filter narrows it; null for the whole source.</param>
    /// <returns>Completion; a failure is shown on the census line, never thrown.</returns>
    internal async Task SelectConsoleFilesAsync(AssetTreeSelection selection, IReadOnlyList<AssetNode>? shown)
    {
        ArgumentNullException.ThrowIfNull(selection);
        if (_waiting)
        {
            return;
        }

        _waiting = true;
        try
        {
            var census = await _formats.RequestAsync(selection);
            if (census is null || !ReferenceEquals(_currentSelection(), selection))
            {
                // A failed census already showed its reason; a source that changed meanwhile is not checked.
                return;
            }

            Check(selection, shown ?? census.Candidates, census);
        }
        catch (Exception failure) when (failure is not OutOfMemoryException)
        {
            Logger.Instance.Warn("[AssetConsoleChecks] Select console files failed for {0}: {1}",
                selection.Session.SourcePath, failure.Message);
            ShowFailure(failure, selection.Session.SourcePath);
        }
        finally
        {
            _waiting = false;
        }
    }

    /// <summary>Replaces the checks with the console files among the rows, turns on their conversion and reports.</summary>
    /// <param name="selection">The current source's selection owner.</param>
    /// <param name="rows">The rows the command acts on.</param>
    /// <param name="census">The source's census.</param>
    private void Check(AssetTreeSelection selection, IReadOnlyList<AssetNode> rows, AssetConsoleFormatCensus census)
    {
        var snapshot = selection.Checks.Snapshot;
        var checkable = rows.Where(selection.Checks.ContainsNode).ToArray();
        var picked = AssetConsoleSelection.Pick(checkable, census);
        // Select visible keeps the other files' checks; this command replaces them, so earlier checks of other files are gone.
        selection.Checks.Clear(snapshot);
        var meshesTurnedOff = false;
        if (picked.Picks.Count > 0)
        {
            selection.Checks.Apply(snapshot,
                picked.Picks.Select(node => new AssetCheckChange<AssetNode>(node, true)).ToArray());
            meshesTurnedOff = _extraction.TurnOnConsoleConversion(picked.AnyNif, picked.AnyDdx);
            _extraction.SetExtractionPage(true);
        }

        var summary = AssetConsoleCensusSummary.Of(census, checkable);
        var count = picked.Picks.Count;
        ShowLine(summary, count == 0, catalog => Line(catalog, summary, count, meshesTurnedOff, false));
    }

    /// <summary>Shows the command's button for a source with NIF models or DDX textures and clears the old source's lines.</summary>
    private void FormatsSourceChanged(object? sender, EventArgs args)
    {
        SelectConsoleButton.Visibility = _formats.HasCandidates ? Visibility.Visible : Visibility.Collapsed;
        HideProgress();
        _short = null;
        _whole = null;
        StatusChanged();
    }

    /// <summary>Shows how many headers the running census has read.</summary>
    private void FormatsProgressed(object? sender, WorkProgress progress)
    {
        _progressShown = true;
        ShowProgress(progress);
    }

    /// <summary>
    ///     Ends the progress and, when no command waits for this census (the command reports its own line), checks the
    ///     source's default set when there is one, and shows the whole source's counts. A source with nothing in console
    ///     form (a PC source) shows no counts and loses the console command.
    /// </summary>
    private void FormatsPublished(object? sender, AssetConsoleFormatCensus census)
    {
        HideProgress();
        if (_waiting)
        {
            return;
        }

        var summary = AssetConsoleCensusSummary.Of(census, census.Candidates);
        if (_currentSelection() is { } selection && _formats.TakeDefaultChecks(selection) is { Count: > 0 } defaults)
        {
            CheckByDefault(selection, defaults, census, summary);
            return;
        }

        if (summary.NothingInConsoleForm)
        {
            SelectConsoleButton.Visibility = Visibility.Collapsed;
            return;
        }

        ShowLine(summary, false, catalog => Line(catalog, summary, null, false, false));
    }

    /// <summary>
    ///     Checks the source's default set (nothing is checked yet, so nothing is cleared) and turns on its conversion
    ///     with the command's rule. The settings page stays as it is: the person did not ask for it.
    /// </summary>
    /// <param name="selection">The current source's selection owner, with no file checked.</param>
    /// <param name="defaults">The source's console models and DDX textures in tree order.</param>
    /// <param name="census">The source's census.</param>
    /// <param name="summary">The whole source's counts.</param>
    private void CheckByDefault(AssetTreeSelection selection, IReadOnlyList<AssetNode> defaults,
        AssetConsoleFormatCensus census, AssetConsoleCensusSummary summary)
    {
        var picked = AssetConsoleSelection.Pick(defaults.Where(selection.Checks.ContainsNode), census);
        var meshesTurnedOff = false;
        if (picked.Picks.Count > 0)
        {
            selection.Checks.Apply(selection.Checks.Snapshot,
                picked.Picks.Select(node => new AssetCheckChange<AssetNode>(node, true)).ToArray());
            meshesTurnedOff = _extraction.TurnOnConsoleConversion(picked.AnyNif, picked.AnyDdx);
        }

        int? count = picked.Picks.Count > 0 ? picked.Picks.Count : null;
        ShowLine(summary, false, catalog => Line(catalog, summary, count, meshesTurnedOff, true));
    }

    /// <summary>Ends the progress and shows why the census stopped; the census logged the reason whole.</summary>
    private void FormatsFailed(object? sender, Exception failure)
    {
        HideProgress();
        ShowFailure(failure, _currentSelection()?.Session.SourcePath);
    }

    /// <summary>
    ///     The census line: the counts, the files not read, then what the command or the default checks checked and
    ///     changed.
    /// </summary>
    /// <param name="catalog">The display catalog.</param>
    /// <param name="summary">The counts over the rows.</param>
    /// <param name="checkedCount">How many files were checked; null when nothing was checked by either.</param>
    /// <param name="meshesTurnedOff">Whether Convert meshes was turned off.</param>
    /// <param name="byDefault">Whether the source's default checks were applied, else the command ran.</param>
    /// <returns>The line.</returns>
    private static string Line(IStringCatalog catalog, AssetConsoleCensusSummary summary, int? checkedCount,
        bool meshesTurnedOff, bool byDefault)
    {
        var sentences = new List<string>
        {
            catalog.Format("AssetConsole_Summary", summary.Models, summary.ConsoleModels, summary.DdxTextures,
                summary.Ddx3Xdo, summary.Ddx3Xdr, summary.Ddx3Pzo)
        };
        if (summary.NotRead > 0)
        {
            sentences.Add(catalog.Format("AssetConsole_NotRead", summary.NotRead));
        }

        if (checkedCount is { } count)
        {
            sentences.Add(byDefault ? catalog.Format("AssetConsole_DefaultChecked", count)
                : count > 0 ? catalog.Format("AssetConsole_Checked", count)
                : catalog.GetString("AssetConsole_NoneShown"));
            if (meshesTurnedOff)
            {
                sentences.Add(catalog.GetString("AssetConsole_MeshesToPc"));
            }
        }

        return string.Join(" ", sentences);
    }

    /// <summary>
    ///     Sets the census part of the page's status line once: the counts in short in the line (a command that found no
    ///     console file says so), the whole sentences in its tooltip. The page announces the line's change.
    /// </summary>
    /// <param name="summary">The counts over the rows the line reports.</param>
    /// <param name="noneFound">Whether the command found no console file among its rows.</param>
    /// <param name="whole">The whole sentences in the current display language; they render again when it changes.</param>
    private void ShowLine(AssetConsoleCensusSummary summary, bool noneFound, Func<IStringCatalog, string> whole)
    {
        _short = noneFound
            ? catalog => catalog.GetString("AssetStatus_NoConsoleFiles")
            : catalog => AssetResultsStatus.Census(catalog, summary);
        _whole = whole;
        StatusChanged();
    }

    /// <summary>Shows a failure, its local paths named inside the opened source, in the status line's tooltip.</summary>
    /// <param name="failure">What stopped the census or the command.</param>
    /// <param name="sourcePath">The opened source's full path, or null.</param>
    private void ShowFailure(Exception failure, string? sourcePath)
    {
        var shown = SourcePathDisplay.Shorten(failure.Message, sourcePath);
        _short = catalog => catalog.GetString("AssetStatus_CensusFailed");
        _whole = catalog => catalog.Format(FailedKey, shown);
        StatusChanged();
    }

    /// <summary>Clears the census's progress from the window's status line, when this census put it there.</summary>
    private void HideProgress()
    {
        if (!_progressShown)
        {
            return;
        }

        _progressShown = false;
        ShowProgress(null);
    }
}
