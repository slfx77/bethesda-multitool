using Slfx77.Multitool.Core.Media;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.Travels;

/// <summary>
///     Resolves a Stormhold or Dawnstar scene's content keys for the shared default renderer: a model key is a map
///     entry's identity (<see cref="TravelsWorldIds" />), that identity with open edges
///     (<see cref="TravelsWorldIds.OpenMap" />, a map beside its neighbors in the 3D view), or, for a map beyond a
///     passage whose edge facing the shown map does not lead back, that key with the shown map's id
///     (<see cref="TravelsWorldIds.OpenMapFrom" />, design d20 D17), and resolves to that map's model
///     (<see cref="TravelsWorldSource.LoadModelAsync" />). The scenes place no billboard of their own (the
///     objects stand as billboard cards inside each map's model, <c>TravelsSceneCards</c>), so no sprite key resolves.
/// </summary>
/// <param name="source">The world source that owns the install, its view pictures and its interiors.</param>
internal sealed class TravelsWorldSceneContent(TravelsWorldSource source) : IWorldSceneContentProvider
{
    /// <inheritdoc />
    public ValueTask<ModelDocument?> LoadModelAsync(string modelKey, CancellationToken cancellationToken = default)
    {
        return source.LoadModelAsync(modelKey, cancellationToken);
    }

    /// <inheritdoc />
    public ValueTask<DecodedImage?> LoadSpriteAsync(string spriteKey, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(spriteKey);
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult<DecodedImage?>(null);
    }
}
