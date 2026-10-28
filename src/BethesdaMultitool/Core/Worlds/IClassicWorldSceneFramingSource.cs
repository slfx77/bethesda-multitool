using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds;

/// <summary>
///     Optional geometry-free scene framing for a classic world's catalog thumbnail: a scene presentation whose document
///     carries exactly the camera inputs of the full scene (coordinates, world up, units, bounds, start pose, motion options
///     and screen background) and may leave its instances out, so the thumbnail can name its capture (its cache key and
///     capture request) before deciding to load the full scene, which it loads only on a cache miss.
/// </summary>
internal interface IClassicWorldSceneFramingSource
{
    /// <summary>Loads an entry's framing scene.</summary>
    /// <param name="entry">An entry owned by the loaded source.</param>
    /// <param name="cancellationToken">Cancels the load.</param>
    /// <returns>The framing scene, or null when the entry offers no scene.</returns>
    ValueTask<WorldScenePresentation?> LoadSceneFramingAsync(WorldEntry entry,
        CancellationToken cancellationToken = default);
}
