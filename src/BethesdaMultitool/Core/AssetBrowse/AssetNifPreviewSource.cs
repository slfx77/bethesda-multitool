using BethesdaMultitool.Core.Formats.Esm.Export.ModelExport;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Vfs;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>Prepares an Assets selection with the same native NIF adapter as the Mesh Viewer.</summary>
/// <remarks>
/// The caller retains the browse session while preparation runs off the UI thread. Primary bytes and
/// their winning source come from one bounded VFS read. The temporary browser service resolves the
/// same texture, external-geometry and model-family companions as the Mesh Viewer; the returned
/// scene owns its managed geometry and stores source paths, not borrowed service handles. The winning
/// layer picks the service (<see cref="AssetNifModelSource" />): a loose root, an archive file, or a
/// member read in place inside a container (an installer set's Morrowind.bsa), whose scene carries a
/// texture plan naming the container's mount instead of a texture path. The Assets preview pane alone
/// reads <see cref="LoadWithDetails" />, which adds the header and texture sources its Model details
/// shows and takes texture sources of the person's choosing; tiles, persisted model thumbnails and
/// <c>render model</c> read <see cref="Load(AssetBrowseSession, AssetNode, CancellationToken, out string, out string)" />,
/// which always uses the automatic sources, so no stored tile mixes in a chosen texture. The preview's
/// Save sprite pictures (<see cref="AssetNifSpritePictures" />) reads the model and opens its reader
/// through the same steps (<see cref="ReadModel" />, <see cref="OpenReader" />).
/// </remarks>
internal static class AssetNifPreviewSource
{
    /// <summary>Maximum primary NIF allocation for one interactive Assets preview.</summary>
    internal const int MaximumSourceBytes = 64 * 1024 * 1024;

    /// <summary>Recognizes a named NIF without probing files on the presentation thread.</summary>
    internal static bool IsCandidate(AssetNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return node.Kind == AssetNodeKind.Model &&
               (Path.GetExtension(node.Name).Equals(".nif", StringComparison.OrdinalIgnoreCase) ||
                node.IsRecoveredRuntimeMesh);
    }

    /// <summary>Reads the selected occurrence and returns native geometry with explicit completeness diagnostics.</summary>
    /// <param name="session">The exact source held by the caller's browse lease.</param>
    /// <param name="node">A named NIF occurrence belonging to that session.</param>
    /// <param name="cancellationToken">Selection and source retirement cancellation.</param>
    /// <returns>A detached native scene, or a null scene when the NIF contains no drawable geometry.</returns>
    /// <exception cref="ArgumentException">The node is not a NIF from this session.</exception>
    /// <exception cref="InvalidDataException">
    ///     The primary input is unavailable, oversized or not a NIF, or the model is refused by name
    ///     (<see cref="NifBrowserViewerSceneBuildResult.Refusal" />).
    /// </exception>
    internal static NifBrowserViewerSceneBuildResult Load(AssetBrowseSession session, AssetNode node,
        CancellationToken cancellationToken)
        => Load(session, node, cancellationToken, out _, out _);

    /// <summary>Also states the primary bytes and winning physical occurrence from the same bounded read.</summary>
    internal static NifBrowserViewerSceneBuildResult Load(AssetBrowseSession session, AssetNode node,
        CancellationToken cancellationToken, out string primarySha256, out string winningSource)
        => Prepare(session, node, cancellationToken, null, false, out primarySha256, out winningSource).Build;

    /// <summary>
    ///     The Assets preview pane's load: the same read and build as
    ///     <see cref="Load(AssetBrowseSession, AssetNode, CancellationToken, out string, out string)" />, with the model's
    ///     header (<see cref="NifBrowserService.GetNifInfo" />), its form by the Format column's rule and the texture
    ///     sources its reader used (<see cref="NifBrowserService.TexturePaths" />, read after the build), for Model details.
    ///     A mesh recovered from a memory dump returns before any reader exists: no header and no texture sources.
    /// </summary>
    /// <param name="session">The exact source held by the caller's browse lease.</param>
    /// <param name="node">A named NIF occurrence belonging to that session.</param>
    /// <param name="cancellationToken">Selection and source retirement cancellation.</param>
    /// <param name="primarySha256">The SHA-256 of the bytes read.</param>
    /// <param name="winningSource">The layer that served them.</param>
    /// <param name="texturePaths">
    ///     Texture sources of the person's choosing (archives or folders, <see cref="NifTextureSourcePathText.ParseOverride" />),
    ///     looked in before the automatic ones; null or empty for the automatic sources alone. A model read in place
    ///     inside a container takes its textures from that container only: there they are refused
    ///     (<see cref="AssetNifPreview.TextureOverrideRefused" />) and the automatic sources are used.
    /// </param>
    /// <returns>The prepared scene with its details.</returns>
    /// <exception cref="ArgumentException">The node is not a NIF from this session.</exception>
    /// <exception cref="InvalidDataException">
    ///     The primary input is unavailable, oversized or not a NIF, or the model is refused by name.
    /// </exception>
    internal static AssetNifPreview LoadWithDetails(AssetBrowseSession session, AssetNode node,
        CancellationToken cancellationToken, out string primarySha256, out string winningSource,
        IReadOnlyList<string>? texturePaths = null)
        => Prepare(session, node, cancellationToken, texturePaths, true, out primarySha256, out winningSource);

    /// <summary>
    ///     The one read and build both loads share; the details are gathered only when asked, so a tile pays for no
    ///     header parse it does not show.
    /// </summary>
    private static AssetNifPreview Prepare(AssetBrowseSession session, AssetNode node,
        CancellationToken cancellationToken, IReadOnlyList<string>? texturePaths, bool withDetails,
        out string primarySha256, out string winningSource)
    {
        var read = ReadModel(session, node, cancellationToken);
        primarySha256 = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(read.Data));
        winningSource = read.Entry.Source;
        var dump = session.FileSystem as DumpAssetFileSystem;
        if (dump is not null && node.IsRecoveredRuntimeMesh && dump.TryGetMesh(node.Name, out var mesh) && mesh is not null)
        {
            var scene = BethesdaViewerSceneGlbAdapter.FromGlbScene(MeshGlbExporter.BuildScene(mesh, node.Name),
                node.Name, BethesdaViewerScenePurpose.StandaloneGeometry);
            // The recovered GLB contains the complete geometry for this scene. It has no sidecar inputs.
            return new AssetNifPreview(new NifBrowserViewerSceneBuildResult(scene, new NifExternalGeometryDiagnostics([], []))
            {
                PreparationSha256 = primarySha256
            }, null, []);
        }
        RequireNifHeader(read.Data);

        using var browser = OpenReader(session, read, texturePaths, out var refused);
        cancellationToken.ThrowIfCancellationRequested();
        var result = browser.BuildViewerSceneWithDiagnostics(read.Data, node.Name, ModelPath(session, read));
        cancellationToken.ThrowIfCancellationRequested();

        // A model refused by name (a skinned Oblivion Xbox 360 model) says why on the tile and in the pane, as the
        // other refusals here do, rather than reading as a model without geometry.
        if (result.Refusal is { } refusal)
            throw new InvalidDataException(refusal);
        if (!withDetails)
            return new AssetNifPreview(result, null, []);

        // A container's scene names no texture path: its plan's one mount (the container) is where its textures are read.
        string[] sources = browser.TexturePaths is { Length: > 0 } paths
            ? [.. paths]
            : result.Scene?.TexturePlan?.Mounts.Select(static mount => mount.Path).ToArray() ?? [];
        return new AssetNifPreview(result, NifBrowserService.GetNifInfo(read.Data, node.Name), sources)
        {
            HeaderFormat = AssetConsoleFormats.IsCandidate(node)
                ? AssetConsoleFormats.Describe(node, read.Data, AssetConsoleFormatCensus.IsPs3Source)
                : AssetConsoleFormat.None,
            TextureOverrideRefused = refused
        };
    }

    /// <summary>The bounded read of a NIF occurrence from this session's tree, checked before anything is built.</summary>
    /// <param name="session">The exact source held by the caller's browse lease.</param>
    /// <param name="node">A named NIF occurrence belonging to that session.</param>
    /// <param name="cancellationToken">Selection and source retirement cancellation.</param>
    /// <returns>The bytes and the entry (winning layer and path) that served them.</returns>
    /// <exception cref="ArgumentException">The node is not a NIF from this session.</exception>
    /// <exception cref="InvalidDataException">The input is unavailable, oversized or has no physical source.</exception>
    internal static GameFileReadResult ReadModel(AssetBrowseSession session, AssetNode node,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(node);
        cancellationToken.ThrowIfCancellationRequested();
        var root = node;
        while (root.Parent is not null) root = root.Parent;
        if (!ReferenceEquals(root, session.Root) || !IsCandidate(node))
            throw new ArgumentException("The model is not a NIF occurrence from this source tree.", nameof(node));

        var read = session.FileSystem.TryReadAllBytesBounded(node.VirtualPath, MaximumSourceBytes);
        cancellationToken.ThrowIfCancellationRequested();
        if (read is null)
            throw new InvalidDataException("NIF preview input is unavailable or exceeds the 64 MiB preparation limit.");
        if (!Path.IsPathFullyQualified(read.Entry.Source))
            throw new InvalidDataException("The NIF's winning physical source is unavailable.");
        return read;
    }

    /// <summary>Refuses bytes that do not open with a NetImmerse or Gamebryo header.</summary>
    /// <exception cref="InvalidDataException">The bytes are not a NIF.</exception>
    internal static void RequireNifHeader(byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (!data.AsSpan().StartsWith("NetImmerse File Format"u8) &&
            !data.AsSpan().StartsWith("Gamebryo File Format"u8))
            throw new InvalidDataException("The selected file does not contain a NIF header.");
    }

    /// <summary>
    ///     Opens the reader for a model <see cref="ReadModel" /> returned: the dump's recovered-model reader when the dump
    ///     served it, otherwise the reader the winning layer's route names (<see cref="AssetNifModelSource" />). The caller
    ///     owns and disposes it.
    /// </summary>
    /// <param name="session">The session the model was read from.</param>
    /// <param name="read">The read.</param>
    /// <param name="texturePaths">Texture sources of the person's choosing, or null or empty for the automatic ones.</param>
    /// <param name="refused">
    ///     True when texture sources were given for a member read in place inside a container; the automatic sources
    ///     are used instead.
    /// </param>
    /// <returns>The companion reader.</returns>
    internal static NifBrowserService OpenReader(AssetBrowseSession session, GameFileReadResult read,
        IReadOnlyList<string>? texturePaths, out bool refused)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(read);
        // Read.Entry, not the catalog's earlier stat, identifies a fallback winning layer. Chosen texture sources reach
        // the directory and archive routes; a member read in place inside a container keeps that container's textures.
        var dump = session.FileSystem as DumpAssetFileSystem;
        var fromDump = dump is not null && read.Entry.Source == dump.Label;
        var chosen = texturePaths is { Count: > 0 } ? texturePaths : null;
        refused = chosen is not null && !fromDump && !AssetNifModelSource.TakesTextureOverride(read.Entry.Source);
        if (refused)
            chosen = null;
        return fromDump
            ? dump!.OpenRecoveredModel(chosen) : AssetNifModelSource.Open(read.Entry.Source, chosen);
    }

    /// <summary>The path a reader resolves a read model's companions against: a dump names its models its own way.</summary>
    internal static string ModelPath(AssetBrowseSession session, GameFileReadResult read)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(read);
        return session.FileSystem is DumpAssetFileSystem
            ? DumpAssetFileSystem.ModelPath(read.Entry.Path) : read.Entry.Path;
    }
}
