using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Terrain;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Esm.Terrain;

/// <summary>
///     How a cell that holds TESObjectLAND::CreateLandscape's flat plane (<see cref="LandHeightmap.IsEngineDefault" />)
///     draws, and how a consumer tells it from a record's heights. The plane is laid down by
///     <c>CellLinkageHandler.InheritTerrainFromParentWorldspaces</c> (TestOutput/flat-default-land-20261026,
///     docs/formats/landscape-default-plane-20261026.md); everything here is read in the Fallout 3, New Vegas, Skyrim
///     and Oblivion executables and independently verified unless a member says otherwise.
/// </summary>
internal static class EngineDefaultLandPlane
{
    /// <summary>
    ///     <paramref name="heightmap" /> when a record holds it, null when it is the engine's flat plane: what a record
    ///     report, an export or the dmp-to-esm planner means by "the cell has LAND heights".
    /// </summary>
    internal static LandHeightmap? RecordHeights(LandHeightmap? heightmap)
    {
        return heightmap is { IsEngineDefault: false } ? heightmap : null;
    }

    /// <summary>The plane's height: every vertex sits at the VHGT offset times 8, as every delta is 0.</summary>
    internal static float Height(LandHeightmap plane)
    {
        return plane.HeightOffset * 8f;
    }

    /// <summary>
    ///     True when <paramref name="cell" /> draws the default land texture alone, edges included: its terrain is the
    ///     flat plane and it has no texture layers of its own. CreateLandscape leaves every quad's six layer slots and
    ///     per-vertex layer weights zero, and InitLandscape binds a quad's own textures only (FO3NV-A8, emulated with
    ///     the slots poisoned; SK-A1-source, SK-A5-binding; OB-A4), so the engine draws no neighbor's layer into the
    ///     plane's edge vertices. The 3D cell texture set and the 2D texture blitter skip their cross-cell blend for such a
    ///     cell; a plane under a LAND with its own layers keeps the per-cell path every LAND takes.
    /// </summary>
    internal static bool DrawsDefaultTextureAlone(CellRecord cell)
    {
        return cell.Heightmap is { IsEngineDefault: true } &&
               cell.LandVisualData?.HasTextureLayers != true &&
               cell.LandVisualData?.VtexTextureFormIds is not { Length: > 0 };
    }

    /// <summary>
    ///     Whether a cell's water survives its first load when the cell draws the flat plane: the loaders set the
    ///     has-water flag to (lowest land vertex below GetWaterHeight()), and GetWaterHeight is -FLT_MAX without the flag
    ///     (FO3NV-B9, SK-B4-water, OB-B4). The plane's lowest vertex is its height (Skyrim's GetMinMaxLandHeight returns the
    ///     default height for a LAND without DATA bit 0). This is the catalog-less fallback of
    ///     <c>WorldRenderCache.ResolveEffectiveWaterHeight</c> (interiors, unlinked cells, callers without a
    ///     <c>WorldWaterCatalog</c>), and it keeps a stored Has-Water gate the engine does not apply to an exterior
    ///     (CELL Load forces the bit on): the water stays when the cell flags Has-Water and
    ///     <paramref name="waterHeight" /> lies above the plane; true for a cell without a plane. The catalog applies
    ///     the engines' full rule to every exterior cell of Fallout 3, New Vegas, Skyrim and Oblivion
    ///     (<c>EngineCellWater</c>, docs/formats/exterior-cell-water-20261027.md), the record heights included.
    /// </summary>
    internal static bool KeepsWater(CellRecord cell, float waterHeight)
    {
        return cell.Heightmap is not { IsEngineDefault: true } plane ||
               (cell.HasWater && Height(plane) < waterHeight);
    }

    /// <summary>The cell panel's Terrain Source value for a plane of <paramref name="origin" />.</summary>
    internal static string Describe(LandHeightmapOrigin origin)
    {
        return origin switch
        {
            LandHeightmapOrigin.EngineDefaultNoLand => "Engine default plane (no LAND record)",
            LandHeightmapOrigin.EngineDefaultNoHeights => "Engine default plane under the LAND's own layers (no VHGT)",
            LandHeightmapOrigin.EngineDefaultRemapped => "Engine default (PNAM bit 0 source has no LAND)",
            _ => "LAND record"
        };
    }

    /// <summary>
    ///     The Terrain Source row's sub-items for a cell holding the plane: what the engine draws, and each stated
    ///     approximation of BMT's drawing that applies to this cell. Empty when the cell holds no plane.
    /// </summary>
    internal static IReadOnlyList<(string Name, string Value)> Details(CellRecord cell, BethesdaGame game)
    {
        if (cell.Heightmap is not { IsEngineDefault: true } plane)
        {
            return [];
        }

        var heightSource = plane.Origin == LandHeightmapOrigin.EngineDefaultRemapped
            ? "the child world's own DNAM default land height, Skyrim's source world's, else -2048"
            : "the world's own DNAM default land height, else -2048; Oblivion -2048";
        var details = new List<(string Name, string Value)>
        {
            ("Height", $"{Height(plane):0.###} ({heightSource})"),
            ("Texture", DrawsDefaultTextureAlone(cell)
                ? DefaultTexture(game)
                : "the LAND's own layers over " + DefaultTexture(game)),
            ("Normals", cell.LandVisualData?.HasVertexNormals == true ? "the LAND's VNML" : "(0, 0, 1)"),
            ("Vertex colors", cell.LandVisualData?.HasVertexColors == true ? "the LAND's VCLR" : "(1, 1, 1, 0)"),
            TerrainTextureTiling.RepeatsPerCell(game) switch
            {
                16f => ("Texture tiling", "16 diffuse repeats per cell at the shipped settings"),
                24f => ("Texture tiling", "24 diffuse repeats per cell at the shipped settings"),
                _ => ("Approximation: texture tiling", "8 repeats per cell")
            },
            ("Approximation: distant LOD", "not drawn beyond or under the plane (engine behavior Open)"),
            ("Open: vertex alpha", "the engine land shader's use of alpha 0 is unread; BMT's shader reads RGB only")
        };

        // Every Skyrim LAND drawn without VHGT, the PNAM remapped default included: CreateLandscape takes a pooled
        // LoadedLandData, and only its constructor and the two VHGT branches write the base height (SK-B5).
        if (game == BethesdaGame.Skyrim)
        {
            details.Add(("Approximation: stale LoadedLandData base",
                "drawn at the default height; in play a recycled LoadedLandData adds the base height its last LAND left " +
                "(SK-B5: Read and Emulated; in play Inferred, frequency Open)"));
        }

        return details;
    }

    /// <summary>Formats the game's profile-default landscape texture paths for the terrain detail panel.</summary>
    /// <param name="game">The game profile whose default diffuse and optional normal paths are displayed.</param>
    /// <returns>The diffuse path alone, or the diffuse and normal paths joined with a plus sign.</returns>
    /// <remarks>This is descriptive metadata; it does not open textures, check asset availability or resolve custom INI overrides.</remarks>
    private static string DefaultTexture(BethesdaGame game)
    {
        var diffuse = EngineDefaultLandscapeTexture.DiffuseFor(game);
        var normal = EngineDefaultLandscapeTexture.NormalFor(game);
        return string.IsNullOrEmpty(normal) ? diffuse : diffuse + " + " + normal;
    }
}
