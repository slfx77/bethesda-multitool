using BethesdaMultitool.Core.Formats.Nif.Rendering.Rasterization;
using Slfx77.Multitool.Core.Media;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;

/// <summary>
///     The CPU actor tile (owner decision OD-1). An NPC is <see cref="NpcBrowserService.RenderSprite" />, the same
///     composition and NifSpriteRenderer pass the Actors tab's PNG export already uses; a creature (plan slice A7) is
///     <see cref="NpcBrowserService.RenderCreatureSprite" />, the command line's CPU creature render through
///     CreatureCompositionPlanner and NpcCompositionRenderAdapter, drawn whole. Both run at the recipe's cell size and
///     camera, hold the service's operation gate, and observe the token once they hold it and again between their plan,
///     build and rasterize phases; the rasterizer takes no token, so the last phase always completes. No GPU device is
///     created.
///     <para>
///         With an <see cref="ActorTilePersistence" /> whose open may persist (plan slice A4), a tile is first looked up
///         on disk: when every input its stored manifest names still matches, the stored pixels are served and nothing is
///         composed. Otherwise the tile composes with every input stated and is stored under its full identity. While the
///         records' content identity is still being computed, and whenever the open or a composition cannot be stated,
///         the tile composes the plain way and stays in the session cache only.
///     </para>
/// </summary>
internal sealed class NpcSpriteActorTileProducer : IActorTileProducer
{
    /// <summary>The reason shown when an NPC's composition yields no head geometry.</summary>
    internal const string NoGeometryReason = "ActorGallery_NoGeometry";

    /// <summary>The reason shown when a creature's composition yields no geometry.</summary>
    internal const string NoCreatureGeometryReason = "ActorGallery_NoCreatureGeometry";

    private readonly IActorSpriteComposer _composer;
    private readonly ActorTilePersistence? _persistence;

    /// <summary>Borrows the actor service; the caller retires every tile worker before disposing it.</summary>
    /// <param name="service">The Actors tab's actor service.</param>
    /// <param name="recipe">A CPU sprite recipe.</param>
    internal NpcSpriteActorTileProducer(NpcBrowserService service, ActorThumbnailRecipe recipe)
        : this(new NpcBrowserSpriteComposer(service), recipe, null)
    {
    }

    /// <summary>Draws through a composer and, when given one, through the open's disk cache.</summary>
    /// <param name="composer">The actor service, or a test's stand-in.</param>
    /// <param name="recipe">A CPU sprite recipe.</param>
    /// <param name="persistence">The open's disk cache, or null to keep every tile in the session cache only.</param>
    internal NpcSpriteActorTileProducer(IActorSpriteComposer composer, ActorThumbnailRecipe recipe,
        ActorTilePersistence? persistence)
    {
        ArgumentNullException.ThrowIfNull(composer);
        if (!string.Equals(recipe.Renderer, ActorThumbnailRecipe.CpuSpriteRenderer, StringComparison.Ordinal))
        {
            throw new ArgumentException("The CPU sprite producer draws only CPU sprite recipes.", nameof(recipe));
        }

        _composer = composer;
        _persistence = persistence;
        Recipe = recipe;
    }

    /// <inheritdoc />
    public ActorThumbnailRecipe Recipe { get; }

    /// <inheritdoc />
    public ActorTileResult Render(NpcListItem actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        if (_persistence is { } persistence)
        {
            var refusal = persistence.CurrentRefusal;
            if (refusal == ActorTileRefusal.None && _composer.DependencyReader is { } reader)
            {
                return RenderPersisted(persistence, reader, actor, cancellationToken);
            }

            persistence.NoteUnpersisted(refusal);
        }

        var sprite = actor.IsCreature
            ? _composer.RenderCreature(actor.FormId, Recipe, cancellationToken)
            : _composer.RenderNpc(actor.FormId, Recipe, cancellationToken);
        return sprite is null
            ? ActorTileResult.Declined(NoGeometryReasonFor(actor))
            : ActorTileResult.Drawn(ToImage(sprite));
    }

    /// <summary>Serves the stored tile when its inputs are unchanged; otherwise composes with them stated and stores it.</summary>
    private ActorTileResult RenderPersisted(ActorTilePersistence persistence, IActorTileDependencyReader reader,
        NpcListItem actor, CancellationToken cancellationToken)
    {
        if (persistence.TryLoad(actor, reader, cancellationToken) is { } stored)
        {
            return ActorTileResult.Drawn(stored);
        }

        var composition = actor.IsCreature
            ? _composer.RenderCreatureWithDependencies(actor.FormId, Recipe, cancellationToken)
            : _composer.RenderNpcWithDependencies(actor.FormId, Recipe, cancellationToken);
        if (composition.Sprite is not { } sprite)
        {
            return ActorTileResult.Declined(NoGeometryReasonFor(actor));
        }

        var image = ToImage(sprite);
        persistence.TryStore(actor, composition, image, cancellationToken);
        return ActorTileResult.Drawn(image);
    }

    /// <summary>The reason a tile with no geometry shows, by record kind.</summary>
    private static string NoGeometryReasonFor(NpcListItem actor)
    {
        return actor.IsCreature ? NoCreatureGeometryReason : NoGeometryReason;
    }

    /// <summary>Wraps the sprite's straight-alpha RGBA without copying.</summary>
    private static DecodedImage ToImage(SpriteResult sprite)
    {
        return new DecodedImage(sprite.Width, sprite.Height, sprite.Pixels);
    }
}
