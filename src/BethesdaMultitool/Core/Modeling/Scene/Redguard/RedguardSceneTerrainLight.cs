namespace BethesdaMultitool.Core.Modeling.Scene.Redguard;

/// <summary>
///     The WORLD.INI world whose sun and ambient a Redguard map's terrain is shaded under (B6,
///     <see cref="RedguardSceneTerrainShading" />), which only a world view asks for: the Redguard world source passes it
///     to the scene reader's internal constructor for a
///     <see cref="Slfx77.Multitool.Core.Models.Sources.ModelReadPurpose.Preview" /> read. The registered reader never
///     carries one, so a conversion keeps the raw texels.
/// </summary>
/// <param name="WorldIndex">The world's bracketed WORLD.INI index.</param>
/// <param name="Basis">
///     Why this world, in a clause the scene notes quote: for example the first of the worlds that register the map.
/// </param>
internal sealed record RedguardSceneTerrainLight(int WorldIndex, string Basis);
