using BethesdaMultitool.Core.FileFormat;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Vfs;
using Slfx77.Multitool.Core.Lifetime;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     One open asset-browse source: the <see cref="IGameFileSystem" /> plus an eagerly or lazily built
///     tree. The session owns its filesystem: the public factories open privately, while an injected
///     filesystem may own registry leases that it releases without closing another consumer's reader.
///     Retirement closes access immediately; failed cleanup retains
///     that same filesystem for retry. Disposal after successful cleanup is a no-op.
///     Open off the UI thread: <see cref="OpenArchive" /> parses the archive table and both
///     factories enumerate every entry to build the tree.
/// </summary>
public sealed class AssetBrowseSession : IDisposable
{
    private readonly object _disposeGate = new();
    private readonly IGameFileSystem _fileSystem;
    private readonly bool _starfieldGeometry;
    private readonly CancellationTokenSource _treeLifetime = new();
    private readonly bool _sniffContent;
    private AssetNode? _root;
    private Task<AssetNode>? _treePreparation;
    private int _treeWorkerThreadId;
    private readonly List<IDisposable> _pendingPreviewCleanup = [];
    private readonly RetiredResourceDisposal _previewCleanup = new();
    private volatile bool _retired;
    private bool _releasing;
    private bool _released;
    private bool _fileSystemReleased;

    /// <summary>Takes ownership of <paramref name="fileSystem" /> (internal for tests).</summary>
    internal AssetBrowseSession(
        IGameFileSystem fileSystem, string sourceLabel, string sourcePath, AssetNode root,
        GameProfile? profile = null)
    {
        _fileSystem = fileSystem;
        SourceLabel = sourceLabel;
        SourcePath = sourcePath;
        _root = root;
        Profile = profile;
    }

    /// <summary>Takes ownership without enumerating; the first tree consumer starts preparation.</summary>
    internal AssetBrowseSession(IGameFileSystem fileSystem, string sourceLabel, string sourcePath,
        bool sniffContent, bool starfieldGeometry = false, GameProfile? profile = null)
    {
        _fileSystem = fileSystem;
        SourceLabel = sourceLabel;
        SourcePath = sourcePath;
        _sniffContent = sniffContent;
        _starfieldGeometry = starfieldGeometry;
        Profile = profile;
    }

    /// <summary>Short display identity — the directory or archive file name.</summary>
    public string SourceLabel { get; }

    /// <summary>Full path of the opened directory or archive.</summary>
    public string SourcePath { get; }

    /// <summary>
    ///     For a container copied out of the opening it was chosen in (<see cref="ExploreSourcePlan.Origin" />), the
    ///     label of the member it was copied from; null otherwise. A reader that looks above its file for a companion
    ///     (Starfield's codebooks in Starfield.exe) looks above this label too: the copy sits in a temporary folder.
    /// </summary>
    internal string? Origin { get; set; }

    /// <summary>
    ///     The tree, building synchronously for direct callers when needed. UI consumers await
    ///     <see cref="EnsureTreeAsync" /> first. Its root is a folder named <see cref="SourceLabel" />.
    /// </summary>
    public AssetNode Root => Volatile.Read(ref _root) ?? EnsureTreeAsync().GetAwaiter().GetResult();

    internal bool IsMemoryDump => _fileSystem is DumpAssetFileSystem;

    internal AssetNode InitialGalleryFolder => IsMemoryDump
        ? Root.Children.First(node => node.Name == DumpAssetFileSystem.RecoveredFolder)
        : Root;

    /// <summary>Whether a complete tree is available without waiting or starting enumeration.</summary>
    internal bool IsTreePrepared => Volatile.Read(ref _root) is not null;

    /// <summary>
    ///     Builds once on a worker, sharing successful construction between consumers. Cancellation stops only this
    ///     caller's wait; retirement cancels and drains the owned worker before releasing its filesystem. A failed
    ///     construction publishes no tree and can be retried by the next consumer.
    /// </summary>
    internal Task<AssetNode> EnsureTreeAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Task<AssetNode> preparation;
        lock (_disposeGate)
        {
            ObjectDisposedException.ThrowIf(_retired, this);
            if (_root is { } root)
            {
                return Task.FromResult(root);
            }
            if (_treePreparation is null || _treePreparation.IsCompleted)
            {
                _treePreparation = Task.Run(BuildTree);
            }
            preparation = _treePreparation;
        }
        return preparation.WaitAsync(cancellationToken);
    }

    /// <summary>Owns all tree reads and rejects publication after retirement, including during a final enumeration.</summary>
    private AssetNode BuildTree()
    {
        lock (_disposeGate)
        {
            _treeWorkerThreadId = Environment.CurrentManagedThreadId;
        }
        try
        {
            if (_fileSystem is DumpAssetFileSystem dump)
                dump.Prepare(_treeLifetime.Token);
            var root = AssetTreeBuilder.Build(_fileSystem, SourceLabel,
                _sniffContent ? AssetTreeBuilder.HeadReader(_fileSystem) : null, _treeLifetime.Token, _starfieldGeometry);
            lock (_disposeGate)
            {
                _treeLifetime.Token.ThrowIfCancellationRequested();
                if (_retired)
                {
                    throw new OperationCanceledException("Asset tree preparation was retired.");
                }
                Volatile.Write(ref _root, root);
                return root;
            }
        }
        finally
        {
            lock (_disposeGate)
            {
                _treeWorkerThreadId = 0;
            }
        }
    }

    /// <summary>The owned filesystem for previews/extraction; inaccessible once retirement begins.</summary>
    /// <exception cref="ObjectDisposedException">Retirement has begun, even if cleanup needs retry.</exception>
    public IGameFileSystem FileSystem
    {
        get
        {
            ObjectDisposedException.ThrowIf(_retired, this);
            return _fileSystem;
        }
    }

    /// <summary>
    ///     The classic game this source was recognised as, or null when it was opened as a plain
    ///     folder or an unrecognised archive.
    ///     <para>
    ///         Carried so a preview source can ask which game it is looking at instead of
    ///         re-deriving it from <see cref="SourcePath" /> on every selection — a re-probe that
    ///         also silently fails for an archive-backed source, because the locator climbs
    ///         DIRECTORIES and a JAR that IS the install has none to climb.
    ///     </para>
    /// </summary>
    public GameProfile? Profile { get; }

    /// <summary>Retains a private preview resource after its failed opening cleanup, without retrying it.</summary>
    /// <param name="resource">The exact drained resource whose cleanup failed.</param>
    /// <remarks>
    ///     Workers may transfer failures while a release is running. Registration runs no external cleanup; a late
    ///     transfer keeps the session unsettled until a later explicit disposal, even if its main filesystem released.
    /// </remarks>
    internal void RetainFailedPreviewCleanup(IDisposable resource)
    {
        ArgumentNullException.ThrowIfNull(resource);
        lock (_disposeGate)
        {
            _pendingPreviewCleanup.Add(resource);
            _released = false;
        }
    }

    /// <summary>Closes access, drains owned tree work, and attempts filesystem release once; failures remain retryable.</summary>
    /// <remarks>Drain borrowed users first. No external release runs under the ownership lock.</remarks>
    /// <exception cref="InvalidOperationException">Another or reentrant release is still in progress.</exception>
    public void Dispose()
    {
        Task<AssetNode>? preparation;
        lock (_disposeGate)
        {
            _retired = true;
            if (_released)
            {
                return;
            }

            if (_releasing || _treeWorkerThreadId == Environment.CurrentManagedThreadId)
            {
#pragma warning disable S3877 // Overlapping or reentrant disposal cannot report success while this owner is still releasing resources.
                throw new InvalidOperationException("Asset session cleanup is already in progress.");
#pragma warning restore S3877
            }

            _releasing = true;
            preparation = _treePreparation;
        }

        try
        {
            if (!_treeLifetime.IsCancellationRequested)
            {
                _treeLifetime.Cancel();
            }
            if (preparation is not null)
            {
                try { preparation.GetAwaiter().GetResult(); }
                catch (Exception)
                {
                    // The caller observes the build failure; a stopped worker no longer borrows this filesystem.
                }
            }
            lock (_disposeGate)
            {
                // Only this serialized release attempt touches the owner-thread collection.
                // Keep an ingress entry until registration succeeds; no Dispose runs under this lock.
                while (_pendingPreviewCleanup.Count != 0)
                {
                    _previewCleanup.Add(_pendingPreviewCleanup[0], "Failed private map opening");
                    _pendingPreviewCleanup.RemoveAt(0);
                }
            }
            _previewCleanup.Dispose();
            lock (_disposeGate)
            {
                if (_pendingPreviewCleanup.Count != 0)
                    throw new InvalidOperationException("Private map cleanup arrived during session retirement; retry is required.");
            }
            if (!_fileSystemReleased)
            {
                _fileSystem.Dispose();
                _fileSystemReleased = true;
            }
            lock (_disposeGate)
            {
                if (_pendingPreviewCleanup.Count != 0 || _previewCleanup.HasPending)
                    throw new InvalidOperationException("Private map cleanup remains pending after session retirement.");
                _released = true;
            }
            _treeLifetime.Dispose();
        }
        finally
        {
            lock (_disposeGate)
            {
                _releasing = false;
            }
        }
    }

    /// <summary>Opens a loose directory (files only — archives inside it stay unexpanded leaves).</summary>
    public static AssetBrowseSession OpenFolder(string directory)
    {
        return OpenFolder(directory, false, CancellationToken.None);
    }

    internal static AssetBrowseSession OpenFolder(string directory, bool sniffContent, CancellationToken cancellationToken)
    {
        var fullPath = Path.GetFullPath(directory);
        return Create(new LooseFileSystem(fullPath), fullPath, null, sniffContent, cancellationToken);
    }

    /// <summary>Opens one archive (BSA or BA2, dispatched by magic via <see cref="GameFileSystem.OpenArchive" />).</summary>
    /// <param name="archivePath">The archive.</param>
    /// <param name="sniffContent">
    ///     True to name a nameless archive entry by its first bytes while the tree is built (the content sniff,
    ///     <see cref="AssetTreeBuilder.HeadReader" />), as Explore's gallery does; it reads every nameless BSA entry whole.
    ///     False (the default) classifies by name alone and reads no payload.
    /// </param>
    /// <param name="cancellationToken">Observed before every head the sniff reads.</param>
    public static AssetBrowseSession OpenArchive(string archivePath, bool sniffContent = false,
        CancellationToken cancellationToken = default)
    {
        var fullPath = Path.GetFullPath(archivePath);
        return Create(GameFileSystem.OpenArchive(fullPath), fullPath, null, sniffContent, cancellationToken);
    }

    /// <summary>
    ///     Opens a whole classic game install as one tree: the loose files and every archive the
    ///     game's profile declares, merged in the profile's override order. Identity comes from the
    ///     install markers, which is what lets a game with no plugin file to sniff be recognised at
    ///     all.
    ///     <para>
    ///         The directory must BE the install root, the same rule
    ///         <c>ClassicGameAnalyzer</c> follows — for a Steam re-release that is the inner
    ///         directory (<c>…\The Elder Scrolls Arena\ARENA</c>), not the wrapper. Returning null
    ///         rather than descending keeps one detection rule across the app; a caller that wants
    ///         to browse the wrapper anyway can still fall back to <see cref="OpenFolder(string)" />.
    ///     </para>
    /// </summary>
    /// <param name="directory">The install root.</param>
    /// <param name="sniffContent">True to run the content sniff while the tree is built (<see cref="OpenArchive" />).</param>
    /// <param name="cancellationToken">Observed before every head the sniff reads.</param>
    /// <returns>The session, or null when the directory is not a classic install root.</returns>
    public static AssetBrowseSession? TryOpenGameRoot(string directory, bool sniffContent = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(directory);

        var fullPath = Path.GetFullPath(directory);
        if (ClassicGameLocator.DetectDirectoryRoot(fullPath) is not { } located)
        {
            return null;
        }

        return Create(GameFileSystem.OpenGameRoot(located.Profile, located.Root), located.Root, located.Profile,
            sniffContent, cancellationToken);
    }

    /// <summary>
    ///     Opens a classic game whose install IS a single archive, recognised by matching the
    ///     install markers against the archive ENTRY names rather than against a directory.
    ///     <para>
    ///         This is how the three TES Travels J2ME titles ship: a Stormhold or Oblivion mobile
    ///         <c>.jar</c> is the whole game, so there is no install directory to detect and
    ///         <see cref="TryOpenGameRoot" /> can never claim one. The file set is identical to
    ///         what <see cref="OpenArchive" /> would mount; what this adds is the identity, so a
    ///         preview knows it is looking at Stormhold rather than at an anonymous zip.
    ///     </para>
    ///     <para>
    ///         ⚠ Dawnstar needs more than this: its art lives in <c>imgfiles.lmp</c> NESTED
    ///         inside the jar, and an archive inside an archive is still one opaque leaf here.
    ///     </para>
    ///     <para>
    ///         A disc image that IS an install (such as Fallout: Brotherhood of Steel's PS2 <c>.iso</c>
    ///         or <c>.chd</c>, its Xbox disc, or an Oblivion PSP UMD) is recognised the same way, by the
    ///         rule <see cref="DetectInstallFile" /> applies (the disc probe
    ///         <see cref="ClassicSourceProbe.TryDetectDiscImage" />: a cheap signature gate, then
    ///         the image's entry names against the install markers), so its session carries the
    ///         game's profile and Explore &gt; Maps can show its world adapter. The probe mounts
    ///         the image once more to list it; only a file that passes the signature gate pays.
    ///     </para>
    /// </summary>
    /// <param name="archivePath">The archive or disc image.</param>
    /// <param name="sniffContent">True to run the content sniff while the tree is built (<see cref="OpenArchive" />).</param>
    /// <param name="cancellationToken">Observed before every head the sniff reads.</param>
    /// <returns>The session, or null when the archive is not a recognised game.</returns>
    public static AssetBrowseSession? TryOpenGameArchive(string archivePath, bool sniffContent = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(archivePath);

        var fullPath = Path.GetFullPath(archivePath);
        if (DetectInstallFile(fullPath).Profile is not { } profile)
        {
            return null;
        }

        return Create(GameFileSystem.OpenArchive(fullPath), fullPath, profile, sniffContent, cancellationToken);
    }

    /// <summary>
    ///     The classic game a file that IS the install belongs to, by the one rule with which Explore opens such a file
    ///     (<see cref="TryOpenGameArchive" />) and <c>render classic-world</c> detects one that no install surrounds: a
    ///     JAR whose entry names carry a game's install markers (<see cref="ClassicGameLocator.DetectFromArchive" />),
    ///     else a disc image whose game's readers open the image itself as the install, by the rule
    ///     <see cref="ClassicSourceProbe.TryDetectDiscInstall" /> states, which names those games and which <c>stats</c>,
    ///     <c>list</c> and <c>show</c> apply as well.
    ///     <para>
    ///         The disc probe (<see cref="ClassicSourceProbe.TryDetectDiscImage" />) may name a game whose markers an
    ///         image's entries carry but whose world adapter and record synthesizers read directories; a session with its
    ///         profile would fail in Explore &gt; Maps, so such an image is refused here, with the rule's reason, and
    ///         Explore opens it as a plain archive.
    ///     </para>
    /// </summary>
    /// <param name="fullPath">The file's full path.</param>
    /// <returns>
    ///     The game's profile, or null; and, for a disc image whose entries name a game whose readers need a directory,
    ///     the reason it is refused (naming the game), else null.
    /// </returns>
    internal static (GameProfile? Profile, string? Refusal) DetectInstallFile(string fullPath)
    {
        if (ClassicGameLocator.DetectFromArchive(fullPath) is { } jar)
        {
            return (jar, null);
        }

        var (disc, refusal) = ClassicSourceProbe.TryDetectDiscInstall(fullPath);
        return (disc, refusal is null ? null : "the file is " + refusal + ", so Explore opens it as a plain archive");
    }

    /// <summary>
    ///     Builds the session's tree, with the content sniff (<see cref="AssetTreeBuilder.HeadReader" />) when the caller
    ///     asks for it, so a nameless archive entry is named by what it holds: the XnGine mesh entries of Daggerfall's
    ///     numbered ARCH3D.BSA and the sounds of an XnGine <c>.SND</c> bank. Only Explore's opening asks
    ///     (<see cref="BethesdaBrowseSource.Open" />): the sniff reads every nameless BSA entry whole (ARCH3D.BSA
    ///     27,061,520 bytes over 10,251 records), which a caller that never reads a node's kind (the CLI's
    ///     <c>assets list</c>, <c>mesh info --entry</c>, the scene and census paths) must not pay. Morrowind's Xbox
    ///     BSAs (206,403,826 and 289,569,765 bytes, which the sniff read whole until 2026-10-22) list under names with
    ///     an extension, so it reads none of them. For the same reason only then are the models inside the members of
    ///     an Oblivion PSP pack listed (<see cref="OblivionPspModelFileSystem" />).
    /// </summary>
    private static AssetBrowseSession Create(IGameFileSystem fs, string sourcePath, GameProfile? profile,
        bool sniffContent, CancellationToken cancellationToken)
    {
        try
        {
            if (sniffContent)
            {
                fs = OblivionPspModelFileSystem.AddTo(fs, sourcePath, profile, cancellationToken);
            }

            var label = LabelFor(sourcePath);
            var headReader = sniffContent ? AssetTreeBuilder.HeadReader(fs) : null;
            var starfieldGeometry = profile is null
                ? StarfieldMeshPreviewSource.RecognizesSource(sourcePath)
                : profile.Game == BethesdaGame.Starfield;
            return new AssetBrowseSession(fs, label, sourcePath,
                AssetTreeBuilder.Build(fs, label, headReader, cancellationToken, starfieldGeometry), profile);
        }
        catch
        {
            // The factory owns the filesystem from the moment it opens; a failed build must not leak it.
            fs.Dispose();
            throw;
        }
    }

    /// <summary>Last path segment (directory or file name); the full path when there is none (drive root).</summary>
    private static string LabelFor(string sourcePath)
    {
        var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(sourcePath));
        return name.Length > 0 ? name : sourcePath;
    }
}
