using BethesdaMultitool.Core.Formats.Nif.Rendering.Rasterization;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;

/// <summary>
///     A composed actor sprite and, when every input its composition looked up could be stated, that statement (plan
///     slice A4). Only a stated composition may be stored on disk; an unstated one still draws its tile.
/// </summary>
internal sealed class ActorSpriteComposition
{
    private ActorSpriteComposition(SpriteResult? sprite, ActorTileDependencySet? dependencies, ActorTileRefusal refusal)
    {
        Sprite = sprite;
        Dependencies = dependencies;
        Refusal = refusal;
    }

    /// <summary>The actor composed to nothing: no sprite, nothing to state.</summary>
    internal static ActorSpriteComposition Nothing { get; } = new(null, null, ActorTileRefusal.None);

    /// <summary>The drawn sprite, or null when the actor composed to nothing.</summary>
    internal SpriteResult? Sprite { get; }

    /// <summary>Every input the composition looked up, or null when they could not all be stated.</summary>
    internal ActorTileDependencySet? Dependencies { get; }

    /// <summary>Why a drawn sprite's inputs are not stated; None when they are, or when nothing was drawn.</summary>
    internal ActorTileRefusal Refusal { get; }

    /// <summary>A drawn sprite with every input stated.</summary>
    /// <param name="sprite">The sprite.</param>
    /// <param name="dependencies">The composition's stated inputs.</param>
    /// <returns>The composition.</returns>
    internal static ActorSpriteComposition Stated(SpriteResult sprite, ActorTileDependencySet dependencies)
    {
        ArgumentNullException.ThrowIfNull(sprite);
        ArgumentNullException.ThrowIfNull(dependencies);
        return new ActorSpriteComposition(sprite, dependencies, ActorTileRefusal.None);
    }

    /// <summary>A sprite whose inputs cannot be stated, or <see cref="Nothing" /> when no sprite was drawn.</summary>
    /// <param name="sprite">The sprite, or null.</param>
    /// <param name="refusal">Why the inputs cannot be stated; never None.</param>
    /// <returns>The composition.</returns>
    internal static ActorSpriteComposition FromUnstated(SpriteResult? sprite, ActorTileRefusal refusal)
    {
        if (refusal == ActorTileRefusal.None)
        {
            throw new ArgumentOutOfRangeException(nameof(refusal), refusal, "An unstated composition names its reason.");
        }

        return sprite is null ? Nothing : new ActorSpriteComposition(sprite, null, refusal);
    }
}
