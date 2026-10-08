using Slfx77.Multitool.Core.Media;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.Arena;

/// <summary>
///     Resolves an Arena scene's content keys for the shared default renderer: a model key is a document identity
///     (<see cref="ArenaWorldIds" />) and resolves to the <c>ModelDocument</c> the Arena scene readers build for that level
///     (<see cref="ArenaWorldSource.LoadModelAsync" />). Arena scenes place no billboard yet, so no sprite key resolves.
/// </summary>
/// <param name="source">The world source that owns the install and the generator.</param>
internal sealed class ArenaWorldSceneContent(ArenaWorldSource source) : IWorldSceneContentProvider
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
