using System.Runtime.CompilerServices;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Vfs;
using Slfx77.Multitool.Core.Assets;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     Adapts the Bethesda virtual filesystem to a leased shared browser source. It also answers the classic container
///     facts the XnGine model readers ask of their item's source (<see cref="IClassicContainerFactsSource" />; cut-1c
///     plan section 2), and it reports no declared length for a Battlespire LZSS entry: the archive stores only the
///     compressed size, and <see cref="AssetEntry.Length" /> is documented as the known DECODED length (for example
///     ARMOR.3D in 3D.BSA is stored at 13,999 bytes and decodes to 34,556).
/// </summary>
internal sealed class BethesdaBrowseSource : IAssetSource, IClassicContainerFactsSource
{
    /// <summary>Takes ownership of an already opened asset session.</summary>
    internal BethesdaBrowseSource(AssetBrowseSession session)
    {
        Session = session;
        Id = Guid.NewGuid().ToString("N");
    }

    /// <summary>Gets the native asset session whose lifetime is owned by this shared source.</summary>
    internal AssetBrowseSession Session { get; }
    /// <summary>Gets the unique identity for this opening, preventing paths from a retired opening being reused.</summary>
    public string Id { get; }
    /// <summary>Returns the native asset session's user-facing source label.</summary>
    public string DisplayName => Session.SourceLabel;
    /// <summary>Compares Bethesda virtual paths ordinally without case, matching the native filesystem resolver.</summary>
    public StringComparer PathComparer => StringComparer.OrdinalIgnoreCase;

    /// <summary>Opens the asset side of a previously resolved source selection.</summary>
    /// <param name="plan">The resolved selection.</param>
    /// <param name="sniffContent">
    ///     True to name a nameless archive entry by its first bytes while the tree is built (the content sniff,
    ///     <see cref="AssetTreeBuilder.HeadReader" />): Explore's opening, whose gallery, kind filter and preview routing
    ///     read node kinds. It reads every nameless BSA entry whole, so a caller that never reads a kind (the CLI's
    ///     <c>assets list</c>, the dialogue audio commands) leaves it off (the default) and reads no payload.
    /// </param>
    /// <param name="cancellationToken">Observed before every head the sniff reads, so a superseded opening stops.</param>
    /// <param name="ba2Registry">BA2 handle owner; defaults to the application registry. Ownership is not transferred.</param>
    /// <param name="deferDataTree">Mount loose or installer Data without enumerating assets until a tree is requested.</param>
    /// <param name="dumpLoadOrder">Supplementary plugins whose Data folders supply assets for a dump.</param>
    /// <param name="dumpAnalysis">An existing recovery scan of this capture, when the record pane has one.</param>
    internal static BethesdaBrowseSource Open(ExploreSourcePlan plan, bool sniffContent = false,
        CancellationToken cancellationToken = default, ArchiveHandleRegistry? ba2Registry = null,
        bool deferDataTree = false, IReadOnlyList<string>? dumpLoadOrder = null,
        Core.Analysis.AnalysisResult? dumpAnalysis = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var session = plan.AssetKind switch
        {
            ExploreAssetSourceKind.MemoryDump => new AssetBrowseSession(
                new DumpAssetFileSystem(plan.AssetPath, dumpLoadOrder ?? [], dumpAnalysis),
                Path.GetFileName(plan.AssetPath), plan.AssetPath, sniffContent),
            ExploreAssetSourceKind.Archive when plan.MountedCandidates.Count > 0 =>
                OpenDataSession((plan.MountedPrimary ?? plan.MountedCandidates[0]).OpenAssets(),
                    plan.AssetPath, sniffContent, deferDataTree, plan.Resolution?.Game, cancellationToken),
            ExploreAssetSourceKind.Archive =>
                AssetBrowseSession.TryOpenGameArchive(plan.AssetPath, sniffContent, cancellationToken)
                ?? AssetBrowseSession.OpenArchive(plan.AssetPath, sniffContent, cancellationToken),
            ExploreAssetSourceKind.DataDirectory => OpenDataDirectory(plan.AssetPath, sniffContent, cancellationToken,
                ba2Registry ?? ArchiveHandleRegistry.Shared, deferDataTree, plan.Resolution?.Game),
            _ => AssetBrowseSession.TryOpenGameRoot(plan.AssetPath, sniffContent, cancellationToken)
                 ?? AssetBrowseSession.OpenFolder(plan.AssetPath, sniffContent, cancellationToken)
        };
        return new BethesdaBrowseSource(session);
    }

    /// <summary>
    ///     Builds the asset tree over the existing loose/archive precedence policy, with the content sniff
    ///     (<see cref="AssetTreeBuilder.HeadReader" />) when asked, which names a BSA entry listed without an extension
    ///     by its first bytes. Morrowind's Xbox Data Files no longer need it: their nameless archive lists its 5,161
    ///     DDS and 5,793 NetImmerse entries (2002) under names with an extension.
    /// </summary>
    private static AssetBrowseSession OpenDataDirectory(string directory, bool sniffContent,
        CancellationToken cancellationToken, ArchiveHandleRegistry ba2Registry, bool deferTree, BethesdaGame? game)
    {
        // The browser and viewer share raw BA2 readers. Keep BSA readers private: nameless Xbox
        // Morrowind listings depend on sibling files beyond the registry's archive identity.
        return OpenDataSession(GameFileSystem.OpenDataFolder(directory, ba2Registry: ba2Registry),
            directory, sniffContent, deferTree, game, cancellationToken);
    }

    private static AssetBrowseSession OpenDataSession(IGameFileSystem filesystem, string sourcePath, bool sniffContent,
        bool deferTree, BethesdaGame? game, CancellationToken cancellationToken)
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var label = Path.GetFileName(Path.TrimEndingDirectorySeparator(sourcePath));
            var starfieldGeometry = game is null
                ? StarfieldMeshPreviewSource.RecognizesSource(sourcePath)
                : game == BethesdaGame.Starfield;
            if (deferTree)
            {
                return new AssetBrowseSession(filesystem, label, sourcePath, sniffContent, starfieldGeometry);
            }
            var headReader = sniffContent ? AssetTreeBuilder.HeadReader(filesystem) : null;
            return new AssetBrowseSession(filesystem, label, sourcePath,
                AssetTreeBuilder.Build(filesystem, label, headReader, cancellationToken, starfieldGeometry));
        }
        catch
        {
            filesystem.Dispose();
            throw;
        }
    }

    /// <summary>
    ///     Enumerates virtual entries without decoding their payloads. A compressed XnGine entry or a compressed
    ///     member of an installer's nested Oblivion BSA gets a null length when its directory holds only the stored size.
    /// </summary>
    public async IAsyncEnumerable<AssetEntry> EnumerateAsync(string? prefix = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        // One reader lookup per source label per enumeration: the label is the layer's archive path, so a
        // whole archive's entries share it and the layer walk runs once for them.
        var readers = new Dictionary<string, ArchiveHandle?>(StringComparer.OrdinalIgnoreCase);
        if (Session.FileSystem is DumpAssetFileSystem dump) dump.Prepare(cancellationToken);
        foreach (var entry in Session.FileSystem.EnumerateFiles(prefix))
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return new AssetEntry(new AssetReference(Id, entry.Path), DecodedLength(entry, readers),
                Provenance: entry.Source);
        }
        await Task.CompletedTask;
    }

    /// <summary>Returns detached entry bytes; a reference from another source is rejected.</summary>
    public ValueTask<Stream> OpenReadAsync(AssetReference reference, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!string.Equals(reference.SourceId, Id, StringComparison.Ordinal))
            throw new ArgumentException("The asset belongs to a different source.", nameof(reference));
        var bytes = Session.FileSystem.TryReadAllBytes(reference.Path)
            ?? throw new FileNotFoundException("The asset could not be read.", reference.Path);
        return ValueTask.FromResult<Stream>(new MemoryStream(bytes, writable: false));
    }

    /// <summary>
    ///     The classic container facts of one entry: the layer that wins the path is unwrapped to its archive reader,
    ///     and an XnGine BSA or ROB record yields the facts (<see cref="ClassicContainerFacts.TryDescribe" />). Null
    ///     for a loose file, a Gamebryo BSA or BA2 entry, or an absent path; a reference from another source is rejected.
    /// </summary>
    /// <remarks>
    ///     Resolves by the reference's path exactly as <see cref="OpenReadAsync" /> does, so the facts describe the same
    ///     copy the bytes come from. When that method gains the occurrence-token rule Shared's <c>IAssetSource</c>
    ///     remarks require (an unknown token is rejected, never resolved by path instead), this query must apply the
    ///     same rule, or the facts and the bytes could name different copies.
    /// </remarks>
    public ClassicContainerFacts? TryGetContainerFacts(AssetReference reference)
    {
        ArgumentNullException.ThrowIfNull(reference);
        if (!string.Equals(reference.SourceId, Id, StringComparison.Ordinal))
            throw new ArgumentException("The asset belongs to a different source.", nameof(reference));
        return ClassicContainerFacts.TryDescribe(Session.FileSystem, reference.Path);
    }

    /// <summary>Releases the owned filesystem after all shared browser leases have ended.</summary>
    public ValueTask DisposeAsync()
    {
        // Closing a dump removes its recovered files and releases the donor archives.
        if (Session.IsMemoryDump) return new ValueTask(Task.Run(Session.Dispose));
        Session.Dispose();
        return ValueTask.CompletedTask;
    }

    /// <summary>
    ///     The decoder size advertised by the shared asset interface. The nested installer and XnGine directory flags
    ///     identify compressed entries whose decoded length is unavailable without a payload read.
    /// </summary>
    private long? DecodedLength(GameFileEntry entry, Dictionary<string, ArchiveHandle?> readers)
    {
        if (Session.FileSystem is MorrowindInstallerFileSystem installer && installer.HasUnknownDecodedLength(entry))
            return null;

        if (!readers.TryGetValue(entry.Source, out var reader))
        {
            reader = ClassicContainerFacts.FindXnGineBsaReader(Session.FileSystem, entry.Source);
            readers[entry.Source] = reader;
        }

        return reader?.FindEntry(entry.Path) is { Compressed: true } ? null : entry.Size;
    }
}
