using BethesdaMultitool.Core.Formats.Nif.Rendering.Rasterization;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;

/// <summary>
///     The Actors tab's actor service as an <see cref="IActorSpriteComposer" />: RenderSprite for a plain NPC tile and
///     RenderSpriteWithDependencies for one the disk cache may store, both at the tile recipe and with no inventory
///     generation, and RenderCreatureSprite and RenderCreatureSpriteWithDependencies for creatures (plan slice A7). It
///     borrows the service; the tile loader drains before the service is released.
/// </summary>
internal sealed class NpcBrowserSpriteComposer : IActorSpriteComposer
{
    private readonly NpcBrowserService _service;

    /// <summary>Borrows the service and asks it once for a dependency reader.</summary>
    /// <param name="service">The Actors tab's actor service.</param>
    internal NpcBrowserSpriteComposer(NpcBrowserService service)
    {
        ArgumentNullException.ThrowIfNull(service);
        _service = service;
        DependencyRefusal = service.SpriteTileDependencyRefusal;
        DependencyReader = DependencyRefusal == ActorTileRefusal.None ? service.CreateTileDependencyReader() : null;
    }

    /// <summary>Why the service cannot state its compositions' inputs, or None (then <see cref="DependencyReader" /> is set).</summary>
    internal ActorTileRefusal DependencyRefusal { get; }

    /// <inheritdoc />
    public IActorTileDependencyReader? DependencyReader { get; }

    /// <inheritdoc />
    public SpriteResult? RenderNpc(uint formId, ActorThumbnailRecipe recipe, CancellationToken cancellationToken)
    {
        return _service.RenderSprite(formId, recipe.HeadOnly, recipe.NoEquip, recipe.NoWeapon, recipe.CellPixels,
            recipe.Azimuth, recipe.Elevation, recipe.PreviewPlayerLevel, generation: null, cancellationToken);
    }

    /// <inheritdoc />
    public ActorSpriteComposition RenderNpcWithDependencies(uint formId, ActorThumbnailRecipe recipe,
        CancellationToken cancellationToken)
    {
        return _service.RenderSpriteWithDependencies(formId, recipe, cancellationToken);
    }

    /// <inheritdoc />
    public SpriteResult? RenderCreature(uint formId, ActorThumbnailRecipe recipe, CancellationToken cancellationToken)
    {
        return _service.RenderCreatureSprite(formId, recipe, cancellationToken);
    }

    /// <inheritdoc />
    public ActorSpriteComposition RenderCreatureWithDependencies(uint formId, ActorThumbnailRecipe recipe,
        CancellationToken cancellationToken)
    {
        return _service.RenderCreatureSpriteWithDependencies(formId, recipe, cancellationToken);
    }
}
