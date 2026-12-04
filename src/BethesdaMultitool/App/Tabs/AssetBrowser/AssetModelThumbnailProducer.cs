// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using Slfx77.Multitool.Core.Caching;
using Slfx77.Multitool.Core.Documents;
using Slfx77.Multitool.Core.Media;

namespace BethesdaMultitool;

/// <summary>
/// Captures Assets NIF and classic mesh tiles through the same native adapter and renderer as the selected preview.
/// </summary>
/// <remarks>
/// Shared's gallery owns admission, bounded resident artwork and stale-publication checks. This producer
/// borrows that gallery's exact browse lease until its worker and native retirement drain. The capture
/// thread starts only on the first model request. Complete model preparations reuse the application's
/// persistent cache after companion/material and native texture content verification.
/// Unstated or incomplete inputs remain memory-only. A Daggerfall, Battlespire or Redguard mesh takes the
/// preview's own classic scene (ClassicMeshThumbnailSource) and an identity that digests that scene, and is drawn
/// from the eye its preparation chose (ClassicMeshTilePreparation.Eye); every other model keeps the fixed tile eye.
/// </remarks>
internal sealed class AssetModelThumbnailProducer : IAsyncDisposable
{
    internal static bool IsCandidate(AssetNode node) => AssetNifPreviewSource.IsCandidate(node) ||
        ClassicMeshThumbnailSource.IsCandidate(node) || StarfieldMeshPreviewSource.IsCandidate(node);

    private readonly Lazy<NativeCaptureWorker<AssetNode, AssetThumbnailResult>> _worker;

    /// <summary>Captures one source and output extent without opening files or allocating a graphics device.</summary>
    internal AssetModelThumbnailProducer(AssetBrowseSession source, int pixels, double scale)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentOutOfRangeException.ThrowIfLessThan(pixels, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(pixels, 1024);
        _worker = new(() => new NativeCaptureWorker<AssetNode, AssetThumbnailResult>(
            (node, token) => RenderCore(source, node, pixels, scale, token),
            NpcNativeCapture12.RetryRetirementOnCurrentThread));
    }

    /// <summary>Runs on the gallery worker and returns pixels only after source-bound capture has retired.</summary>
    internal AssetThumbnailResult Render(AssetNode node, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        return _worker.Value.Render(node, token);
    }

    /// <summary>Called after gallery drain; a failed native release remains retryable on the same thread.</summary>
    public ValueTask DisposeAsync() => _worker.IsValueCreated ? _worker.Value.DisposeAsync() : ValueTask.CompletedTask;

    private static AssetThumbnailResult RenderCore(AssetBrowseSession source, AssetNode node, int pixels, double scale,
        CancellationToken token)
    {
        try
        {
            if (StarfieldMeshPreviewSource.IsCandidate(node))
            {
                var read = StarfieldMeshPreviewSource.Read(source, node, token);
                var key = NativeActorTilePersistencePolicy.HasDefaultEnvironment()
                    ? StarfieldMeshPreviewSource.TileKey(source, node, read, pixels, scale, ActorTilePersistentKeys.CodeIdentity)
                    : null;
                return RenderSelfContained(node, pixels, key,
                    () => StarfieldMeshPreviewSource.CreateScene(node.Name, read, token), token,
                    DocumentText.Resource(StarfieldMeshPreviewSource.MaterialNoteKey));
            }
            if (ClassicMeshThumbnailSource.IsCandidate(node))
            {
                var classic = ClassicMeshThumbnailSource.Prepare(source, node, token);
                if (classic.Scene is not { MeshParts.Count: > 0 } classicScene)
                {
                    // The log keeps a reader's failure whole; the tile names any local file inside the opened source.
                    if (classic is { Outcome: ClassicMeshTileOutcome.Failed, Detail: { } detail })
                        Logger.Instance.Warn("[AssetBrowser] Classic model tile failed for {0}: {1}", node.VirtualPath,
                            detail);
                    return ClassicMeshThumbnailSource.Unprepared(classic, source.SourcePath);
                }
                var key = NativeActorTilePersistencePolicy.HasDefaultEnvironment()
                    ? ClassicMeshThumbnailSource.Identity(classic, source.SourcePath, node.VirtualPath, pixels, scale,
                        ActorTilePersistentKeys.CodeIdentity, ClassicMeshThumbnailSource.PreviewLight)
                    : null;
                return RenderSelfContained(node, pixels, key, () => classicScene, token, eyeDirection: classic.Eye);
            }

            var prepared = AssetNifPreviewSource.Load(source, node, token, out var primaryHash, out var physicalSource);
            if (prepared.Scene is not { MeshParts.Count: > 0 } scene)
                return new(null, null, null, DocumentText.Resource("AssetPreview_NoModelGeometry"), false);
            var identity = NativeActorTilePersistencePolicy.HasDefaultEnvironment()
                ? AssetModelThumbnailPersistence.Identity(prepared, physicalSource, node.VirtualPath, primaryHash,
                    pixels, scale, ActorTilePersistentKeys.CodeIdentity)
                : null;
            // MODEL-PREVIEWS: the same model drawn opaque over the stated backdrop has its own identity, so a
            // stored backdrop tile comes back with its label. It can be null where the transparent one is not (the
            // marker passes the identity limit): the transparent lookup and store then stay as they were.
            var backdropIdentity = identity is null
                ? null
                : AssetModelThumbnailPersistence.Identity(prepared, physicalSource, node.VirtualPath, primaryHash,
                    pixels, scale, ActorTilePersistentKeys.CodeIdentity, statedBackdrop: true);
            AssetModelThumbnailPersistence? persistence = null;
            if (identity is not null)
            {
                // Same declared texture-source order, now retaining same-read content receipts. A model read in place
                // inside a container already carries the plan naming the container's mount (NESTED-ARCHIVE-PREVIEW);
                // a plan of its empty texture paths would draw it untextured and store that tile.
                scene.TexturePlan ??= AssetSourcePlan.FromPaths(scene.TextureSourcePaths);
                try
                {
                    if (ApplicationThumbnailStorage.ActorTileManifests is { } manifests)
                    {
                        persistence = new(ApplicationThumbnailStorage.Thumbnails, manifests);
                        if (persistence.TryLoadAny(identity, backdropIdentity, primaryHash, scene.TexturePlan, pixels,
                                token) is { } hit && NativeActorTilePersistencePolicy.HasDefaultEnvironment())
                        {
                            Logger.Instance.Info("[AssetBrowser] Verified model tile disk hit: {0}, {1}px{2}.",
                                node.VirtualPath, pixels, hit.StatedBackdrop ? ", stated backdrop" : string.Empty);
                            var stored = hit.Image;
                            return new(new RgbaThumbnail(stored.Width, stored.Height, stored.Pixels.ToArray()),
                                null, null, AssetModelTileDiagnostic.For(hit.StatedBackdrop, prepared.ConversionWarning), false);
                        }
                    }
                }
                catch (Exception failure) when (IsOptionalCacheFailure(failure))
                {
                    Logger.Instance.Warn("[AssetBrowser] Model tile cache read unavailable: {0}", failure.Message);
                }
            }
            var captured = NpcNativeCapture12.CapturePreparedModelWithDependencies(scene, pixels, token);
            var image = captured.Sprite;
            token.ThrowIfCancellationRequested();
            if (identity is not null && persistence is not null && NativeActorTilePersistencePolicy.HasDefaultEnvironment())
            {
                try
                {
                    var storeIdentity = captured.StatedBackdrop ? backdropIdentity : identity;
                    if (storeIdentity is not null && persistence.TryStore(storeIdentity, primaryHash,
                            captured.TextureReads, captured.ProfileAdmitted,
                            new DecodedImage(image.Width, image.Height, image.Pixels), token))
                        Logger.Instance.Info("[AssetBrowser] Model tile stored with verified inputs: {0}.", node.VirtualPath);
                }
                catch (Exception failure) when (IsOptionalCacheFailure(failure))
                {
                    Logger.Instance.Warn("[AssetBrowser] Model tile cache write unavailable: {0}", failure.Message);
                }
            }
            Logger.Instance.Info("[AssetBrowser] Native model tile captured: {0}, {1}px; graphics retired.",
                node.VirtualPath, pixels);
            var diagnostic = AssetModelTileDiagnostic.For(captured.StatedBackdrop,
                prepared.ExternalGeometry.IncompleteWarningMessage ?? prepared.ConversionWarning);
            return new(new RgbaThumbnail(image.Width, image.Height, image.Pixels), null, null, diagnostic, false);
        }
        catch (Exception failure) when (failure is not OperationCanceledException and not OutOfMemoryException)
        {
            // The log keeps the failure whole; the tile names any local file inside the opened source (look 111's D6).
            Logger.Instance.Warn("[AssetBrowser] Native model tile failed for {0}: {1}", node.VirtualPath, failure);
            return new(null, null, null, AssetModelTileDiagnostic.RenderFailed(failure.Message, source.SourcePath),
                false);
        }
    }

    /// <summary>Loads or captures one model whose geometry and appearance need no other file.</summary>
    /// <remarks>
    /// A stated <paramref name="eyeDirection" /> (a classic mesh's octant) must be part of <paramref name="key" />;
    /// null keeps the fixed model tile eye.
    /// </remarks>
    private static AssetThumbnailResult RenderSelfContained(AssetNode node, int pixels, ThumbnailCacheKey? key,
        Func<BethesdaViewerScene> createScene, CancellationToken token, DocumentText? note = null,
        System.Numerics.Vector3? eyeDirection = null)
    {
        ThumbnailDiskCache? storage = null;
        if (key is not null)
        {
            try
            {
                storage = ApplicationThumbnailStorage.Thumbnails.TryOpen(token);
                if (storage?.TryRead(key, token) is { } cached && cached.Width == pixels && cached.Height == pixels &&
                    NativeActorTilePersistencePolicy.HasDefaultEnvironment())
                {
                    Logger.Instance.Info("[AssetBrowser] Verified mesh tile disk hit: {0}, {1}px.",
                        node.VirtualPath, pixels);
                    return new(new RgbaThumbnail(cached.Width, cached.Height, cached.Pixels.ToArray()), null,
                        null, note, true);
                }
            }
            catch (Exception failure) when (IsOptionalCacheFailure(failure))
            {
                Logger.Instance.Warn("[AssetBrowser] Mesh tile cache read unavailable: {0}",
                    failure.Message);
                storage = null;
            }
        }

        var scene = createScene();
        scene.TexturePlan = AssetSourcePlan.FromPaths(scene.TextureSourcePaths);
        var captured = NpcNativeCapture12.CapturePreparedModelWithDependencies(scene, pixels, token, eyeDirection);
        var image = captured.Sprite;
        token.ThrowIfCancellationRequested();
        if (storage is not null && key is not null &&
            ClassicMeshThumbnailSource.MayStore(captured.ProfileAdmitted, captured.StatedBackdrop,
                captured.TextureReads?.Count) &&
            NativeActorTilePersistencePolicy.HasDefaultEnvironment())
        {
            try
            {
                if (storage.TryStore(key, new DecodedImage(image.Width, image.Height, image.Pixels), token))
                    Logger.Instance.Info("[AssetBrowser] Mesh tile stored: {0}.", node.VirtualPath);
            }
            catch (Exception failure) when (IsOptionalCacheFailure(failure))
            {
                Logger.Instance.Warn("[AssetBrowser] Mesh tile cache write unavailable: {0}",
                    failure.Message);
            }
        }

        Logger.Instance.Info("[AssetBrowser] Native mesh tile captured: {0}, {1}px; graphics retired.",
            node.VirtualPath, pixels);
        return new(new RgbaThumbnail(image.Width, image.Height, image.Pixels), null, null,
            note ?? AssetModelTileDiagnostic.For(captured.StatedBackdrop, null), false);
    }

    /// <summary>Optional storage failures leave native preview available; cancellation and exhaustion propagate.</summary>
    private static bool IsOptionalCacheFailure(Exception failure) => failure is IOException or
        UnauthorizedAccessException or ArgumentException or NotSupportedException;
}
