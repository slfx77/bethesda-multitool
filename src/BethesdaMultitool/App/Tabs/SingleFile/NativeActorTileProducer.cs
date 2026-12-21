using System.Diagnostics;
using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Rasterization;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using Slfx77.Multitool.Core.Media;

namespace BethesdaMultitool;

/// <summary>Draws complete source-bound actors through the live renderer on a fixed capture thread.</summary>
/// <remarks>
/// The route retains the actor service until every draw returns. Prepared scenes own geometry and generated textures;
/// the native session independently owns texture-source leases from the captured source plan until native retirement.
/// Each uncached draw creates and retires its own graphics context. The fixed capture thread also retries any failed
/// retirement; its disposal must succeed after route drain and before the gallery releases the actor service.
/// Qualified humanoids receive a camera-only portrait unless the recipe asks for the whole body; creatures and
/// unresolved rigs retain the full frame.
/// No eye gaze or Skyrim idle is synthesized.
/// </remarks>
internal sealed class NativeActorTileProducer : IActorTileProducer, IAsyncDisposable
{
    private readonly NpcBrowserService _service;
    private readonly NativeCaptureWorker<ActorPortraitSubject, ActorTileResult> _worker;
    private readonly ActorTilePersistence? _persistence;

    /// <summary>Borrows the exact service already retained by the gallery route and its foreground-priority scheduler.</summary>
    /// <param name="service">The source-bound actor service retained by the route.</param>
    /// <param name="recipe">The complete native actor recipe.</param>
    internal NativeActorTileProducer(NpcBrowserService service, ActorThumbnailRecipe recipe)
        : this(service, recipe, null)
    {
    }

    /// <summary>Borrows the existing open's persistence; the loader retires it after this producer.</summary>
    /// <param name="service">The source-bound actor service retained by the route.</param>
    /// <param name="recipe">The canonical native actor recipe.</param>
    /// <param name="persistence">The existing actor disk cache, or null for memory-only captures.</param>
    internal NativeActorTileProducer(NpcBrowserService service, ActorThumbnailRecipe recipe,
        ActorTilePersistence? persistence)
    {
        ArgumentNullException.ThrowIfNull(service);
        if (!recipe.IsNativeActor ||
            recipe.Revision != ActorThumbnailRecipe.NativeFullActorRevision || recipe.HeadOnly ||
            recipe.NoEquip || recipe.NoWeapon || recipe.Azimuth != BethesdaActorPortraitPolicy.AzimuthDegrees || recipe.Elevation != 0f ||
            recipe.PreviewPlayerLevel is not null || recipe.CellPixels > 4096)
        {
            throw new ArgumentException("Native actor tiles require the complete initial-pose actor recipe.", nameof(recipe));
        }
        if (persistence is not null && recipe.WholeBody)
        {
            throw new ArgumentException("Whole-body actor tiles are never stored.", nameof(persistence));
        }
        _service = service;
        _persistence = persistence;
        Recipe = recipe;
        _worker = new NativeCaptureWorker<ActorPortraitSubject, ActorTileResult>(RenderCore, NpcNativeCapture12.RetryRetirementOnCurrentThread);
    }

    /// <inheritdoc />
    public ActorThumbnailRecipe Recipe { get; }

    /// <inheritdoc />
    public ActorTileResult Render(NpcListItem actor, CancellationToken cancellationToken)
    {
        return _worker.Render(new ActorPortraitSubject(actor, null), cancellationToken);
    }

    /// <inheritdoc />
    public ActorTileResult RenderPreview(ActorPortraitPreview preview, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(preview);
        return _worker.Render(new ActorPortraitSubject(preview.Actor, preview), cancellationToken);
    }

    /// <summary>Drains and retires the fixed capture owner; failed native cleanup remains retryable there.</summary>
    public ValueTask DisposeAsync() => _worker.DisposeAsync();

    private ActorTileResult RenderCore(ActorPortraitSubject subject, CancellationToken cancellationToken)
    {
        var actor = subject.Actor;
        ArgumentNullException.ThrowIfNull(actor);
        cancellationToken.ThrowIfCancellationRequested();
        ActorSpriteComposition? composition = null;
        // The authored disk identity has no inspector snapshot. Never read or store preview pixels under it.
        if (subject.Preview is null && _persistence is { } persistence)
        {
            var refusal = NativeActorTilePersistencePolicy.HasDefaultEnvironment()
                ? persistence.WaitForContent(cancellationToken) : ActorTileRefusal.NativeRenderingProfile;
            if (refusal == ActorTileRefusal.None && _service.CreateTileDependencyReader() is { } reader &&
                persistence.TryLoad(actor, reader, cancellationToken) is { } stored &&
                NativeActorTilePersistencePolicy.HasDefaultEnvironment())
            {
                cancellationToken.ThrowIfCancellationRequested();
                return ActorTileResult.FromPersistentCache(stored);
            }
            if (refusal == ActorTileRefusal.None && _service.CanStateTileDependencies)
            {
                composition = _service.ComposeNativeTileWithDependencies(() => CaptureActor(actor, true, cancellationToken));
            }
            else
            {
                persistence.NoteUnpersisted(refusal);
            }
        }

        var sprite = composition is null ? CaptureActor(actor, false, cancellationToken, subject.Preview).Sprite : composition.Sprite;
        cancellationToken.ThrowIfCancellationRequested();
        if (sprite is null)
        {
            return ActorTileResult.Declined(actor.IsCreature
                ? NpcSpriteActorTileProducer.NoCreatureGeometryReason
                : NpcSpriteActorTileProducer.NoGeometryReason);
        }
        var image = new DecodedImage(sprite.Width, sprite.Height, sprite.Pixels);
        if (composition is not null)
        {
            _persistence!.TryStore(actor, composition, image, cancellationToken);
        }
        cancellationToken.ThrowIfCancellationRequested();
        return ActorTileResult.Drawn(image);
    }

    /// <summary>Composes and captures complete geometry on the fixed worker, with optional post-retirement native receipts.</summary>
    private (SpriteResult? Sprite, IReadOnlyList<AssetSelectionReceipt>? TextureReads, bool ProfileAdmitted)
        CaptureActor(NpcListItem actor, bool captureDependencies, CancellationToken cancellationToken,
            ActorPortraitPreview? preview = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var started = Stopwatch.GetTimestamp();
        var scene = actor.IsCreature
            ? _service.BuildCreatureViewerScene(actor.FormId, cancellationToken: cancellationToken)
            : _service.BuildViewerScene(actor.FormId, headOnly: false,
                noEquip: preview?.NoEquip == true, noWeapon: preview?.NoWeapon == true,
                bindPose: false, previewPlayerLevel: preview?.Level, generation: preview?.CaptureInventory(),
                cancellationToken: cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        if (scene is null)
        {
            return (null, [], false);
        }
        // Composition supplies the same authored KF or qualified initial HKX pose used by the native viewer.
        var captured = captureDependencies
            ? NpcNativeCapture12.CapturePreparedWithDependencies(scene, Recipe.CellPixels, portrait: !Recipe.WholeBody, cancellationToken)
            : (NpcNativeCapture12.CapturePrepared(scene, Recipe.CellPixels, portrait: !Recipe.WholeBody, cancellationToken),
                (IReadOnlyList<AssetSelectionReceipt>)[], false);
        cancellationToken.ThrowIfCancellationRequested();
        Logger.Instance.Info("[ActorGallery] native full-actor tile formId=0x{0:X8}, size={1}, elapsedMs={2:F1}, independent context retired.",
            actor.FormId, Recipe.CellPixels, Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        return captured;
    }
}
