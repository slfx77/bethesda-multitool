namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;

/// <summary>
///     Draws actor tiles for one actor source. The loader and the scheduler know nothing else about the renderer, so the
///     CPU producer of today (<see cref="NpcSpriteActorTileProducer" />, owner decision OD-1) can be replaced by a
///     viewer-parity GPU producer later (plan slice A10) without touching the gallery; a new producer brings a new
///     <see cref="ActorThumbnailRecipe.Renderer" />, so its tiles never alias the CPU ones.
/// </summary>
internal interface IActorTileProducer
{
    /// <summary>How every tile of this producer is drawn; part of every key it serves.</summary>
    ActorThumbnailRecipe Recipe { get; }

    /// <summary>Draws one actor.</summary>
    /// <param name="actor">The list row to draw.</param>
    /// <param name="cancellationToken">
    ///     Observed at least between the producer's own phases. An <see cref="OperationCanceledException" /> must be
    ///     allowed to leave: <see cref="ActorTileScheduler{TRequest}" /> decides whether it was a preemption, an
    ///     abandoned tile or a retired source.
    /// </param>
    /// <returns>The drawn tile, or the reason it cannot be drawn.</returns>
    ActorTileResult Render(NpcListItem actor, CancellationToken cancellationToken);

    /// <summary>Only a producer that accepts the exact inspector appearance may draw a preview.</summary>
    ActorTileResult RenderPreview(ActorPortraitPreview preview, CancellationToken cancellationToken) =>
        throw new NotSupportedException("This producer does not draw inspector previews.");
}
