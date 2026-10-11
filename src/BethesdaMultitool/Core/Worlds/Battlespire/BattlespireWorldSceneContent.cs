using Slfx77.Multitool.Core.Media;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.Battlespire;

/// <summary>
///     Resolves a Battlespire scene's content keys for the shared default renderer: a model key is a level's identity
///     (<see cref="BattlespireWorldIds.Level" />), or that identity with one of its LEVELS.TXT lines
///     (<see cref="BattlespireWorldIds.RowModel" />), and resolves to the <c>ModelDocument</c> the Battlespire scene reader
///     composes for that level, lit by the line's ambient when a line names the level (plan slice B10;
///     <see cref="BattlespireWorldSource.LoadModelAsync" />). The reader composes the drawn flats into that document as
///     billboard quads, so the scene places no billboard and no sprite key resolves.
/// </summary>
/// <param name="source">The world source that owns the install and the companions.</param>
internal sealed class BattlespireWorldSceneContent(BattlespireWorldSource source) : IWorldSceneContentProvider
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
