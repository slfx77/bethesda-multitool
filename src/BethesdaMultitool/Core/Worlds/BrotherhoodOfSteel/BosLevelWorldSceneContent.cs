using Slfx77.Multitool.Core.Media;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.BrotherhoodOfSteel;

/// <summary>
///     Resolves a Brotherhood of Steel scene's content keys for the shared default renderer
///     (<see cref="BosLevelWorldSource.LoadModelAsync" />): a part key (<see cref="BosLevelWorldIds.WorldModel" />,
///     <see cref="BosLevelWorldIds.GroundModel" />, <see cref="BosLevelWorldIds.ObjectModel" />; bos-level-instances) resolves
///     to that part of the level the scene reader reads, one instance each, and a level's bare identity
///     (<see cref="BosLevelWorldIds.Level" />) still resolves to the <c>ModelDocument</c> the reader composes for the whole
///     level. Placed objects and actors are model documents, so the scene places no billboard and no sprite key resolves.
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
