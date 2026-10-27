namespace BethesdaMultitool.Core.Formats.Esm.Models.World;

/// <summary>
///     What a <see cref="LandHeightmap" />'s heights are (<see cref="LandHeightmap.Origin" />): a record's, or
///     TESObjectLAND::CreateLandscape's flat grid, which no record stores. Fallout 3, New Vegas, Skyrim and Oblivion build
///     that grid for a gridded exterior cell whose LAND they read no heights for: four 17 x 17 quads at 128 units, normals
///     (0, 0, 1), vertex colors (1, 1, 1, 0), at the world's own DNAM default land height, else -2048.0 (Oblivion always
///     -2048.0), textured with a default land texture built in code (read and emulated in all four engines and
///     independently verified; TestOutput/flat-default-land-20261026, docs/formats/landscape-default-plane-20261026.md).
///     Public, so the TES4 load-order rebaser, which copies public properties and returns enum values unchanged, keeps it.
/// </summary>
public enum LandHeightmapOrigin : byte
{
    /// <summary>A LAND record's VHGT, a runtime capture or injected BTD heights.</summary>
    Record = 0,

    /// <summary>
    ///     CreateLandscape's flat grid for a cell with no LAND record: TESObjectCELL::GetLand makes a LAND and
    ///     TESObjectLAND::LoadVertices runs CreateLandscape and Attach3D (FO3NV-B1, SK-B1, OB-B1).
    /// </summary>
    EngineDefaultNoLand = 1,

    /// <summary>
    ///     CreateLandscape's flat grid under a LAND record that has no VHGT; the LAND's own VCLR, BTXT, ATXT and VTXT draw
    ///     over it (SK-B2, OB-B2; Fallout 3 and New Vegas Inferred, FO3NV-B6).
    /// </summary>
    EngineDefaultNoHeights = 2,

    /// <summary>
    ///     CreateLandscape's flat grid for a WRLD PNAM bit 0 child cell whose source worldspace has no LAND heights at the
    ///     grid: LoadVerticesIntoArrays returns before reading any record (TestOutput/pnam-parent-terrain-20261022).
    /// </summary>
    EngineDefaultRemapped = 3
}
