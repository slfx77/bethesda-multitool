using Slfx77.Multitool.Core.Media;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.Redguard;

/// <summary>
///     Resolves a Redguard scene's content keys for the shared default renderer: a model key is a document's identity
///     (<see cref="RedguardWorldDocument.ModelKey" />) and resolves to the <c>ModelDocument</c> the Redguard scene reader
///     composes for the document's map, its terrain shaded under the document's WORLD.INI world
///     (<see cref="RedguardWorldSource.LoadModelAsync" />). The reader composes the flats into that document, so the scene
///     places no billboard and no sprite key resolves.
/// </summary>
/// <param name="source">The world source that owns the install and the companions.</param>
internal sealed class RedguardWorldSceneContent(RedguardWorldSource source) : IWorldSceneContentProvider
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
