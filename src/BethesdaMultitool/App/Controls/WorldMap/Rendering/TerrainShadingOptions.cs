using BethesdaMultitool.Core.WorldData;

namespace BethesdaMultitool;

/// <summary>
///     How the rendered "Terrain textures" layer is shaded. <see cref="VertexColors" /> multiplies the VCLR the game
///     draws (on by default; off is a diagnostic). <see cref="Light" /> is the map's light: each game's sun and
///     ambient at the chosen hour by default (<see cref="MapDaylightResolver" />), the labelled
///     <see cref="MapGroundLight.FlatDiagnostic" /> when the map's Lighting switch is off, null to draw unlit; with
///     Shaded relief on it is that light's <see cref="MapGroundLight.WithRelief" />. <c>default</c> draws the raw
///     diffuse, unlit.
/// </summary>
internal readonly record struct TerrainShadingOptions(bool VertexColors, MapGroundLight? Light = null);
