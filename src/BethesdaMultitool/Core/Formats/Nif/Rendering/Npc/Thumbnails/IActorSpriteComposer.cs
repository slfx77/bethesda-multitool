using BethesdaMultitool.Core.Formats.Nif.Rendering.Rasterization;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;

/// <summary>
///     The actor service as the CPU tile producer (<see cref="NpcSpriteActorTileProducer" />) uses it: one sprite at a
///     tile recipe, with or without a statement of everything its composition looked up, and the reader that verifies
///     such statements later. <see cref="NpcBrowserSpriteComposer" /> is the real one; the producer's routing and the
///     disk cache are tested against fakes.
/// </summary>
internal interface IActorSpriteComposer
{
    /// <summary>Verifies stated inputs against this service's sources, or null when this service cannot state them.</summary>
    IActorTileDependencyReader? DependencyReader { get; }

    /// <summary>Composes and rasterizes one NPC at the recipe, as NpcBrowserService.RenderSprite does.</summary>
    /// <param name="formId">The NPC's list FormID.</param>
    /// <param name="recipe">The tile recipe.</param>
    /// <param name="cancellationToken">Observed after the operation gate and between phases.</param>
    /// <returns>The sprite, or null when the NPC composes to nothing.</returns>
    SpriteResult? RenderNpc(uint formId, ActorThumbnailRecipe recipe, CancellationToken cancellationToken);

    /// <summary>The same pixels as <see cref="RenderNpc" />, with every input the composition looked up stated.</summary>
    /// <param name="formId">The NPC's list FormID.</param>
    /// <param name="recipe">The tile recipe.</param>
    /// <param name="cancellationToken">Observed after the operation gate and between phases.</param>
    /// <returns>The composition, its statement or the reason there is none.</returns>
    ActorSpriteComposition RenderNpcWithDependencies(uint formId, ActorThumbnailRecipe recipe,
        CancellationToken cancellationToken);

    /// <summary>
    ///     Composes and rasterizes one whole creature at the recipe's cell and camera, as
    ///     NpcBrowserService.RenderCreatureSprite does (plan slice A7).
    /// </summary>
    /// <param name="formId">The creature's list FormID.</param>
    /// <param name="recipe">The tile recipe; its head-only switch does not apply to a creature.</param>
    /// <param name="cancellationToken">Observed after the operation gate and between phases.</param>
    /// <returns>The sprite, or null when the creature composes to nothing.</returns>
    SpriteResult? RenderCreature(uint formId, ActorThumbnailRecipe recipe, CancellationToken cancellationToken);

    /// <summary>The same pixels as <see cref="RenderCreature" />, with every input the composition looked up stated.</summary>
    /// <param name="formId">The creature's list FormID.</param>
    /// <param name="recipe">The tile recipe.</param>
    /// <param name="cancellationToken">Observed after the operation gate and between phases.</param>
    /// <returns>The composition, its statement or the reason there is none.</returns>
    ActorSpriteComposition RenderCreatureWithDependencies(uint formId, ActorThumbnailRecipe recipe,
        CancellationToken cancellationToken);
}
