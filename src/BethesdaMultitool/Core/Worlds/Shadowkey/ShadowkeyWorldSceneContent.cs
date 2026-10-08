using Slfx77.Multitool.Core.Media;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.Shadowkey;

/// <summary>
///     Resolves a Shadowkey scene's content keys for the shared default renderer: a model key is a zone's identity
///     (<see cref="ShadowkeyWorldIds.Zone" />) and resolves to the <c>ModelDocument</c> the zone reader composes for that
///     zone (<see cref="ShadowkeyWorldSource.LoadModelAsync" />). The scene places no billboard, so no sprite key resolves.
/// </summary>
/// <param name="source">The world source that owns the install.</param>
internal sealed class ShadowkeyWorldSceneContent(ShadowkeyWorldSource source) : IWorldSceneContentProvider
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
