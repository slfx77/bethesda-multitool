using BethesdaMultitool.Core.WorldData.ObjectLod;
using BethesdaMultitool.Core.WorldData.TerrainLod;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData.TerrainLod;

/// <summary>
///     The world check the distant terrain renderer runs at load (FO76-TERRLOD T2, T9), so a grid level the map H2 cannot
///     draw, or a Starfield-style terrain file, leaves the lane unloaded instead of throwing on the render thread every
///     frame. Grids are synthetic; Appalachia's (-190, -221, 512, 4, 32) is the retail shape (Read, ObjectLodSettings).
/// </summary>
public sealed class TerrainLodWorldSupportTests
{
    /// <summary>
    ///     Levels 4 to 32 map to BTD levels 1 to 4: no refusal for a Fallout 76 terrain file. Near miss: a check that
    ///     refuses the retail grid turns the distant terrain off everywhere.
    /// </summary>
    [Fact]
    public void RetailGrid_IsAccepted()
    {
        Assert.Null(TerrainLodWorldSupport.Refusal(new ObjectLodSettings(-190, -221, 512, 4, 32), false));
    }

    /// <summary>
    ///     L64 is a node level (ObjectLodSettings.IsNodeLevel) but would draw BTD level 5, which no BTD stores; a grid of
    ///     8 to 64 is refused naming L64, and so are 64 to 64 and 4 to 512. Near miss: checking MinLevel only accepts 8 to
    ///     64 and 4 to 512.
    /// </summary>
    [Fact]
    public void GridWithALevelTheMapCannotDraw_IsRefusedNamingTheLevel()
    {
        var refusal = TerrainLodWorldSupport.Refusal(new ObjectLodSettings(0, 0, 512, 8, 64), false);
        Assert.NotNull(refusal);
        Assert.Contains("L64", refusal, StringComparison.Ordinal);

        Assert.NotNull(TerrainLodWorldSupport.Refusal(new ObjectLodSettings(0, 0, 512, 64, 64), false));
        Assert.NotNull(TerrainLodWorldSupport.Refusal(new ObjectLodSettings(0, 0, 512, 4, 512), false));
    }

    /// <summary>
    ///     A Starfield-style terrain file is refused even under the retail grid. Near miss: checking the grid alone loads
    ///     a Starfield-layout file, which the Fallout 76 planner was not written for.
    /// </summary>
    [Fact]
    public void StarfieldTerrainFile_IsRefused()
    {
        var refusal = TerrainLodWorldSupport.Refusal(new ObjectLodSettings(-190, -221, 512, 4, 32), true);
        Assert.NotNull(refusal);
        Assert.Contains("Starfield", refusal, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A grid no <c>.lod</c> file could produce (the default value, levels 0) is refused, not walked: doubling 0 never
    ///     passes MaxLevel. Near miss: a level walk without the guard never returns.
    /// </summary>
    [Fact]
    public void DefaultGrid_IsRefusedWithoutWalking()
    {
        Assert.NotNull(TerrainLodWorldSupport.Refusal(default, false));
    }
}
