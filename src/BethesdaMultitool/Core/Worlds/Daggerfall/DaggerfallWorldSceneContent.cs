using Slfx77.Multitool.Core.Media;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.Daggerfall;

/// <summary>
///     Resolves a Daggerfall dungeon scene's content keys for the shared default renderer: a model key is a dungeon's
///     identity (<see cref="DaggerfallWorldIds.Dungeon" />) and resolves to the <c>ModelDocument</c> the dungeon scene reader
///     composes for it (<see cref="DaggerfallWorldSource.LoadModelAsync" />). The reader composes the flats into that
///     document as billboards, so the scene places no billboard of its own and no sprite key resolves.
/// </summary>
/// <param name="source">The world source that owns the install and the companions.</param>
internal sealed class DaggerfallWorldSceneContent(DaggerfallWorldSource source) : IWorldSceneContentProvider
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
