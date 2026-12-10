using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Concurrency;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Orchestration;
using Slfx77.Multitool.Core.Browsing;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool;

/// <summary>
///     Runs the header census (<see cref="AssetConsoleFormatCensus" />) of the Assets pane's attached source and
///     publishes it to the Details view's Format column and to Select console files.
///     <para>
///         A collaborator of <see cref="AssetBrowserTab" />: the gallery's AttachGallerySource hands it each source
///         (<see cref="Attach" />) and ClearGallerySource forgets it (<see cref="Clear" />); nothing else starts or stops
///         a census. One census runs per attached source, at most once to its end: it starts when a source whose columns
///         include Format (it holds a NIF model or a DDX texture) is attached, in either view, and again only when Select
///         console files asks after a failed one (<see cref="RequestAsync" />). It runs off the UI thread under a lease of
///         the source's snapshot, so the source is not released while it reads, and stops when the source changes, when
///         the snapshot retires or when the tab closes.
///     </para>
///     <para>
///         The finished census is published on the UI thread, only while its source is still attached: the made tiles
///         receive their values (<see cref="AssetGalleryItem.SetFormat" />), a tile made later reads them when it is
///         created (<see cref="FormatOf" />), and the gallery's order reads them through <see cref="FormatTexts" />.
///         Progress is reported every <see cref="AssetConsoleFormatCensus.ProgressStep" /> files, never lower than a
///         count already reported. A census that fails is reported once; it ran no further and publishes nothing.
///     </para>
///     <para>
///         The default checks (<see cref="AssetConsoleDefaultChecks" />): from the attach on, the presenter watches the
///         source's checks (its Changed event). When the census ends it stops watching, so the checks it hands on are
///         not taken for the person's, and decides once: nothing while any file is checked or after any check changed
///         since the attach, else every console model and DDX texture of the whole source. AssetConsoleChecks takes that
///         set (<see cref="TakeDefaultChecks" />) when the census is published.
///     </para>
///     <para>Use on the UI thread.</para>
/// </summary>
internal sealed class AssetConsoleFormatPresenter : IDisposable
{
    private readonly Func<IEnumerable<AssetGalleryItem>> _madeTiles;
    private readonly LatestOnlyJob _job = new();
    private AssetTreeSelection? _attached;
    private bool _hasCandidates;
    private AssetConsoleFormatCensus? _census;
    private Task? _running;
    private WorkProgress _reported;
    private AssetCheckSelection<AssetNode>? _watchedChecks;
    private bool _touched;
    private IReadOnlyList<AssetNode> _defaultChecks = [];
    private bool _disposed;

    /// <summary>Starts nothing until a source is attached.</summary>
    /// <param name="madeTiles">The gallery's made tiles, read on the UI thread when a census is published.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    internal AssetConsoleFormatPresenter(Func<IEnumerable<AssetGalleryItem>> madeTiles)
    {
        ArgumentNullException.ThrowIfNull(madeTiles);
        _madeTiles = madeTiles;
    }

    /// <summary>Raised on the UI thread with the files read so far of the attached source's running census.</summary>
    internal event EventHandler<WorkProgress>? Progressed;

    /// <summary>Raised on the UI thread after the attached source's census is published to the gallery.</summary>
    internal event EventHandler<AssetConsoleFormatCensus>? Published;

    /// <summary>Raised on the UI thread when the attached source's census failed; its reason is already logged.</summary>
    internal event EventHandler<Exception>? Failed;

    /// <summary>Raised on the UI thread after a source is attached or forgotten.</summary>
    internal event EventHandler? SourceChanged;

    /// <summary>Whether the attached source's tree holds a NIF model or a DDX texture (its columns include Format).</summary>
    internal bool HasCandidates => _hasCandidates;

    /// <summary>Whether the attached source's census is reading.</summary>
    internal bool IsReading => _running is { IsCompleted: false };

    /// <summary>
    ///     Takes the source the gallery now lists, forgetting any other, watches its checks for the default checks and
    ///     starts its census when it holds a NIF model or a DDX texture. Attaching the same selection again keeps its
    ///     census and what was watched.
    /// </summary>
    /// <param name="selection">The attached source's selection owner, already prepared (its checks exist).</param>
    internal void Attach(AssetTreeSelection selection)
    {
        ArgumentNullException.ThrowIfNull(selection);
        if (_disposed || ReferenceEquals(_attached, selection))
        {
            return;
        }

        Forget();
        _attached = selection;
        _hasCandidates = selection.SourceColumns.Contains(AssetGalleryColumn.Format);
        SourceChanged?.Invoke(this, EventArgs.Empty);
        if (!_hasCandidates)
        {
            return;
        }

        // Any check changed from here on means the person has had a say, and the default checks do not run.
        _watchedChecks = selection.Checks;
        _watchedChecks.Changed += ChecksChanged;
        Start(selection);
    }

    /// <summary>Stops the attached source's census and forgets the source and anything published for it.</summary>
    internal void Clear()
    {
        var had = _attached is not null;
        Forget();
        if (had && !_disposed)
        {
            SourceChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>
    ///     The census of the attached source for Select console files: the published one, else the one running, else a
    ///     new one, waited for to its end.
    /// </summary>
    /// <param name="selection">The selection the command acts on.</param>
    /// <returns>The census, or null when the selection is no longer attached, holds no candidate, or its census failed.</returns>
    internal async Task<AssetConsoleFormatCensus?> RequestAsync(AssetTreeSelection selection)
    {
        ArgumentNullException.ThrowIfNull(selection);
        if (_disposed || !ReferenceEquals(_attached, selection) || !_hasCandidates)
        {
            return null;
        }

        if (_census is { } published)
        {
            return published;
        }

        if (!IsReading)
        {
            Start(selection);
        }

        if (_running is { } running)
        {
            await running;
        }

        return !_disposed && ReferenceEquals(_attached, selection) ? _census : null;
    }

    /// <summary>
    ///     The attached source's default checks, decided when its census ended (<see cref="AssetConsoleDefaultChecks" />),
    ///     handed over once: a second call, a call before the census ended and a call after the source changed answer
    ///     an empty list.
    /// </summary>
    /// <param name="selection">The selection the census was published for.</param>
    /// <returns>The console models and DDX textures of the whole source in tree order, or an empty list.</returns>
    internal IReadOnlyList<AssetNode> TakeDefaultChecks(AssetTreeSelection selection)
    {
        ArgumentNullException.ThrowIfNull(selection);
        var defaults = !_disposed && ReferenceEquals(_attached, selection) ? _defaultChecks : [];
        _defaultChecks = [];
        return defaults;
    }

    /// <summary>A node's published format, for a tile made after the census was published.</summary>
    /// <param name="node">A listed node.</param>
    /// <returns>Its format, or <see cref="AssetConsoleFormat.None" /> before publication or when it was not read.</returns>
    internal AssetConsoleFormat FormatOf(AssetNode node) => _census?.FormatOf(node) ?? AssetConsoleFormat.None;

    /// <summary>
    ///     The Format cell text of any node under the published census, for an order made off the UI thread: every
    ///     value's text is read from the catalog here, on the UI thread, and the lookup reads only those and the
    ///     immutable census.
    /// </summary>
    /// <param name="catalog">The display catalog the order is made in.</param>
    /// <returns>The lookup, or null before a census is published (every cell is then empty).</returns>
    internal Func<AssetNode, string>? FormatTexts(IStringCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        if (_census is not { } census)
        {
            return null;
        }

        var texts = Enum.GetValues<AssetConsoleFormat>()
            .ToDictionary(format => format, format => AssetConsoleFormats.Text(format, catalog));
        return node => texts[census.FormatOf(node)];
    }

    /// <summary>Stops a running census and the watch of the checks; nothing is published afterwards.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _job.Dispose();
        StopWatchingChecks();
        _attached = null;
        _census = null;
        _defaultChecks = [];
        Progressed = null;
        Published = null;
        Failed = null;
        SourceChanged = null;
    }

    /// <summary>Starts one census of the selection's source, replacing any earlier run.</summary>
    /// <param name="selection">The attached selection.</param>
    private void Start(AssetTreeSelection selection)
    {
        var snapshot = selection.Snapshot;
        if (snapshot.CancellationToken.IsCancellationRequested)
        {
            return;
        }

        _reported = default;
        _running = RunAsync(selection, snapshot);
    }

    /// <summary>
    ///     Reads the census off the UI thread under a lease of the snapshot, then publishes it or reports its failure,
    ///     only while the selection is still attached.
    /// </summary>
    /// <param name="selection">The attached selection.</param>
    /// <param name="snapshot">Its source snapshot.</param>
    /// <returns>Completion after the run was published, reported or dropped and the lease released.</returns>
    private async Task RunAsync(AssetTreeSelection selection, BrowserSnapshot snapshot)
    {
        BrowserLease lease;
        try
        {
            lease = snapshot.AcquireLease();
        }
        catch (InvalidOperationException)
        {
            // The snapshot was replaced before the census started: there is nothing to read.
            return;
        }

        await using (lease)
        {
            // Made here, on the UI thread, so each report is posted back to it.
            var progress = new Progress<WorkProgress>(value => Report(selection, value));
            var session = selection.Session;
            try
            {
                await _job.RunAsync(token => Read(session, snapshot, progress, token),
                    outcome => Apply(selection, outcome));
            }
            catch (Exception failure) when (failure is not OutOfMemoryException)
            {
                // Nothing awaits a census the Details view started, so a failure outside the reads ends here.
                Logger.Instance.Warn("[AssetConsoleFormatPresenter] The header census of {0} failed: {1}",
                    session.SourcePath, failure.Message);
                if (!_disposed && ReferenceEquals(_attached, selection))
                {
                    Failed?.Invoke(this, failure);
                }
            }
        }
    }

    /// <summary>The census, or the failure that stopped it; a cancellation propagates and publishes nothing.</summary>
    /// <param name="session">The source.</param>
    /// <param name="snapshot">The source snapshot, whose retirement stops the reads.</param>
    /// <param name="progress">The UI thread's progress.</param>
    /// <param name="token">The job's token.</param>
    /// <returns>The outcome.</returns>
    private static CensusOutcome Read(AssetBrowseSession session, BrowserSnapshot snapshot,
        IProgress<WorkProgress> progress, CancellationToken token)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(token, snapshot.CancellationToken);
        try
        {
            return new CensusOutcome(AssetConsoleFormatCensus.Run(session, progress, stop.Token), null);
        }
        catch (OperationCanceledException stopped) when (!stop.IsCancellationRequested &&
                                                         stopped.InnerException is { } failure)
        {
            // The census logged its failure and ended as a cancellation; nothing cancelled it.
            return new CensusOutcome(null, failure);
        }
    }

    /// <summary>Shows a progress report of the attached source's running census, never a lower count than before.</summary>
    /// <param name="selection">The selection the run belongs to.</param>
    /// <param name="value">The files read and the total.</param>
    private void Report(AssetTreeSelection selection, WorkProgress value)
    {
        if (_disposed || !ReferenceEquals(_attached, selection) || _census is not null ||
            value.Completed < _reported.Completed)
        {
            return;
        }

        _reported = value;
        Progressed?.Invoke(this, value);
    }

    /// <summary>Publishes a finished census to the made tiles and the gallery, or reports its failure.</summary>
    /// <param name="selection">The selection the run belongs to.</param>
    /// <param name="outcome">The census or its failure.</param>
    private void Apply(AssetTreeSelection selection, CensusOutcome outcome)
    {
        if (_disposed || !ReferenceEquals(_attached, selection))
        {
            return;
        }

        if (outcome.Census is not { } census)
        {
            Failed?.Invoke(this, outcome.Failure!);
            return;
        }

        _census = census;
        foreach (var tile in _madeTiles())
        {
            tile.SetFormat(census.FormatOf(tile.Node));
        }

        _defaultChecks = DecideDefaultChecks(selection, census);
        Published?.Invoke(this, census);
    }

    /// <summary>
    ///     Decides the source's default checks once, when its census ended: the watch of the checks stops first, so
    ///     the checks handed on are not taken for the person's; then nothing while any file is checked or after any
    ///     check changed since the attach, else the whole source's console models and DDX textures.
    /// </summary>
    /// <param name="selection">The attached selection.</param>
    /// <param name="census">Its finished census.</param>
    /// <returns>The files to check, or an empty list.</returns>
    private IReadOnlyList<AssetNode> DecideDefaultChecks(AssetTreeSelection selection, AssetConsoleFormatCensus census)
    {
        StopWatchingChecks();
        return AssetConsoleDefaultChecks.Decide(census, census.Candidates, selection.Checks.SelectedCount, _touched);
    }

    /// <summary>Records that a check of the attached source changed since it was attached.</summary>
    /// <param name="sender">The attached source's checks.</param>
    /// <param name="args">The committed change.</param>
    private void ChecksChanged(object? sender, AssetChecksChangedEventArgs<AssetNode> args) => _touched = true;

    /// <summary>Stops watching the attached source's checks.</summary>
    private void StopWatchingChecks()
    {
        if (_watchedChecks is { } checks)
        {
            checks.Changed -= ChecksChanged;
            _watchedChecks = null;
        }
    }

    /// <summary>Cancels the running census, stops watching the source's checks and forgets the source.</summary>
    private void Forget()
    {
        _job.Cancel();
        StopWatchingChecks();
        _attached = null;
        _hasCandidates = false;
        _census = null;
        _running = null;
        _reported = default;
        _touched = false;
        _defaultChecks = [];
    }

    /// <summary>A finished census, or the failure that stopped one.</summary>
    /// <param name="Census">The census, or null when it failed.</param>
    /// <param name="Failure">Why it stopped, or null when it finished.</param>
    private sealed record CensusOutcome(AssetConsoleFormatCensus? Census, Exception? Failure);
}
