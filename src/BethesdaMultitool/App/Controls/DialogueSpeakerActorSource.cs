using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Orchestration;
using BethesdaMultitool.Core.Semantic.LoadOrder;
using BethesdaMultitool.Localization;
using Slfx77.Multitool.Core.Browsing;
using Slfx77.Multitool.Core.Lifetime;

namespace BethesdaMultitool;

/// <summary>
///     The Fallout 3 and New Vegas speaker preview's actor source for one selected load order: the asset sources and
///     the actor service the Actors tab builds from the same selection (AssetSourceDiscovery.Discover, then
///     NpcBrowserWorkflowService.CreateFromSelectedViewAsync). It starts when a response row is selected, beside the
///     voice-file search and the audio read, and every later response of the same selection reuses it. Before it, every
///     response built its own after the audio was open and disposed it after one scene: New Vegas, Arcade Gannon, host
///     log of 2026-12-09, the appearance index alone took 2.9 s of the 11.3 s before the speaker was drawn.
///     <para>
///         Owned on the UI thread. A preparation borrows the service through <see cref="Lease" /> and returns it when
///         its scene is composed. Another source, selection, plugin or data folder, or the control's disposal, retires
///         the build: it is canceled, every borrower leaves, and only then is the service disposed. A build that failed
///         or found no actors is started again by the next response.
///     </para>
/// </summary>
internal sealed class DialogueSpeakerActorSource
{
    private readonly RetiredResourceDisposal _retirements = new();
    private Build? _current;

    /// <summary>Starts the build for this selection unless the current build already serves it.</summary>
    /// <param name="snapshot">The Explore source the speaker preview reads under.</param>
    /// <param name="selection">The selected load order the actors come from.</param>
    /// <param name="primaryPath">The opened plugin.</param>
    /// <param name="dataDirectory">The configured data folder, or null for the plugin's own.</param>
    /// <param name="track">The control's source-work tracker, so disposal drains the build and its retirement.</param>
    /// <param name="lifetime">The control's lifetime.</param>
    internal void Request(BrowserSnapshot snapshot, LoadOrderSelectionView selection, string primaryPath,
        string? dataDirectory, Func<Func<Task>, Task> track, CancellationToken lifetime)
    {
        if (_current is { } current && current.Serves(snapshot, selection, primaryPath, dataDirectory) &&
            !current.Failed)
        {
            return;
        }

        Retire(track);
        var build = new Build(snapshot, selection, primaryPath, dataDirectory, lifetime);
        _current = build;
        build.Work = BuildAsync(build);
        // Observed here as well, so a build no response waited for never faults unobserved.
        _ = track(() => ObserveAsync(build.Work));
    }

    /// <summary>
    ///     Waits for this selection's service and lends it to one preparation. Canceling the preparation stops only the
    ///     wait: the build goes on for the next response.
    /// </summary>
    /// <returns>The lease; dispose it once the scene is composed.</returns>
    /// <exception cref="OperationCanceledException">
    ///     The preparation or the build was canceled, or the build retired.
    /// </exception>
    /// <exception cref="InvalidOperationException">The selection has no actor source.</exception>
    internal async Task<Lease> BorrowAsync(BrowserSnapshot snapshot, LoadOrderSelectionView selection,
        string primaryPath, string? dataDirectory, Func<Func<Task>, Task> track, CancellationToken lifetime,
        CancellationToken cancellationToken)
    {
        // A preparation already replaced (its row, source or speaker changed while it read the LIP file) must not
        // retire the build that now serves the new selection.
        cancellationToken.ThrowIfCancellationRequested();
        Request(snapshot, selection, primaryPath, dataDirectory, track, lifetime);
        var build = _current!;
        if (!build.Users.TryEnter())
        {
            throw new OperationCanceledException(cancellationToken);
        }

        try
        {
            var (assets, service) = await build.Work.WaitAsync(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            return new Lease(build.Users, assets,
                service ?? throw new InvalidOperationException(Strings.Get("DialogueSpeech_NoActorSource")));
        }
        catch
        {
            build.Users.Exit();
            throw;
        }
    }

    /// <summary>Retires the current build, if any: the source, selection or control is going away.</summary>
    /// <param name="track">The control's source-work tracker.</param>
    internal void Retire(Func<Func<Task>, Task> track)
    {
        if (_current is not { } build)
        {
            return;
        }

        _current = null;
        _ = track(() => RetireAsync(build));
    }

    /// <summary>Reads the same asset sources and builds the same service as the Actors tab, under a lease.</summary>
    private static async Task<(BsaDiscoveryResult Assets, NpcBrowserService? Service)> BuildAsync(Build build)
    {
        var token = build.Cancellation.Token;
        await using var lease = build.Snapshot.AcquireLease();
        var assets = await Task.Run(() => AssetSourceDiscovery.Discover(
            build.DataDirectory is null
                ? build.PrimaryPath
                : Path.Combine(build.DataDirectory, Path.GetFileName(build.PrimaryPath)),
            build.Selection.Order.Entries.Select(entry => entry.Path), includeLooseFiles: true,
            cancellationToken: token), token);
        var service = await NpcBrowserWorkflowService.CreateFromSelectedViewAsync(build.Selection, build.PrimaryPath,
            assets, cancellationToken: token);
        return (assets, service);
    }

    /// <summary>Keeps a build's failure observed; the preparation that borrows reports it.</summary>
    private static async Task ObserveAsync(Task work)
    {
        try
        {
            await work;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            Logger.Instance.Debug("[DialogueAudio] Speaker actor source build ended without a service: {0}",
                exception.Message);
        }
    }

    /// <summary>Cancels the build, waits for every borrower to leave, then disposes the service it made.</summary>
    private async Task RetireAsync(Build build)
    {
        await build.Cancellation.CancelAsync();
        await build.Users.RetireAsync();
        NpcBrowserService? service = null;
        try
        {
            service = (await build.Work).Service;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // A canceled or failed build made no service; ObserveAsync has logged it.
        }

        build.Cancellation.Dispose();
        if (service is null)
        {
            return;
        }

        _retirements.Add(service, "Dialogue speaker actor source");
        try
        {
            _retirements.Dispose();
        }
        catch (Exception exception)
        {
            // The failed service stays in the collection; the next retirement retries it.
            Logger.Instance.Warn("[DialogueAudio] Actor source cleanup remains pending: {0}", exception);
        }
    }

    /// <summary>One build for one source, selection, plugin and data folder.</summary>
    private sealed class Build
    {
        internal Build(BrowserSnapshot snapshot, LoadOrderSelectionView selection, string primaryPath,
            string? dataDirectory, CancellationToken lifetime)
        {
            Snapshot = snapshot;
            Selection = selection;
            PrimaryPath = primaryPath;
            DataDirectory = dataDirectory;
            Cancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime, snapshot.CancellationToken);
        }

        internal BrowserSnapshot Snapshot { get; }
        internal LoadOrderSelectionView Selection { get; }
        internal string PrimaryPath { get; }
        internal string? DataDirectory { get; }
        internal CancellationTokenSource Cancellation { get; }
        internal UserDrain Users { get; } = new();
        internal Task<(BsaDiscoveryResult Assets, NpcBrowserService? Service)> Work { get; set; } = null!;

        /// <summary>A build that failed, was canceled or found no actors is replaced by the next request.</summary>
        internal bool Failed => Work.IsFaulted || Work.IsCanceled ||
                                (Work.IsCompletedSuccessfully && Work.Result.Service is null);

        internal bool Serves(BrowserSnapshot snapshot, LoadOrderSelectionView selection, string primaryPath,
            string? dataDirectory) =>
            ReferenceEquals(Snapshot, snapshot) && ReferenceEquals(Selection, selection) &&
            string.Equals(PrimaryPath, primaryPath, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(DataDirectory, dataDirectory, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>One preparation's use of the service; disposing it lets a retiring build release the service.</summary>
    internal sealed class Lease : IDisposable
    {
        private UserDrain? _users;

        internal Lease(UserDrain users, BsaDiscoveryResult assets, NpcBrowserService service)
        {
            _users = users;
            Assets = assets;
            Service = service;
        }

        internal BsaDiscoveryResult Assets { get; }
        internal NpcBrowserService Service { get; }

        public void Dispose() => Interlocked.Exchange(ref _users, null)?.Exit();
    }
}
