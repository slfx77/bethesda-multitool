using Slfx77.Multitool.Core.Media;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>
///     Resolves an Oblivion PSP scene's content keys for the shared default renderer
///     (<see cref="OblivionPspWorldSource.LoadModelAsync" />): the scene's keys are the zone's parts
///     (<see cref="OblivionPspWorldIds.TryParsePart" />: the world and sky domes, a lit placement's own document, a shared
///     unlit model), and the bare zone identity (<see cref="OblivionPspWorldIds.Zone" />) resolves to the whole-zone
///     document, which the export lane reads. The scene places no billboard, so no sprite key resolves.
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
