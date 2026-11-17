using Slfx77.Multitool.Core.Media;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.Shadowkey;

/// <summary>
///     Resolves a Shadowkey scene's content keys for the shared default renderer: a model key is a zone's identity
///     (<see cref="ShadowkeyWorldIds.Zone" />), which resolves to the zone's geometry the zone reader composes for the world
///     view, or a slot key (<see cref="ShadowkeyWorldIds.Slot" />), which resolves to a placement's Placement-shape document
///     at its slot, skin and frame, or a billboard key (<see cref="ShadowkeyWorldIds.Billboard" />), which resolves to an
///     effect's one-node billboard document (<see cref="ShadowkeyWorldSource.LoadModelAsync" />). The scene places no
///     <c>WorldSceneBillboard</c>: an effect is an instance whose model holds a billboard node, so no sprite key resolves.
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
