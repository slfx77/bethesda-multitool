using Slfx77.Multitool.Core.Media;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;

/// <summary>
///     The CPU actor tile (owner decision OD-1): <see cref="NpcBrowserService.RenderSprite" />, the same composition and
///     NifSpriteRenderer pass the Actors tab's PNG export already uses, at the recipe's cell size and camera. No GPU device
///     is created. RenderSprite observes the token once it holds the service's operation gate and again between its plan,
///     build and rasterize phases; the rasterizer takes no token, so its last phase always completes.
///     <para>Creatures are declined until plan slice A7: RenderSprite composes NPC_ records only.</para>
/// </summary>
internal sealed class NpcSpriteActorTileProducer : IActorTileProducer
{
    /// <summary>The reason shown for a creature tile.</summary>
    internal const string CreaturePendingReason = "ActorGallery_CreaturePending";

    /// <summary>The reason shown when the composition yields no head geometry.</summary>
    internal const string NoGeometryReason = "ActorGallery_NoGeometry";

    private readonly NpcBrowserService _service;

    /// <summary>Borrows the actor service; the caller retires every tile worker before disposing it.</summary>
    /// <param name="service">The Actors tab's actor service.</param>
    /// <param name="recipe">A CPU sprite recipe.</param>
    internal NpcSpriteActorTileProducer(NpcBrowserService service, ActorThumbnailRecipe recipe)
    {
        ArgumentNullException.ThrowIfNull(service);
        if (!string.Equals(recipe.Renderer, ActorThumbnailRecipe.CpuSpriteRenderer, StringComparison.Ordinal))
        {
            throw new ArgumentException("The CPU sprite producer draws only CPU sprite recipes.", nameof(recipe));
        }

        _service = service;
        Recipe = recipe;
    }

    /// <inheritdoc />
    public ActorThumbnailRecipe Recipe { get; }

    /// <inheritdoc />
    public ActorTileResult Render(NpcListItem actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        if (actor.IsCreature)
        {
            return ActorTileResult.Declined(CreaturePendingReason);
        }

        var sprite = _service.RenderSprite(actor.FormId, Recipe.HeadOnly, Recipe.NoEquip, Recipe.NoWeapon,
            Recipe.CellPixels, Recipe.Azimuth, Recipe.Elevation, Recipe.PreviewPlayerLevel, generation: null,
            cancellationToken);
        return sprite is null
            ? ActorTileResult.Declined(NoGeometryReason)
            : ActorTileResult.Drawn(new DecodedImage(sprite.Width, sprite.Height, sprite.Pixels));
    }
}
