using Slfx77.Multitool.Core.Media;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.BrotherhoodOfSteel;

/// <summary>
///     Resolves a Brotherhood of Steel scene's content keys for the shared default renderer: a model key is a level's
///     identity (<see cref="BosLevelWorldIds.Level" />) and resolves to the <c>ModelDocument</c> the scene reader composes
///     for that level (<see cref="BosLevelWorldSource.LoadModelAsync" />). The reader composes the placed objects and actors
///     into that document, so the scene places no billboard and no sprite key resolves.
/// </summary>
/// <param name="source">The world source that owns the install.</param>
internal sealed class BosLevelWorldSceneContent(BosLevelWorldSource source) : IWorldSceneContentProvider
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
