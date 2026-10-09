using System.Globalization;

namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     One scenery cell of a placed block's ground grid that FALL.EXE draws a flat for (<see cref="DaggerfallRmbSceneGround" />):
///     its cell, the map vertex the stamp writes it to, its raw byte, the nature record it names and the sprite the scene
///     resolved.
/// </summary>
/// <param name="Index">The RMB scenery cell, tile row x 16 + tile column, row 0 north (its identity inside the block).</param>
/// <param name="Vertex">
///     The map vertex the flat stands on, row x 16 + column, row 0 north: <paramref name="Index" />, or one row south on a
///     block whose ground the stamp shifts (<see cref="DaggerfallRmbSceneGround.StampedVertex" />).
/// </param>
/// <param name="Raw">The scenery byte.</param>
/// <param name="Archive">The nature TEXTURE set it draws from (the climate's, <see cref="DaggerfallRmbClimate.NatureArchive" />).</param>
/// <param name="Record">The record, (byte &gt;&gt; 2) - 1.</param>
/// <param name="Sprite">The resolved sprite (its reason when unresolved).</param>
internal sealed record DaggerfallRmbSceneScenery(
    int Index,
    int Vertex,
    byte Raw,
    int Archive,
    int Record,
    DaggerfallSceneFlat Sprite)
{
    /// <summary>The cell's placement identity inside its block: <c>scenery:&lt;index&gt;</c>.</summary>
    public string LocalIdentity => DaggerfallRmbSceneGround.SceneryPrefix + Index.ToString(CultureInfo.InvariantCulture);
}
