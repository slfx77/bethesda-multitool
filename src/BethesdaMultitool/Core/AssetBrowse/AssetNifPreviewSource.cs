using BethesdaMultitool.Core.Formats.Esm.Export.ModelExport;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>Prepares an Assets selection with the same native NIF adapter as the Mesh Viewer.</summary>
/// <remarks>
/// The caller retains the browse session while preparation runs off the UI thread. Primary bytes and
/// their winning source come from one bounded VFS read. The temporary browser service resolves the
/// same texture, external-geometry and model-family companions as the Mesh Viewer; the returned
/// scene owns its managed geometry and stores source paths, not borrowed service handles. The winning
/// layer picks the service (<see cref="AssetNifModelSource" />): a loose root, an archive file, or a
/// member read in place inside a container (an installer set's Morrowind.bsa), whose scene carries a
/// texture plan naming the container's mount instead of a texture path.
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

        primarySha256 = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(read.Data));
        winningSource = read.Entry.Source;
        var dump = session.FileSystem as DumpAssetFileSystem;
        if (dump is not null && node.IsRecoveredRuntimeMesh && dump.TryGetMesh(node.Name, out var mesh) && mesh is not null)
        {
            var scene = BethesdaViewerSceneGlbAdapter.FromGlbScene(MeshGlbExporter.BuildScene(mesh, node.Name),
                node.Name, BethesdaViewerScenePurpose.StandaloneGeometry);
            // The recovered GLB contains the complete geometry for this scene. It has no sidecar inputs.
            return new NifBrowserViewerSceneBuildResult(scene, new NifExternalGeometryDiagnostics([], []))
            {
                PreparationSha256 = primarySha256
            };
        }
        if (!read.Data.AsSpan().StartsWith("NetImmerse File Format"u8) &&
            !read.Data.AsSpan().StartsWith("Gamebryo File Format"u8))
            throw new InvalidDataException("The selected file does not contain a NIF header.");

        // Read.Entry, not the catalog's earlier stat, identifies a fallback winning layer.
        using var browser = dump is not null && read.Entry.Source == dump.Label
            ? dump.OpenRecoveredModel() : AssetNifModelSource.Open(read.Entry.Source);
        cancellationToken.ThrowIfCancellationRequested();
        var result = browser.BuildViewerSceneWithDiagnostics(read.Data, node.Name,
            dump is null ? read.Entry.Path : DumpAssetFileSystem.ModelPath(read.Entry.Path));
        cancellationToken.ThrowIfCancellationRequested();

        // A model refused by name (a skinned Oblivion Xbox 360 model) says why on the tile and in the pane, as the
        // other refusals here do, rather than reading as a model without geometry.
        if (result.Refusal is { } refusal)
            throw new InvalidDataException(refusal);
        return result;
    }
}
