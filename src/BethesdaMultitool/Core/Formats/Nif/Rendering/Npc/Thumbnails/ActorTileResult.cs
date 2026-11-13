using Slfx77.Multitool.Core.Media;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;

/// <summary>One produced actor tile: straight-alpha RGBA pixels, or the resource key of the reason there are none.</summary>
internal sealed record ActorTileResult
{
    private ActorTileResult(DecodedImage? image, string? reasonKey, bool persistentCacheHit = false)
    {
        Image = image;
        ReasonKey = reasonKey;
        PersistentCacheHit = persistentCacheHit;
    }

    /// <summary>The drawn tile, or null when the producer declined.</summary>
    internal DecodedImage? Image { get; }

    /// <summary>The display-resource key that explains a declined tile; null for a drawn one.</summary>
    internal string? ReasonKey { get; }

    /// <summary>Whether the pixels came from a verified persistent entry instead of a fresh capture.</summary>
    internal bool PersistentCacheHit { get; }

    /// <summary>A drawn tile.</summary>
    /// <param name="image">The straight-alpha RGBA pixels.</param>
    /// <returns>The result.</returns>
    internal static ActorTileResult Drawn(DecodedImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        return new ActorTileResult(image, null);
    }

    /// <summary>Pixels recovered after the producer verifies the persistent entry and its current rendering profile.</summary>
    /// <param name="image">The verified straight-alpha RGBA pixels.</param>
    /// <returns>The cached result.</returns>
    internal static ActorTileResult FromPersistentCache(DecodedImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        return new ActorTileResult(image, null, persistentCacheHit: true);
    }

    /// <summary>A tile the producer cannot draw, with the reason a reader is shown.</summary>
    /// <param name="reasonKey">The display-resource key of the reason.</param>
    /// <returns>The result.</returns>
    internal static ActorTileResult Declined(string reasonKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reasonKey);
        return new ActorTileResult(null, reasonKey);
    }
}
