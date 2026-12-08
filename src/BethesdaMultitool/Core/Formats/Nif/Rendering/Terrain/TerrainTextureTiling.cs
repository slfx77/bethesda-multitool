using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Terrain;

internal static class TerrainTextureTiling
{
    /// <summary>Diffuse texture repeats along a full exterior cell at the shipped settings.</summary>
    internal static float RepeatsPerCell(BethesdaGame game) => game switch
    {
        BethesdaGame.Morrowind => MorrowindLandTexturing.SquaresPerEdge,
        BethesdaGame.Oblivion or BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas => 16f,
        BethesdaGame.Skyrim => 24f,
        // Ordinary LAND BSTriShape uses the authored UVs. FO4's separate instance-group draw synthesizes its own.
        BethesdaGame.Fallout4 => 12f,
        _ => 8f
    };
}
