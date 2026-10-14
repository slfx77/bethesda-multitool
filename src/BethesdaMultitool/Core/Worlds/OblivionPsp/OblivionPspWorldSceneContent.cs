using Slfx77.Multitool.Core.Media;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>
///     Resolves an Oblivion PSP scene's content keys for the shared default renderer: a model key is a zone's identity
///     (<see cref="OblivionPspWorldIds.Zone" />) and resolves to the render world's <c>ModelDocument</c>
///     (<see cref="OblivionPspWorldSource.LoadModelAsync" />). The scene places no billboard, so no sprite key resolves.
/// </summary>
/// <param name="source">The world source that owns the install.</param>
internal sealed class OblivionPspWorldSceneContent(OblivionPspWorldSource source) : IWorldSceneContentProvider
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
