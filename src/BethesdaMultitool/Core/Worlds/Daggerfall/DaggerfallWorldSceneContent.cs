using Slfx77.Multitool.Core.Media;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.Daggerfall;

/// <summary>
///     Resolves a Daggerfall dungeon or exterior scene's content keys for the shared default renderer
///     (<see cref="DaggerfallWorldSource.LoadModelAsync" />): a dungeon's model key is its identity
///     (<see cref="DaggerfallWorldIds.Dungeon" />) and resolves to the <c>ModelDocument</c> the dungeon scene reader composes
///     for it; an exterior block's model key is its climate set, its ground shift and its BLOCKS.BSA entry name
///     (<see cref="DaggerfallWorldIds.BlockModel" />) and resolves to the RMB scene reader's document of that block under
///     that set and shift, its ground and scenery included. A wilderness's keys (<see cref="DaggerfallWorldIds.WildernessModel(int, int, string, BethesdaMultitool.Core.Modeling.Scene.Daggerfall.DaggerfallRmbClimate, string)" />)
///     resolve to its ground document and its scenery chunks, built from the resident terrain, and an objects-only block
///     key (<see cref="DaggerfallWorldIds.BlockObjectsModel" />) to the RMB scene reader's document of that block without
///     its ground and scenery. Every reader composes its flats into the document as billboards, so a scene places no
///     billboard of its own and no sprite key resolves.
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
