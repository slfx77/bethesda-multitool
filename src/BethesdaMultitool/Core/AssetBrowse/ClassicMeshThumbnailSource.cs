using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Formats.Archives;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Vfs;
using Slfx77.Multitool.Core.Caching;
using Slfx77.Multitool.Core.Documents;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     The gallery tile of a Daggerfall, Battlespire, Redguard, Brotherhood of Steel or Van Buren mesh: which nodes ask
///     for one
///     (by name, never by reading), the preparation (one bounded read, then the preview's own
///     <see cref="ClassicMeshPreviewSource" /> scene), the persistent identity (the drawn scene, digested) and the
///     reasons a tile is not drawn.
///     <para>
///         The tile is lit by the neutral preview light the pane gives a classic mesh
///         (<see cref="BethesdaViewerPreviewLightPolicy" />): ours, not any game's.
///     </para>
///     <para>
///         ⚑ The tile looks from the eye <see cref="ClassicMeshThumbnailEye" /> chooses for the prepared scene (best
///         octant, 2026-11-24; <see cref="ClassicMeshTilePreparation.Eye" />), where every other model tile keeps the
///         fixed (-1, 1, 1). ⛔ Until then (rule v1) a classic tile always looked from (-1, 1, 1), so a single-sided
///         mesh authored upside down showed nothing or a sliver (Battlespire's 1CHAMTEL.3D and 1CORR12.3D).
///     </para>
/// </summary>
internal static class ClassicMeshThumbnailSource
{
    /// <summary>
    ///     The versioned tile rule; bump it when the route, the eye rule or the capture profile changes. v6: the plain
    ///     clamp replaces GammaAces (owner ruling of December 17, 2026).
    /// </summary>
    internal const string Rule = "bmt-classic-mesh-tile/v6;ClassicMeshPreviewSource.LoadFromBytes;" +
                                 "CreateModelThumbnailFrame;ClassicMeshThumbnailEye.best-octant-2x;" +
                                 "straight-alpha-or-stated-backdrop-unstored;msaa4;hdr-clamp;rgba8";

    /// <summary>The decline of an entry that is not a mesh this build reads.</summary>
    internal const string NotAMeshKey = "AssetGallery_ClassicMeshNotRead";

    /// <summary>The decline of an entry over the preview's read budget, with both sizes.</summary>
    internal const string TooLargeKey = "AssetGallery_ClassicMeshTooLarge";

    /// <summary>The light the pane and the capture give a classic mesh (the preview light policy's, ours).</summary>
    internal static BethesdaViewerPreviewLightRig PreviewLight =>
        BethesdaViewerPreviewLightPolicy.Resolve(BethesdaViewerScenePurpose.ClassicMesh, qualifiedActor: false);

    /// <summary>
    ///     A model named .3D, .3DC or .B3D, an ARCH3D record named by its object id (44005, 44005~1), an object mesh
    ///     of a Brotherhood of Steel clump (<see cref="AssetNode.IsClumpMesh" />), or a model of an Oblivion PSP pack
    ///     (<see cref="AssetNode.ModelAddress" />).
    /// </summary>
    /// <param name="node">The gallery node.</param>
    /// <returns>Whether the node asks for a classic mesh tile; nothing is read.</returns>
    internal static bool IsCandidate(AssetNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (node.Kind != AssetNodeKind.Model)
        {
            return false;
        }

        if (node.IsClumpMesh || node.ModelAddress is not null)
        {
            return true;
        }

        var extension = Path.GetExtension(node.Name);
        return extension.Equals(".3d", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".3dc", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".b3d", StringComparison.OrdinalIgnoreCase) ||
               (extension.Length == 0 && XnGineBsaBackend.TryParseNumberedName(node.Name, out _, out _));
    }

    /// <summary>Reads the node once within the preview's budget and adapts it as the preview does.</summary>
    /// <param name="session">The browse session the node belongs to.</param>
    /// <param name="node">A node <see cref="IsCandidate" /> admits.</param>
    /// <param name="token">The gallery's cancellation; observed before and after the read and by the reader.</param>
    /// <returns>The prepared scene, or why there is none.</returns>
    /// <exception cref="ArgumentException">The node is not a classic mesh candidate.</exception>
    internal static ClassicMeshTilePreparation Prepare(AssetBrowseSession session, AssetNode node,
        CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(node);
        if (!IsCandidate(node))
        {
            throw new ArgumentException("The node is not a classic mesh.", nameof(node));
        }

        token.ThrowIfCancellationRequested();
        long budget = ClassicMeshPreviewSource.ReadBudget(node.Name);
        GameFileReadResult? read;
        try
        {
            read = session.FileSystem.TryReadAllBytesBounded(node.VirtualPath, budget);
        }
        catch (Exception failure) when (failure is InvalidDataException or NotSupportedException or IOException
                                            or ArgumentException)
        {
            return new(ClassicMeshTileOutcome.Unreadable, null, null, failure.Message, node.Size, budget);
        }

        token.ThrowIfCancellationRequested();
        if (read is null)
        {
            var outcome = node.Size > budget ? ClassicMeshTileOutcome.TooLarge : ClassicMeshTileOutcome.Unreadable;
            return new(outcome, null, null, null, node.Size, budget);
        }

        // A merged file system falls through to a lower layer's copy when the listed one is over the budget; that copy
        // is not the file the node lists (nor the one the pane draws), so it is not prepared. The tree's head reader
        // refuses the same fall-through with the same comparison (AssetTreeBuilder.HeadReader).
        if (!string.Equals(read.Entry.Source, node.Source, StringComparison.Ordinal))
        {
            var outcome = node.Size > budget ? ClassicMeshTileOutcome.TooLarge : ClassicMeshTileOutcome.Unreadable;
            return new(outcome, null, null, null, node.Size, budget);
        }

        var bytes = read.Data;
        if (!ClassicMeshPreviewSource.CanReadMesh(node, bytes))
        {
            return new(ClassicMeshTileOutcome.NotAMesh, null, read, null, node.Size, budget);
        }

        try
        {
            var scene = ClassicMeshPreviewSource.LoadFromBytes(session, node, bytes, null, token);
            return scene is { MeshParts.Count: > 0 }
                ? new(ClassicMeshTileOutcome.Prepared, scene, read, null, node.Size, budget)
                {
                    Eye = ClassicMeshThumbnailEye.For(scene)
                }
                : new(ClassicMeshTileOutcome.Failed, null, read, null, node.Size, budget);
        }
        catch (Exception failure) when (failure is InvalidDataException or NotSupportedException or IOException
                                            or ArgumentException or InvalidOperationException)
        {
            return new(ClassicMeshTileOutcome.Failed, null, read, failure.Message, node.Size, budget);
        }
    }

    /// <summary>The tile a preparation that is not <see cref="ClassicMeshTileOutcome.Prepared" /> shows.</summary>
    /// <param name="prepared">A preparation without a scene.</param>
    /// <param name="sourceRoot">
    ///     The opened source's full path, or null: a reader's failure names a local file inside it, never by its drive
    ///     path (<see cref="AssetModelTileDiagnostic.RenderFailed" />).
    /// </param>
    /// <returns>A decline with its reason, the failure marker, or the ordinary "no preview".</returns>
    internal static AssetThumbnailResult Unprepared(ClassicMeshTilePreparation prepared, string? sourceRoot = null)
    {
        ArgumentNullException.ThrowIfNull(prepared);
        return prepared.Outcome switch
        {
            ClassicMeshTileOutcome.Unreadable => AssetThumbnailResult.None,
            ClassicMeshTileOutcome.TooLarge => Declined(DocumentText.Resource(TooLargeKey, prepared.Bytes,
                prepared.Budget)),
            ClassicMeshTileOutcome.NotAMesh => Declined(DocumentText.Resource(NotAMeshKey)),
            ClassicMeshTileOutcome.Failed => new(null, null, null, prepared.Detail is { } message
                ? AssetModelTileDiagnostic.RenderFailed(message, sourceRoot)
                : DocumentText.Resource("AssetPreview_NoModelGeometry"), false),
            _ => throw new InvalidOperationException("A prepared scene has a tile to capture.")
        };

        static AssetThumbnailResult Declined(DocumentText reason) =>
            new(null, null, null, reason, false) { Declined = true };
    }

    /// <summary>
    ///     The persistent key of a prepared tile: the tile rule, the light, the eye, the code identity and the digest of
    ///     the drawn scene, with the source occurrence, the mesh bytes, the size and the scale; null when the
    ///     preparation has no scene or the identity does not fit the store.
    /// </summary>
    /// <param name="prepared">The preparation.</param>
    /// <param name="sourcePath">The session's fully qualified source path.</param>
    /// <param name="requestedPath">The node's virtual path.</param>
    /// <param name="pixels">The tile's square pixel size.</param>
    /// <param name="scale">The display scale.</param>
    /// <param name="code">The code identity (the module version ids of BMT, DDXConv and Shared's core).</param>
    /// <param name="light">The light the capture draws with.</param>
    /// <returns>The key, or null.</returns>
    internal static ThumbnailCacheKey? Identity(ClassicMeshTilePreparation prepared, string sourcePath,
        string requestedPath, int pixels, double scale, Guid code, BethesdaViewerPreviewLightRig light)
    {
        ArgumentNullException.ThrowIfNull(prepared);
        if (prepared is not { Outcome: ClassicMeshTileOutcome.Prepared, Scene: { } scene, Read: { } read })
        {
            return null;
        }

        var recipe = string.Create(CultureInfo.InvariantCulture,
            $"{Rule};{LightToken(light)};{EyeToken(prepared.Eye)};code={code:N};scene={SceneDigest(scene)}");
        return PersistentThumbnailKey.TryCreate(recipe, sourcePath, requestedPath, read, pixels, scale,
            ClassicMeshPreviewSource.AnimatedMeshProbeBudget);
    }

    /// <summary>Stored only from the admitted transparent profile with complete, empty texture-plan reads.</summary>
    /// <param name="profileAdmitted">Whether the capture's effective profile admits persistence.</param>
    /// <param name="statedBackdrop">Whether the tile was drawn opaque over the stated backdrop.</param>
    /// <param name="textureReads">The capture's texture-plan read count, or null when reads were incomplete.</param>
    /// <returns>Whether the tile may be stored.</returns>
    internal static bool MayStore(bool profileAdmitted, bool statedBackdrop, int? textureReads) =>
        profileAdmitted && !statedBackdrop && textureReads == 0;

    /// <summary>The light as the tile rule spells it, from its own values.</summary>
    /// <param name="light">The light.</param>
    /// <returns>The token, round-trip formatted.</returns>
    internal static string LightToken(BethesdaViewerPreviewLightRig light)
    {
        var key = light.KeyDirection;
        return string.Create(CultureInfo.InvariantCulture,
            $"light=key({key.X:R},{key.Y:R},{key.Z:R})x{light.KeyStrength:R}+ambient{light.AmbientStrength:R}");
    }

    /// <summary>The eye as the tile rule spells it: the direction from the scene's center toward the camera.</summary>
    /// <param name="eye">The prepared tile's <see cref="ClassicMeshTilePreparation.Eye" />.</param>
    /// <returns>The token, round-trip formatted.</returns>
    internal static string EyeToken(Vector3 eye) =>
        string.Create(CultureInfo.InvariantCulture, $"eye=({eye.X:R},{eye.Y:R},{eye.Z:R})");

    /// <summary>SHA-256 (lower-case hex) of what the capture draws from: parts, generated textures, notes.</summary>
    /// <param name="scene">The prepared scene.</param>
    /// <returns>The digest.</returns>
    internal static string SceneDigest(BethesdaViewerScene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        AppendInt(hash, scene.MeshParts.Count);
        foreach (var part in scene.MeshParts)
        {
            AppendString(hash, part.Name);
            var world = part.NodeIndex is int index && index >= 0 && index < scene.Nodes.Count
                ? scene.Nodes[index].WorldTransform
                : Matrix4x4.Identity;
            AppendFloats(hash, [
                world.M11, world.M12, world.M13, world.M14, world.M21, world.M22, world.M23, world.M24,
                world.M31, world.M32, world.M33, world.M34, world.M41, world.M42, world.M43, world.M44
            ]);
            var submesh = part.Submesh;
            AppendFloats(hash, submesh.Positions);
            AppendFloats(hash, submesh.Normals ?? []);
            AppendFloats(hash, submesh.UVs ?? []);
            AppendInt(hash, submesh.Triangles.Length);
            hash.AppendData(MemoryMarshal.AsBytes(submesh.Triangles.AsSpan()));
            AppendString(hash, submesh.DiffuseTexturePath ?? string.Empty);
            if (submesh is { UseVertexColors: true, VertexColors: { } colors })
            {
                AppendInt(hash, colors.Length);
                hash.AppendData(colors);
            }

            AppendInt(hash, submesh.IsEmissive ? 1 : 0);
            AppendInt(hash, submesh.IsDoubleSided ? 1 : 0);
            AppendInt(hash, submesh.HasAlphaTest
                ? 1 | (submesh.AlphaTestFunction << 8) | (submesh.AlphaTestThreshold << 16)
                : 0);
            AppendInt(hash, submesh.HasAlphaBlend
                ? 1 | (submesh.SrcBlendMode << 8) | (submesh.DstBlendMode << 16)
                : 0);
        }

        var textures = scene.GeneratedTextures.OrderBy(static pair => pair.Key, StringComparer.Ordinal).ToArray();
        AppendInt(hash, textures.Length);
        foreach (var (path, texture) in textures)
        {
            AppendString(hash, path);
            AppendInt(hash, texture.Width);
            AppendInt(hash, texture.Height);
            hash.AppendData(SHA256.HashData(texture.Pixels));
        }

        AppendInt(hash, scene.SourceNotes.Count);
        foreach (var note in scene.SourceNotes)
        {
            AppendString(hash, note);
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    private static void AppendInt(IncrementalHash hash, int value)
    {
        Span<byte> bytes = stackalloc byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(bytes, value);
        hash.AppendData(bytes);
    }

    private static void AppendString(IncrementalHash hash, string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        AppendInt(hash, bytes.Length);
        hash.AppendData(bytes);
    }

    private static void AppendFloats(IncrementalHash hash, float[] values)
    {
        AppendInt(hash, values.Length);
        hash.AppendData(MemoryMarshal.AsBytes(values.AsSpan()));
    }
}
