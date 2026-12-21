namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;

/// <summary>
///     The full in-memory identity of one actor tile: what it is composed from, which actor, and how it is drawn. Two
///     tiles share pixels exactly when their keys are equal. The disk cache (plan slice A4) never uses this key: it keys
///     by content (<see cref="ActorTilePersistentKeys" />); see <see cref="ActorThumbnailSourceIdentity" /> for what this
///     key does not state.
/// </summary>
internal sealed record ActorThumbnailKey
{
    /// <summary>Records one key.</summary>
    /// <param name="source">The stated record and asset sources.</param>
    /// <param name="formId">
    ///     The FormID the actor list shows: the load-order FormID in a load order, the runtime FormID in a dump.
    /// </param>
    /// <param name="recipe">How the tile is drawn.</param>
    /// <param name="preview">In-memory identity for one applied equipment preview, never a disk key.</param>
    internal ActorThumbnailKey(ActorThumbnailSourceIdentity source, uint formId, ActorThumbnailRecipe recipe,
        ActorPortraitPreview? preview = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (string.IsNullOrWhiteSpace(recipe.Renderer))
        {
            throw new ArgumentException("A thumbnail key needs a recipe that names its renderer.", nameof(recipe));
        }

        if (preview is not null && (preview.Actor.FormId != formId || preview.Blocked || !recipe.IsNativeActor))
        {
            throw new ArgumentException("The preview must be a drawable native portrait of this actor.", nameof(preview));
        }

        Preview = preview;
        Source = source;
        FormId = formId;
        Recipe = recipe;
    }

    /// <summary>The selected inspector appearance, absent from the ordinary authored route.</summary>
    internal ActorPortraitPreview? Preview { get; }

    /// <summary>The stated record and asset sources.</summary>
    internal ActorThumbnailSourceIdentity Source { get; }

    /// <summary>The FormID the actor list shows.</summary>
    internal uint FormId { get; }

    /// <summary>How the tile is drawn.</summary>
    internal ActorThumbnailRecipe Recipe { get; }
}
