using System.Numerics;
using BethesdaMultitool.Core.WorldData;

namespace BethesdaMultitool;

/// <summary>
///     Compatibility selection for UI paths that still expose terrain shading as a single choice.
///     Newer render code uses independent <see cref="TerrainShadingOptions.VertexColors" /> and
///     <see cref="TerrainShadingOptions.HillShade" /> flags.
/// </summary>
internal enum TerrainShadingMode
{
    /// <summary>Raw blended diffuse, no modulation.</summary>
    None,

    /// <summary>Multiply by the bilinearly-interpolated per-vertex VCLR color.</summary>
    VertexColors,

    /// <summary>
    ///     Multiply by a Lambertian hillshade computed from the cell's height field (a diagnostic, not the game's
    ///     light).
    /// </summary>
    HillShade
}

/// <summary>
///     How the rendered "Terrain textures" layer is shaded. <see cref="VertexColors" /> multiplies the VCLR the game
///     draws (on by default; off is a diagnostic). <see cref="Light" /> is the map's light: each game's sun and
///     ambient at the chosen hour by default (<see cref="MapDaylightResolver" />), the labelled
///     <see cref="MapGroundLight.FlatDiagnostic" /> when the map's Lighting switch is off, null to draw unlit.
///     <see cref="HillShade" /> is the hill-shade DIAGNOSTIC (off by default): a fixed north-west relief that replaces
///     the light while on, <see cref="LightDir" /> (null = the renderer's NW default) and <see cref="ZScale" /> its
///     parameters. <c>default</c> draws the raw diffuse, unlit.
/// </summary>
internal readonly record struct TerrainShadingOptions(
    bool VertexColors,
    bool HillShade,
    Vector3? LightDir = null,
    float ZScale = WorldMapHillshadeRenderer.DefaultZScale,
    MapGroundLight? Light = null)
{
    internal static readonly TerrainShadingOptions None = new(false, false);

    internal TerrainShadingOptions(TerrainShadingMode mode, Vector3? lightDir = null)
        : this(mode == TerrainShadingMode.VertexColors, mode == TerrainShadingMode.HillShade, lightDir)
    {
    }
}
