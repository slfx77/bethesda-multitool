using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Vfs;
using Slfx77.Multitool.Core.Browsing;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Slfx77.Multitool.Core.Presentation;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     Previews a Fallout: Brotherhood of Steel level in the Assets pane (BoS level plan, slice S6): the level's <c>.DDF</c>
///     or its level <c>.CLP</c>, selected in any opening Explore makes of either disc (the PS2 build folder, the PS2
///     <c>.iso</c> or <c>.chd</c>, the Xbox <c>extracted</c> folder or the Xbox image), is read by the <c>bmt.bos.level</c>
///     scene reader (the S4 reader the <c>scene</c> command runs, one decode path) and handed to the native document preview
///     as a presentable document (<see cref="NativeDocumentLowering" />), or declined with the reason.
/// </summary>
/// <remarks>
///     <para>
///         Gates. <see cref="IsCandidate" /> is byte-free and is what preview routing asks: a <c>&lt;code&gt;.DDF</c> or
///         <c>&lt;code&gt;.CLP</c> whose directory holds both (54 pairs on each disc; ALL.DDF has no ALL.CLP, and a
///         <c>_T</c> or <c>_S</c> clump has no <c>_T.DDF</c> or <c>_S.DDF</c>). <see cref="CanPreview" /> is the content
///         gate the preparation applies first: the <c>.DDF</c> (read within <see cref="MaximumDataFileBytes" />) holds
///         exactly one class-8 record, and that record's slot-0 tag (the world) is a section of the sibling level clump,
///         whose header and table alone are read. So ALL.DDF (85 level records) is not claimed, and the Xbox disc's LAB_2b,
///         whose world is in no clump, is declined with that reason.
///     </para>
///     <para>
///         Reads go through the opened source alone (<see cref="BosLevelPreviewCompanions" />): the level clump, its
///         <c>_T</c> and <c>_S</c> clumps and the global clumps resolve in the session's tree beside the level and above it,
///         and are served through <see cref="AssetBrowseSession.FileSystem" /> with bounded reads (a loose file as a seekable
///         stream the reader reads by section). Budgets: the level file 1 MiB, each clump
///         <see cref="MaximumClumpBytes" /> (the <c>scene</c> command's own bounds), the reader's 4 Mi vertices and 128 Mi
///         texels, and the native presenter's own preparation limits (<see cref="NativeDocumentLowering" />). The read is a
///         <see cref="ModelReadPurpose.Preview" /> read, which decodes every texture as a conversion read does.
///     </para>
///     <para>
///         Declines (the preview's <see cref="BosLevelPreview.Reason" />): a gate the content fails, a reader refusal
///         (<see cref="NotSupportedException" /> or <see cref="InvalidDataException" />, with the reader's own message) and a
///         presentation limit. Anything else is a fault and propagates.
///     </para>
/// </remarks>
internal static class BosLevelPreviewSource
{
    /// <summary>The level file's bound (the reader's, <see cref="BosLevelSceneFormat.MaximumSourceBytes" />: 1 MiB).</summary>
    internal const int MaximumDataFileBytes = BosLevelSceneFormat.MaximumSourceBytes;

    /// <summary>One clump's bound (the reader's, <see cref="BosLevelSceneFormat.MaximumClumpBytes" />: 64 MiB).</summary>
    internal const int MaximumClumpBytes = BosLevelSceneFormat.MaximumClumpBytes;

    private const string DataFileExtension = ".ddf";
    private const string ClumpExtension = ".clp";

    /// <summary>
    ///     The initial camera's direction from the level's center: above it, toward the presented +Z, which is the level's
    ///     compass South (the presented document maps the stored y, North, onto -Z), so the first view looks North and down.
    /// </summary>
    private static readonly Vector3 EyeDirection = new(0.3f, 0.8f, 0.5f);

    /// <summary>
    ///     Whether routing sends a node here, without reading a byte: a <c>.DDF</c> or <c>.CLP</c> whose directory holds both
    ///     <c>&lt;stem&gt;.DDF</c> and <c>&lt;stem&gt;.CLP</c>, without regard to case.
    /// </summary>
    /// <param name="node">The selected node.</param>
    /// <returns>True for a level file or level clump by name.</returns>
    internal static bool IsCandidate(AssetNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return DataFileNode(node) is { } dataFile &&
               Sibling(dataFile, Path.GetFileNameWithoutExtension(dataFile.Name) + ClumpExtension) is not null;
    }

    /// <summary>
    ///     The level file a selection routes to: a <c>.DDF</c> itself, or the <c>&lt;stem&gt;.DDF</c> beside a
    ///     <c>.CLP</c>; null for anything else (a <c>_T</c> clump, whose stem names no level file).
    /// </summary>
    /// <param name="node">The selected node.</param>
    /// <returns>The level file's node, or null.</returns>
    internal static AssetNode? DataFileNode(AssetNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (node.Kind == AssetNodeKind.Folder)
        {
            return null;
        }

        var extension = Path.GetExtension(node.Name);
        var stem = Path.GetFileNameWithoutExtension(node.Name);
        if (stem.Length == 0)
        {
            return null;
        }

        if (extension.Equals(DataFileExtension, StringComparison.OrdinalIgnoreCase))
        {
            return node;
        }

        return extension.Equals(ClumpExtension, StringComparison.OrdinalIgnoreCase)
            ? Sibling(node, stem + DataFileExtension)
            : null;
    }

    /// <summary>
    ///     The content gate (see the type remarks): the level file holds exactly one class-8 record whose world is a section
    ///     of the sibling level clump. Reads the level file and the clump's header and table; call off the UI thread.
    /// </summary>
    /// <param name="session">The opened source.</param>
    /// <param name="node">The level file or level clump.</param>
    /// <param name="cancellationToken">Checked between reads.</param>
    /// <returns>True when the preparation would read the level.</returns>
    internal static bool CanPreview(AssetBrowseSession session, AssetNode node, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(node);
        return TryClaim(session, node, cancellationToken, out _) is not null;
    }

    /// <summary>
    ///     Prepares one level off the UI thread while retaining the exact browser source through completion (see the type
    ///     remarks).
    /// </summary>
    /// <param name="snapshot">The source opening that owns the selected node.</param>
    /// <param name="node">The selected level file or level clump, a real node of that opening's tree.</param>
    /// <param name="cancellationToken">The selection's lifetime, linked with the source's retirement.</param>
    /// <returns>The preview, or its reason.</returns>
    /// <exception cref="ArgumentException">The source is not a Bethesda source, or the node is not in its tree.</exception>
    /// <exception cref="OperationCanceledException">The selection or the source was retired.</exception>
    internal static async Task<BosLevelPreview> PrepareAsync(BrowserSnapshot snapshot, AssetNode node,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(node);
        if (snapshot.Source is not BethesdaBrowseSource source)
        {
            throw new ArgumentException("A Brotherhood of Steel level preview requires a Bethesda browser source.",
                nameof(snapshot));
        }

        var root = node;
        while (root.Parent is not null)
        {
            root = root.Parent;
        }

        if (!ReferenceEquals(root, source.Session.Root))
        {
            throw new ArgumentException("The selected level is not a node of this source's tree.", nameof(node));
        }

        using var linked = CancellationTokenSource.CreateLinkedTokenSource(snapshot.CancellationToken, cancellationToken);
        var token = linked.Token;
        token.ThrowIfCancellationRequested();
        try
        {
            await using var lease = snapshot.AcquireLease();
            var preview = await Task.Run(() => PrepareAsync(source.Session, node, token), token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            return preview;
        }
        catch (InvalidOperationException) when (token.IsCancellationRequested)
        {
            // Retirement can win the narrow race between the first cancellation check and lease acquisition.
            throw new OperationCanceledException(token);
        }
    }

    /// <summary>Prepares one level from an open session (the caller holds the source; see the type remarks).</summary>
    /// <param name="session">The opened source.</param>
    /// <param name="node">The level file or level clump.</param>
    /// <param name="cancellationToken">Checked through the read and the lowering.</param>
    /// <returns>The preview, or its reason.</returns>
    internal static async Task<BosLevelPreview> PrepareAsync(AssetBrowseSession session, AssetNode node,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(node);
        cancellationToken.ThrowIfCancellationRequested();
        if (TryClaim(session, node, cancellationToken, out var reason) is not { } claim)
        {
            return new BosLevelPreview { Node = node, DataFile = DataFileNode(node), Reason = reason };
        }

        ModelDocument source;
        try
        {
            source = await ReadAsync(session, claim, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception error) when (error is NotSupportedException or InvalidDataException or IOException or
                                          UnauthorizedAccessException)
        {
            return new BosLevelPreview { Node = node, DataFile = claim.DataFile, Reason = error.Message };
        }

        var name = source.Name;
        var platform = PlatformOf(source);
        try
        {
            var presentation = NativeDocumentLowering.Lower(source, claim.DataFile.VirtualPath, cancellationToken);
            return new BosLevelPreview
            {
                Node = node, DataFile = claim.DataFile, Presentation = presentation, LevelName = name,
                Platform = platform, Diagnostics = source.Diagnostics
            };
        }
        catch (Exception error) when (error is NotSupportedException or InvalidDataException or
                                          InvalidOperationException or ArithmeticException)
        {
            return new BosLevelPreview
            {
                Node = node, DataFile = claim.DataFile, Reason = error.Message, LevelName = name, Platform = platform,
                Diagnostics = source.Diagnostics
            };
        }
    }

    /// <summary>
    ///     The initial camera: the measured bounds framed from <see cref="EyeDirection" /> in the presented +Y-up space, with
    ///     the lens and movement limits Shadowkey's native preview uses, all proportional to the bounds' radius.
    /// </summary>
    /// <param name="bounds">The presented document's bounds.</param>
    /// <param name="aspect">The viewport's width over its height.</param>
    /// <returns>The camera Shared's presenter adopts unchanged.</returns>
    internal static CameraNavigationState FrameCamera(Bounds3 bounds, float aspect)
    {
        ArgumentNullException.ThrowIfNull(bounds);
        var frame = CameraFraming.Perspective(bounds, EyeDirection, Vector3.UnitY, MathF.PI / 3, aspect,
            minimumRadius: 0.01);
        var radius = Math.Max(bounds.Radius, 0.01);
        var distance = Vector3.Distance(frame.Pose.Position, bounds.Center);
        var maximumDistance = Math.Max(distance * 20d, radius * 40d);
        var lens = CameraLens.Perspective(frame.Lens.VerticalExtent, (float)(radius * 0.001),
            (float)(maximumDistance + radius * 2));
        return new CameraNavigationState(frame.Pose.Position, bounds.Center, Vector3.UnitY, lens,
            new CameraNavigationLimits(radius * 0.01, maximumDistance, (float)(radius * 0.01), (float)(radius * 40)));
    }

    /// <summary>
    ///     A bounded read that must return the path it was asked for (a layered source may answer from another layer, but
    ///     never with another path), or null when the file is absent, unreadable or over the bound.
    /// </summary>
    /// <param name="fileSystem">The session's file system.</param>
    /// <param name="path">The virtual path.</param>
    /// <param name="maximumBytes">The bound.</param>
    /// <returns>The read, or null.</returns>
    /// <exception cref="InvalidDataException">The read returned more bytes than the bound, or another path.</exception>
    internal static GameFileReadResult? ReadBounded(IGameFileSystem fileSystem, string path, int maximumBytes)
    {
        ArgumentNullException.ThrowIfNull(fileSystem);
        ArgumentNullException.ThrowIfNull(path);
        var read = fileSystem.TryReadAllBytesBounded(path, maximumBytes);
        if (read is null)
        {
            return null;
        }

        if (read.Data.Length > maximumBytes ||
            !VfsPath.Comparer.Equals(VfsPath.Normalize(read.Entry.Path), VfsPath.Normalize(path)))
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"The bounded read for '{path}' returned an invalid payload or path."));
        }

        return read;
    }

    /// <summary>The node named <paramref name="fileName" /> beside <paramref name="node" />, without regard to case.</summary>
    private static AssetNode? Sibling(AssetNode node, string fileName)
    {
        return node.Parent?.Children.FirstOrDefault(child =>
            child.Kind != AssetNodeKind.Folder && child.Name.Equals(fileName, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The content gate (see <see cref="CanPreview" />), keeping what it read for the read that follows.</summary>
    private static Claim? TryClaim(AssetBrowseSession session, AssetNode node, CancellationToken cancellationToken,
        out string reason)
    {
        var culture = CultureInfo.InvariantCulture;
        cancellationToken.ThrowIfCancellationRequested();
        if (DataFileNode(node) is not { } dataFile)
        {
            reason = string.Create(culture,
                $"{node.Name} is not a Brotherhood of Steel level file (.DDF) or the level clump (.CLP) beside one");
            return null;
        }

        var stem = Path.GetFileNameWithoutExtension(dataFile.Name);
        var dataFileRead = ReadBounded(session.FileSystem, dataFile.VirtualPath, MaximumDataFileBytes);
        if (dataFileRead is null)
        {
            reason = string.Create(culture,
                $"{dataFile.Name} is absent, unreadable or larger than the {MaximumDataFileBytes}-byte level file bound");
            return null;
        }

        if (!BosLevelLocator.TryReadLevelRecord(dataFileRead.Data, dataFile.Name, out var record, out reason))
        {
            return null;
        }

        if (Sibling(dataFile, stem + ClumpExtension) is not { } levelClump)
        {
            reason = string.Create(culture,
                $"{stem}.CLP: not found beside {dataFile.Name}; the level's world is a section of its own clump");
            return null;
        }

        var worldTag = record.Slots[BosLevelRecord.WorldSlot].Tag;
        if (worldTag == 0)
        {
            reason = string.Create(culture, $"{dataFile.Name}: the level record's world slot (slot 0) is empty");
            return null;
        }

        cancellationToken.ThrowIfCancellationRequested();
        byte[]? levelClumpBytes = null;
        BosClumpFile clump;
        string error;
        bool opened;
        try
        {
            if (ClassicCompanionDirectory.LooseFilePath(session, levelClump) is { } loose)
            {
                using var file = new FileStream(loose, FileMode.Open, FileAccess.Read, FileShare.Read);
                opened = BosClumpFile.TryOpen(file, levelClump.Name, out clump, out error);
            }
            else
            {
                levelClumpBytes = ReadBounded(session.FileSystem, levelClump.VirtualPath, MaximumClumpBytes)?.Data;
                if (levelClumpBytes is null)
                {
                    reason = string.Create(culture,
                        $"{levelClump.Name} is absent, unreadable or larger than the {MaximumClumpBytes}-byte clump bound");
                    return null;
                }

                using var memory = new MemoryStream(levelClumpBytes, false);
                opened = BosClumpFile.TryOpen(memory, levelClump.Name, out clump, out error);
            }
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            reason = levelClump.Name + ": " + failure.Message;
            return null;
        }

        if (!opened)
        {
            reason = error;
            return null;
        }

        if (!clump.TryFind(worldTag, out _))
        {
            reason = string.Create(culture,
                $"{dataFile.Name}: the level record's world (slot 0, tag 0x{worldTag:X8}) is not a section of " +
                $"{levelClump.Name}, so the level has no world to draw");
            return null;
        }

        reason = string.Empty;
        return new Claim(dataFile, dataFileRead.Data, levelClump, levelClumpBytes);
    }

    /// <summary>Runs the scene reader over the claimed level through the session's companions.</summary>
    private static async Task<ModelDocument> ReadAsync(AssetBrowseSession session, Claim claim,
        CancellationToken cancellationToken)
    {
        var companions = new BosLevelPreviewCompanions(session, claim.DataFile, claim.DataFileBytes, claim.LevelClump,
            claim.LevelClumpBytes);
        var cache = BethesdaModelRegistration.CreateCache();
        try
        {
            var item = new ModelSourceItem(companions, companions.LevelEntry);
            using var input = new MemoryStream(claim.DataFileBytes, false);
            var context = new ModelReadContext(item, input, cache, ModelNativeDetail.Metadata, null,
                companions.ResolveAsync, ModelReadPurpose.Preview);
            return new BosLevelSceneModelReader().Read(item, context, cancellationToken).Document;
        }
        finally
        {
            await cache.DisposeAsync().ConfigureAwait(false);
            await companions.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>The console the reader chose, from its level row (<c>PS2</c> or <c>Xbox</c>), or empty.</summary>
    private static string PlatformOf(ModelDocument document)
    {
        var row = document.NativeStates.FirstOrDefault(static state =>
            string.Equals(state.Kind, BosLevelSceneNativeState.LevelKind, StringComparison.Ordinal));
        if (row is null)
        {
            return string.Empty;
        }

        try
        {
            return JsonNode.Parse(row.PayloadJson)?["platform"]?.GetValue<string>() switch
            {
                nameof(BosPlatform.Ps2) => "PS2",
                nameof(BosPlatform.Xbox) => "Xbox",
                { } other => other,
                null => string.Empty
            };
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException)
        {
            return string.Empty;
        }
    }

    /// <summary>What the content gate read: the level file and its bytes, the level clump, and its bytes when read whole.</summary>
    private sealed record Claim(AssetNode DataFile, byte[] DataFileBytes, AssetNode LevelClump, byte[]? LevelClumpBytes);
}
