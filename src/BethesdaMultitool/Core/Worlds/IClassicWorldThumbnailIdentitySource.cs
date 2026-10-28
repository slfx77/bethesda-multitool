using Slfx77.Multitool.Core.Caching;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds;

/// <summary>Optional content identity for a classic world's catalog thumbnail.</summary>
internal interface IClassicWorldThumbnailIdentitySource
{
    /// <summary>
    ///     Identifies the original dependencies of an entry in this loaded catalog. The producer must additionally
    ///     include its rendering, camera and output recipe. Source generations and localized labels are not pixel identity.
    /// </summary>
    /// <param name="entry">An entry owned by the loaded source.</param>
    /// <param name="token">Cancellation of the request.</param>
    /// <returns>The dependency identity, or null when the source cannot safely identify that entry.</returns>
    ValueTask<ThumbnailCacheKey?> GetThumbnailKeyAsync(WorldEntry entry, CancellationToken token = default);
}
