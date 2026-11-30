namespace BethesdaMultitool.Core.Actors.Preview;

/// <summary>
///     What a sprite actor offers the actor view before any frame is read: its clips, the directions they are drawn in,
///     the variants that select a set of clips (Fallout's weapon codes), the clip and direction the view opens on, and
///     the notes that say where the grouping and labels come from.
/// </summary>
internal sealed class ActorSpriteCatalog
{
    /// <summary>Creates a catalog.</summary>
    /// <param name="clips">The clips in list order (empty when the actor has no readable art).</param>
    /// <param name="directions">The directions, at least one.</param>
    /// <param name="variants">The variant labels, at least one; every clip's variant indexes this list.</param>
    /// <param name="variantHeading">What the variant control is called ("Weapon"), or null for one variant.</param>
    /// <param name="defaultClip">The clip the view opens on, or -1 when there are no clips.</param>
    /// <param name="defaultDirection">The direction the view opens on.</param>
    /// <param name="notes">Short provenance lines the details panel shows, in order.</param>
    /// <exception cref="ArgumentException">No direction, no variant, or a clip's variant outside the list.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A default outside its list.</exception>
    internal ActorSpriteCatalog(IReadOnlyList<ActorSpriteClipEntry> clips, IReadOnlyList<ActorSpriteDirection> directions,
        IReadOnlyList<string> variants, string? variantHeading, int defaultClip, int defaultDirection,
        IReadOnlyList<string> notes)
    {
        ArgumentNullException.ThrowIfNull(clips);
        ArgumentNullException.ThrowIfNull(directions);
        ArgumentNullException.ThrowIfNull(variants);
        ArgumentNullException.ThrowIfNull(notes);
        if (directions.Count == 0)
        {
            throw new ArgumentException("A catalog lists at least one direction.", nameof(directions));
        }

        if (variants.Count == 0)
        {
            throw new ArgumentException("A catalog lists at least one variant.", nameof(variants));
        }

        if (clips.Any(clip => clip.Variant < 0 || clip.Variant >= variants.Count))
        {
            throw new ArgumentException("A clip names a variant the catalog does not list.", nameof(clips));
        }

        if (clips.Count == 0 ? defaultClip != -1 : defaultClip < 0 || defaultClip >= clips.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(defaultClip));
        }

        ArgumentOutOfRangeException.ThrowIfNegative(defaultDirection);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(defaultDirection, directions.Count);
        Clips = clips;
        Directions = directions;
        Variants = variants;
        VariantHeading = variantHeading;
        DefaultClip = defaultClip;
        DefaultDirection = defaultDirection;
        Notes = notes;
    }

    /// <summary>The clips, in list order.</summary>
    internal IReadOnlyList<ActorSpriteClipEntry> Clips { get; }

    /// <summary>The directions every clip is drawn in, in the adapter's order.</summary>
    internal IReadOnlyList<ActorSpriteDirection> Directions { get; }

    /// <summary>The variant labels.</summary>
    internal IReadOnlyList<string> Variants { get; }

    /// <summary>What the variant control is called, or null.</summary>
    internal string? VariantHeading { get; }

    /// <summary>The clip the view opens on, or -1.</summary>
    internal int DefaultClip { get; }

    /// <summary>The direction the view opens on.</summary>
    internal int DefaultDirection { get; }

    /// <summary>Where the grouping and labels come from, one short line each.</summary>
    internal IReadOnlyList<string> Notes { get; }

    /// <summary>A catalog with no clips, one direction and the reason as its only note.</summary>
    /// <param name="reason">Why the actor has no art to show.</param>
    /// <returns>The empty catalog.</returns>
    internal static ActorSpriteCatalog Empty(string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        return new ActorSpriteCatalog([], [new ActorSpriteDirection("stored", "As stored")], ["All"], null, -1, 0,
            [reason]);
    }
}
