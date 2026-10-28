using Slfx77.Multitool.Core.Caching;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     One of BMT's record stores that must empty with the thumbnail pixels (the actor and model dependency manifests,
///     the movie posters' descriptions), registered on <see cref="ApplicationThumbnailStorage.Thumbnails" />. Each record
///     is written only after its pixels were stored, so a record without pixels is a miss, never a wrong answer; clearing
///     both together keeps the stores small.
/// </summary>
internal sealed class ThumbnailCacheCompanion : IThumbnailCacheCompanion
{
    private readonly Func<CancellationToken, bool> _clear;

    /// <summary>Wraps a store's clear.</summary>
    /// <param name="clear">Removes the store's records and says whether every one was removed.</param>
    /// <exception cref="ArgumentNullException">The clear is null.</exception>
    internal ThumbnailCacheCompanion(Func<CancellationToken, bool> clear)
    {
        ArgumentNullException.ThrowIfNull(clear);
        _clear = clear;
    }

    /// <inheritdoc />
    public bool Clear(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return _clear(cancellationToken);
    }
}
