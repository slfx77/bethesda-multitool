using System.Security.Cryptography;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Smacker;
using BethesdaMultitool.Core.Formats.Xngine.Flic;
using BethesdaMultitool.Core.Vfs;
using Slfx77.Multitool.Core.Browsing;
using Slfx77.Multitool.Core.Media;
using Slfx77.Multitool.Media.Playback;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>Owns one exact browser occurrence prepared for strict native movie playback, or the reason it was declined.</summary>
/// <remarks>
///     <para>
///         Every movie this build plays takes this route: FLC/CEL, Daggerfall VID, Smacker, Bink and Interplay MVE.
///         <see cref="ClassicDecodedMediaDecoders" /> chooses the strict adapter by content. A strict decline is stated:
///         <see cref="StrictDeclineReason" /> carries the adapter's own reason and no second decoder runs, because the
///         frame-timer clips that once played a declined movie are retired. The class keeps its FLC-era name, like the
///         App's <c>AssetFlicPreview</c> that consumes it.
///     </para>
///     <para>
///         A FLIC plays as the player of the game its source declares draws it: <see cref="FlicPlaybackRouting" />
///         chooses from the session's profile and the leaf's virtual path, so an Arena install's own FLICs show Arena's
///         repeat-pair fill and every other FLIC the format's (<see cref="Playback" />). A Smacker movie plays as the
///         player of the install its source leads to shows it (<see cref="SmackerPlaybackRouting" />, chosen on the
///         worker beside the read because it may probe folders, list a disc image's entries and read SYSTEM.INI;
///         <see cref="SmackerPlayback" />), and <see cref="PresentationStatus" /> states that decision for the status
///         line.
///     </para>
///     <para>
///         The representable VFS winner is read once. Strict decoder limits do not bound that inherited whole read. A
///         decoded session owns its source lease until all retained samples retire; a decline releases it as soon as
///         preparation drains.
///     </para>
/// </remarks>
internal sealed class FlicPreviewPreparation : IAsyncDisposable
{
    private readonly Lock _gate = new();
    private IAsyncDisposable? _owner;
    private IDecodedMediaSession? _decoded;
    private Task? _retirement;

    private FlicPreviewPreparation(BrowserSnapshot snapshot, AssetNode node, FlicPlayback playback,
        IAsyncDisposable lease)
    {
        Snapshot = snapshot;
        Node = node;
        Playback = playback;
        _owner = lease;
    }

    /// <summary>The exact source opening, borrowed as identity while its lease is owned by the decoded session.</summary>
    internal BrowserSnapshot Snapshot { get; }
    /// <summary>The builder-owned real source leaf, never a reconstructed path-only selection.</summary>
    internal AssetNode Node { get; }
    /// <summary>Whose drawing a FLIC's frames reproduce, chosen from the source's game and the leaf's place in it before
    /// anything is read; the other formats ignore it.</summary>
    internal FlicPlayback Playback { get; }
    /// <summary>Whose player shows a Smacker movie's rows, chosen from the source on the worker before the movie is
    /// opened; RAD's header rule until then, and for every other format, which ignores it.</summary>
    internal SmackerPlayback SmackerPlayback { get; private set; } = SmackerPlayback.Format;
    /// <summary>How a prepared Smacker movie's frames are shown and why (its decoder's presentation), for a status line
    /// to state; null for every other format and for a declined movie.</summary>
    internal SmackerPresentation? SmackerPresentation { get; private set; }
    /// <summary>What the preview's status line adds after the movie's size and duration: a middle dot and a prepared
    /// Smacker movie's mode and what decided it (<see cref="Formats.Smacker.SmackerPresentation.StatusLabel" />, so the
    /// missing-SYSTEM.INI default is stated where the movie plays); empty for every other movie.</summary>
    internal string PresentationStatus => SmackerPresentation is { } presentation
        ? " · " + presentation.StatusLabel
        : string.Empty;
    /// <summary>The actual successful read layer, which may differ from the stat-first layer.</summary>
    internal GameFileEntry Provenance { get; private set; } = null!;
    /// <summary>SHA256 of the bytes actually read, independent of mutable labels and stat-first provenance.</summary>
    internal string EncodedSha256 { get; private set; } = string.Empty;
    /// <summary>The strict adapter's reason for declining the bytes, or null when a session was prepared; cancellation and
    /// I/O failure are never a decline.</summary>
    internal string? StrictDeclineReason { get; private set; }
    /// <summary>The borrowed decoded session while this preparation still owns it.</summary>
    internal IDecodedMediaSession? DecodedSession { get { lock (_gate) { return _decoded; } } }

    /// <summary>Admits every movie leaf of a Bethesda source this build plays, whatever its game profile; strict
    /// content admission follows the single source read, and a strict decline is stated with its reason.</summary>
    /// <param name="snapshot">The source opening that owns the selected tree.</param>
    /// <param name="node">The selected tree node.</param>
    /// <returns>True for a non-folder leaf of a Bethesda source a movie adapter claims
    /// (<see cref="ClassicDecodedMediaDecoders.IsMovie" />: FLC, CEL, VID, SMK, BIK, BK2, MVE, M2V, SMG, AVI or MP4,
    /// compared without case, or a leaf without an extension the tree listed as a movie by its first bytes).</returns>
    internal static bool IsCandidate(BrowserSnapshot snapshot, AssetNode node)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(node);
        return snapshot.Source is BethesdaBrowseSource && node.Kind != AssetNodeKind.Folder &&
            ClassicDecodedMediaDecoders.IsMovie(node);
    }

    /// <summary>Reads and prepares off-thread while retaining the exact source before the first asynchronous boundary.</summary>
    /// <param name="snapshot">The source that owns the selected tree.</param>
    /// <param name="node">The actual selected leaf from that tree.</param>
    /// <param name="cancellationToken">Selection lifetime, linked to retirement of the browser source.</param>
    /// <returns>An owned result; successful native bridge creation must explicitly take its decoded session.</returns>
    internal static async Task<FlicPreviewPreparation> OpenAsync(BrowserSnapshot snapshot, AssetNode node,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(node);
        if (snapshot.Source is not BethesdaBrowseSource source || !IsCandidate(snapshot, node))
        {
            throw new ArgumentException("The selected node is not a movie leaf of a Bethesda source.", nameof(node));
        }
        var root = node;
        while (root.Parent is not null) { root = root.Parent; }
        if (!ReferenceEquals(root, source.Session.Root))
        {
            throw new ArgumentException("The selected leaf does not belong to this exact source tree.", nameof(node));
        }
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(snapshot.CancellationToken, cancellationToken);
        var token = linked.Token;
        token.ThrowIfCancellationRequested();
        BrowserLease lease;
        try { lease = snapshot.AcquireLease(); }
        catch (InvalidOperationException) when (token.IsCancellationRequested)
        {
            throw new OperationCanceledException(token);
        }
        var result = new FlicPreviewPreparation(snapshot, node,
            FlicPlaybackRouting.Select(source.Session.Profile?.Game, node.VirtualPath), lease);
        try
        {
            await Task.Run(() => result.Read(source.Session, token), token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (result._decoded is null)
            {
                // A declined movie keeps nothing but its reason, so its source prerequisite ends as soon as preparation drains.
                await result.DisposeAsync().ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
            }
            return result;
        }
        catch (Exception failure)
        {
            try { await result.DisposeAsync().ConfigureAwait(false); }
            catch (Exception retirementFailure)
            {
                var retained = new AggregateException("FLC preparation and/or source retirement failed.", failure, retirementFailure);
                retained.Data["RetainedFlicPreparation"] = result;
                throw retained;
            }
            throw;
        }
    }

    /// <summary>Transfers the session once, after a native bridge has successfully taken ownership.</summary>
    /// <returns>The same session for ownership assertions; no session or encoded data is copied.</returns>
    internal IDecodedMediaSession TakeDecodedSession()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_retirement is not null, this);
            var result = _decoded ?? throw new InvalidOperationException("This preparation owns no decoded session.");
            _decoded = null;
            _owner = null;
            return result;
        }
    }

    /// <summary>Rejects transfer and observes the same terminal disposal, retaining a failed prerequisite without retry.</summary>
    public ValueTask DisposeAsync()
    {
        TaskCompletionSource completion;
        lock (_gate)
        {
            if (_retirement is not null) { return new ValueTask(_retirement); }
            completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _retirement = completion.Task;
        }
        _ = RetireAsync(completion);
        return new ValueTask(completion.Task);
    }

    /// <summary>
    ///     Reads one actual winner, chooses a Smacker movie's player from the session, and opens its strict adapter, or
    ///     records the adapter's reason for declining it.
    /// </summary>
    private void Read(AssetBrowseSession browseSession, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var read = browseSession.FileSystem.TryReadAllBytesBounded(Node.VirtualPath, int.MaxValue)
            ?? throw new IOException("The selected classic video could not be read.");
        token.ThrowIfCancellationRequested();
        if (!VfsPath.Comparer.Equals(VfsPath.Normalize(read.Entry.Path), VfsPath.Normalize(Node.VirtualPath)))
        {
            throw new InvalidDataException("The video read returned another virtual occurrence.");
        }
        Provenance = read.Entry;
        EncodedSha256 = Convert.ToHexString(SHA256.HashData(read.Data));
        token.ThrowIfCancellationRequested();
        var identity = new JsonObject
        {
            ["source"] = Snapshot.Source.Id,
            ["generation"] = Snapshot.Generation,
            ["path"] = Node.VirtualPath,
            ["provenance"] = new JsonObject
            {
                ["Path"] = Provenance.Path,
                ["Size"] = Provenance.Size,
                ["Source"] = Provenance.Source
            },
            ["sha256"] = EncodedSha256
        }.ToJsonString();
        if (ClassicDecodedMediaDecoders.IsSmackerName(Node.Name))
        {
            SmackerPlayback = SmackerPlaybackRouting.Select(browseSession.Profile, browseSession.SourcePath,
                Node.VirtualPath, browseSession.FileSystem);
            token.ThrowIfCancellationRequested();
        }

        IDecodedMediaDecoder decoder;
        try
        {
            var sound = BosMovieSoundSource.TryLoad(browseSession.FileSystem, Node.VirtualPath, token);
            decoder = ClassicDecodedMediaDecoders.Open(read.Data, Node.Name, identity, Playback, SmackerPlayback, sound,
                _owner, token);
        }
        catch (Exception decline) when (decline is InvalidDataException or NotSupportedException)
        {
            token.ThrowIfCancellationRequested();
            StrictDeclineReason = decline.Message;
            return;
        }
        _owner = decoder;
        SmackerPresentation = (decoder as SmackerDecodedMediaDecoder)?.Presentation;
        // Every adapter lists its one video track first; the App reads the same slot for the stored geometry.
        var format = decoder.Description.Tracks[0].Video!;
        var session = new DecodedMediaSession(decoder, new DecodedMediaSessionLimits
        {
            MaximumRetainedVideoSamples = 2,
            MaximumVideoSampleBytes = checked(format.StoredWidth * format.StoredHeight * 4)
        });
        _owner = session;
        _decoded = session;
        token.ThrowIfCancellationRequested();
    }

    /// <summary>Releases one owner while retaining the reference when its terminal cleanup fails.</summary>
    private async Task ReleaseOwnerAsync()
    {
        if (_owner is { } owner) { await owner.DisposeAsync().ConfigureAwait(false); }
        _owner = null;
        _decoded = null;
    }

    /// <summary>Completes the already-published retirement after the source/session has fully drained.</summary>
    private async Task RetireAsync(TaskCompletionSource completion)
    {
        try { await ReleaseOwnerAsync().ConfigureAwait(false); completion.TrySetResult(); }
        catch (Exception failure) { completion.TrySetException(failure); }
    }
}
