using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Scene.Redguard;

/// <summary>
///     The WORLD.INI world whose sun and ambient a Redguard map's terrain is shaded under (B6,
///     <see cref="RedguardSceneTerrainShading" />), which a world view asks for (the Redguard world source passes it
///     to the scene reader's internal constructor for a
///     <see cref="Slfx77.Multitool.Core.Models.Sources.ModelReadPurpose.Preview" /> read) and an export computes for its
///     world (<see cref="RedguardSceneModelReader.ForExport" />, else
///     <see cref="RedguardSceneModelReader.PlanWorldLight" />). The registered reader never
///     carries one, so a conversion keeps the raw texels unless it is an export with <c>bmt.light=game</c>, which shades
///     under the export's world (<see cref="RedguardSceneModelReader.ForExport" />, else
///     <see cref="RedguardSceneModelReader.PlanWorldLight" />: the plan world).
/// </summary>
/// <param name="WorldIndex">The world's bracketed WORLD.INI index.</param>
/// <param name="Basis">
///     Why this world, in a clause the scene notes quote: for example the first of the worlds that register the map.
/// </param>
internal sealed record RedguardSceneTerrainLight(int WorldIndex, string Basis)
{
    /// <summary>
    ///     Registers a palette light environment where the world view's draw route resolves it, or null. With it the terrain
    ///     is drawn by Shared palette light programs (<see cref="RedguardScenePaletteLight" />: the SHADE row per polygon and
    ///     the HAZE post by view depth), and the shading publishes the terrain's environment through it before the document
    ///     is returned; without it (a reader nobody attached to a registry) the terrain keeps the unlit per-(record, row)
    ///     variants and no haze.
    /// </summary>
    public Action<ScenePaletteLightEnvironment>? PublishPaletteLight { get; init; }
}
