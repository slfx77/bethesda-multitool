// SPDX-License-Identifier: 0BSD
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Nif.Materials;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Games;
using Slfx77.Multitool.Core.Caching;
using Slfx77.Multitool.Core.Media;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>Reuses the application's pixel and dependency stores for source-qualified NIF initial-pose tiles.</summary>
/// <remarks>
/// Preparation runs afresh before lookup and states the exact primary, skeleton, rigid sibling,
/// external geometry and material bytes used for the fixed initial pose (the geometry, its first embedded clip at
/// display time zero included). Native texture reads, including misses,
/// are verified by content on every disk lookup. No archive-size or modification-time shortcut is used.
/// Other models remain viewable without persistence. The actor manifest codec is a generic dependency
/// list; model-prefixed identities keep these entries disjoint without a second cache or pixel budget.
/// </remarks>
internal sealed class AssetModelThumbnailPersistence(ApplicationThumbnailCache pixels, ActorTileManifestStore manifests)
{
    // v4: Fallout 4 lighting materials are read (FO4-MATERIALS: Fallout4.exe's material precedence and light pass), so
    // stored Fallout 4 model tiles miss.
    // v5 (MODEL-PREVIEWS): raw NIFs take the brighter preview light of BethesdaViewerPreviewLightPolicy, and
    // an embedded clip is drawn as clip 0 paused at display time zero and may now be stored; every model tile
    // misses once.
    // v6 (owner ruling of December 17, 2026): model tiles end with the plain clamp, not GammaAces; every model tile
    // misses once.
    private const string Rule = "bmt-nif-tile/v6;initial-pose-time-zero;embedded-clip0-display-time-zero;" +
        "fallout-linear-skin;fallout4-lighting-read;iso-front-lower-left;" +
        BethesdaViewerPreviewLightPolicy.ModelRigToken + ";msaa4;hdr-clamp;rgba8";

    /// <summary>
    ///     Marks a tile drawn opaque over the stated backdrop; bump it when the backdrop changes. v2: the gray the plain
    ///     clamp shows as 128 (v1 was the scene gray 0.425 under GammaAces).
    /// </summary>
    internal const string StatedBackdropTileRule = "stated-backdrop/v2;display-gray128;opaque";

    // Starfield tiles alone draw the upper layers of layered materials (SF-LAYERS Part B), so only their identities
    // take this marker and the owner answers in force: stored Starfield tiles miss once, and every other game's
    // tiles keep their keys. A changed owner answer changes the answer string, and so the identity, with no rule bump.
    // The answers were read in Starfield.exe (SF-LAYERS part-b2).
    // v2: the viewer routes now draw the stack (SF-FAMILY-GATE: the material's own normal request no longer keeps a
    // Starfield model off the Starfield program); v1 tiles were drawn by the generic program.
    // v3: opacity texture bindings normalize the authored Data\Textures prefix; old tiles can retain unchanged
    // missing-read receipts and opaque leaf cards, so invalidate Starfield pixels without changing mesh data.
    internal const string StarfieldLayerStackTileRule = "starfield-layer-stack/v3";

    // Fallout 4 tiles draw every mesh detail step (FO4-MESHLOD: a BSMeshLODTriShape draws Fallout4.exe's level 3, the
    // first size[0] + size[1] + size[2] stored triangles), so only their identities take this marker: stored Fallout 4
    // tiles miss once, every other game's tiles keep their keys.
    internal const string Fallout4MeshLodTileRule = "fallout4-mesh-lod-level3/v1";

    // Empty FO4 lighting slot zero now uses the original diffuse default rather than white. This is a binding
    // correction, not a decoded geometry change: invalidate only Fallout 4 pixel identities, once.
    /// <summary>Versions only Fallout 4 model pixels after the empty-diffuse binding correction.</summary>
    internal const string Fallout4DefaultDiffuseTileRule = "fallout4-default-diffuse/v1";

    /// <summary>
    ///     Marks a scene holding a FO3/FNV hair-program part that blends (FalloutHairAlphaPolicy). Such parts drew with
    ///     alpha to coverage, or as a sorted blend with z-write off when no name hinted at hair, before they took the
    ///     engine's blend, so only these identities take the marker and their stored tiles miss once; every other
    ///     model keeps its bytes.
    /// </summary>
    internal const string FalloutHairEngineBlendTileRule = "fallout-hair-engine-blend/v1";

    /// <summary>
    ///     Marks the declared texture source of a model read in place inside a container (NESTED-ARCHIVE-PREVIEW): it
    ///     names no texture path, so its plan's mounts (kind and path) are written instead. Only such a scene writes
    ///     it, so every other model's identity keeps its bytes.
    /// </summary>
    internal const string TexturePlanMountsTileRule = "texture-plan-mounts/v1";

    /// <summary>Encodes every fixed capture input plus the same-read primary content and selected occurrence.</summary>
    internal static byte[]? Identity(NifBrowserViewerSceneBuildResult prepared, string source, string path,
        string primarySha256, int extent, double scale, Guid code, bool statedBackdrop = false)
    {
        if (prepared.PreparationSha256 is not { Length: 64 } preparationHash ||
            !prepared.ExternalGeometry.IsComplete || prepared.Scene is not { GeneratedTextures.Count: 0 } scene)
            return null;
        ArgumentOutOfRangeException.ThrowIfLessThan(extent, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(extent, 1024);
        if (!double.IsFinite(scale) || scale <= 0) throw new ArgumentOutOfRangeException(nameof(scale));
        using var buffer = new MemoryStream();
        using (var writer = new BinaryWriter(buffer, new UTF8Encoding(false, true), leaveOpen: true))
        {
            writer.Write(Rule);
            writer.Write(code.ToByteArray());
            writer.Write(source);
            writer.Write(path);
            writer.Write(Convert.FromHexString(primarySha256));
            writer.Write(Convert.FromHexString(preparationHash));
            writer.Write(extent);
            writer.Write(scale);
            writer.Write((int)scene.Game);
            if (scene.Game == BethesdaGame.Starfield)
            {
                writer.Write(StarfieldLayerStackTileRule + ";" + StarfieldBlenderParameterMap.OwnerAnswerRevision);
            }
            if (scene.Game == BethesdaGame.Fallout4)
            {
                writer.Write(Fallout4MeshLodTileRule + ";" + Fallout4DefaultDiffuseTileRule);
            }
            if (scene.MeshParts.Any(static part =>
                    FalloutHairAlphaPolicy.TakesEngineBlend(part.Submesh.FalloutHair, part.Submesh.HasAlphaBlend)))
            {
                writer.Write(FalloutHairEngineBlendTileRule);
            }
            writer.Write(AssetSourcePlan.DeclaredOrderPolicy);
            writer.Write(scene.TextureSourcePaths.Count);
            foreach (var textureSource in scene.TextureSourcePaths) writer.Write(textureSource);
            if (scene.TextureSourcePaths.Count == 0 && scene.TexturePlan is { Mounts.Length: > 0 } plan)
            {
                writer.Write(TexturePlanMountsTileRule);
                writer.Write(plan.Mounts.Length);
                foreach (var mount in plan.Mounts)
                {
                    writer.Write(mount.Kind.ToString());
                    writer.Write(mount.Path);
                }
            }
            if (statedBackdrop) writer.Write(StatedBackdropTileRule);
        }
        return buffer.Length <= ThumbnailCacheKey.MaximumIdentityBytes ? buffer.ToArray() : null;
    }

    /// <summary>Loads only after every native texture read or missing lookup still agrees with current sources.</summary>
    internal DecodedImage? TryLoad(byte[] identity, string primarySha256, AssetSourcePlan texturePlan,
        int extent, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var dependencies = manifests.TryLoad(ManifestKey(identity));
        if (dependencies is null || !HasPrimary(dependencies, primarySha256)) return null;
        using var textures = new AssetSelectionSession(texturePlan, token);
        foreach (var dependency in dependencies.Items)
        {
            token.ThrowIfCancellationRequested();
            if (dependency.Kind == ActorTileDependencyKind.MeshRead) continue;
            if (dependency.Kind != ActorTileDependencyKind.TextureRead) return null;
            var receipt = textures.Read(dependency.RequestedPath, cancellationToken: token).Receipt;
            var observed = ActorTileDependencySet.TryCreate([], [receipt], [], out _);
            if (observed is null || !dependency.Matches(observed.Items[0])) return null;
        }
        var key = ActorTilePersistentKeys.TryTileKey(identity, dependencies);
        var image = key is null ? null : pixels.TryOpen(token)?.TryRead(key, token);
        return image is not null && image.Width == extent && image.Height == extent ? image : null;
    }

    /// <summary>
    ///     Tries the transparent identity, then the stated-backdrop identity of the same model. A null backdrop
    ///     identity (the marker would push it past the identity limit) leaves the transparent lookup alone.
    /// </summary>
    internal AssetModelTileHit? TryLoadAny(byte[] identity, byte[]? backdropIdentity, string primarySha256,
        AssetSourcePlan texturePlan, int extent, CancellationToken token)
    {
        if (TryLoad(identity, primarySha256, texturePlan, extent, token) is { } transparent)
            return new AssetModelTileHit(transparent, false);
        if (backdropIdentity is null) return null;
        return TryLoad(backdropIdentity, primarySha256, texturePlan, extent, token) is { } backdrop
            ? new AssetModelTileHit(backdrop, true)
            : null;
    }

    /// <summary>Stores retired native pixels only with complete reads and the admitted effective capture profile.</summary>
    internal bool TryStore(byte[] identity, string primarySha256, IReadOnlyList<AssetSelectionReceipt>? reads,
        bool profileAdmitted, DecodedImage image, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!profileAdmitted || reads is null) return false;
        var textures = reads.Count == 0 ? null : ActorTileDependencySet.TryCreate([], reads, [], out _);
        if (reads.Count != 0 && textures is null) return false;
        var primary = new ActorTileDependency(ActorTileDependencyKind.MeshRead, "primary.nif", 0,
            ActorTileDependencyOutcome.Read, primarySha256);
        var dependencies = ActorTileDependencySet.FromItems([primary, .. textures?.Items ?? []]);
        if (dependencies is null) return false;
        var key = ActorTilePersistentKeys.TryTileKey(identity, dependencies);
        if (key is null || pixels.TryOpen(token)?.TryStore(key, image, token) != true) return false;
        token.ThrowIfCancellationRequested();
        manifests.Store(ManifestKey(identity), dependencies);
        return true;
    }

    /// <summary>The one primary marker records bytes already verified during fresh preparation.</summary>
    private static bool HasPrimary(ActorTileDependencySet dependencies, string hash) =>
        dependencies.Items.Count(item => item.Kind == ActorTileDependencyKind.MeshRead) == 1 &&
        dependencies.Items.Any(item => item is
            { Kind: ActorTileDependencyKind.MeshRead, RequestedPath: "primary.nif", MaximumBytes: 0,
                Outcome: ActorTileDependencyOutcome.Read } && item.PayloadSha256 == hash);

    /// <summary>Models share the bounded manifest store but never an actor's lookup namespace.</summary>
    private static string ManifestKey(byte[] identity) => Rule + ";" + Convert.ToHexStringLower(SHA256.HashData(identity));
}
