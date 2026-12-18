using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Redguard;

/// <summary>
///     The map state of the two saves the staged Steam build holds, read through the app and checked against an
///     independent Python oracle (RG-SAVE-MAP/oracle/rg_save_map_oracle.py, December 17, 2026: its own section walk and
///     its own readers of <c>SMGR</c>, <c>SMRP</c>, <c>SMCO</c>, <c>SMSH</c>, <c>SVCM</c> and <c>SMFM</c>). Both saves
///     hold the same map state.
///     <para>
///         Control: every list head's first object stands, where it is now or where it started, in a cell of the
///         cell map that holds the head's grid, when a cell spans 512 world units (19 of 19); at 256 or 1,024 units
///         none does.
///     </para>
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class RedguardSaveMapRetailTests
{
    private static readonly RedguardSaveGridHead[] OracleHeads =
    [
        new(4, 41), new(5, 39), new(6, 42), new(9, 45), new(12, 44), new(14, 50), new(15, 55), new(20, 57),
        new(22, 59), new(24, 61), new(29, 60), new(30, 43), new(31, 62), new(32, 36), new(33, 46), new(34, 47),
        new(35, 58), new(36, 37), new(37, 56)
    ];

    /// <summary>The cells in use as the oracle lists them: column, row, grid, row by row.</summary>
    private static readonly (int Column, int Row, int Grid)[] OracleCells =
    [
        (63, 60, 1), (63, 61, 32), (64, 61, 2), (66, 61, 3), (59, 62, 6), (61, 62, 7), (66, 62, 36), (67, 62, 9),
        (58, 63, 5), (59, 63, 4), (61, 63, 30), (63, 63, 26), (64, 63, 8), (70, 63, 10), (59, 64, 11), (62, 64, 27),
        (63, 64, 12), (64, 64, 14), (67, 64, 16), (70, 64, 33), (59, 65, 34), (62, 65, 13), (64, 65, 15),
        (58, 66, 17), (62, 66, 18), (70, 66, 21), (71, 66, 28), (58, 67, 37), (64, 67, 19), (68, 67, 20),
        (71, 67, 35), (58, 68, 22), (60, 69, 23), (65, 69, 24), (60, 70, 29), (62, 71, 25), (62, 72, 31)
    ];

    [Theory]
    [MemberData(nameof(RedguardSaveGameRetailTests.Saves), MemberType = typeof(RedguardSaveGameRetailTests))]
    public void Map_ReadsAsTheOracle(string slot, string name, string sha256)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var map = Read(slot, name, sha256).Map;

        Assert.Equal(OracleHeads, map.GridHeads);
        Assert.NotNull(map.GridCells);
        Assert.Equal(OracleCells, map.GridCells
            .Select(static (grid, index) => (Column: index % RedguardSaveMap.GridSide,
                Row: index / RedguardSaveMap.GridSide, Grid: (int)grid))
            .Where(static cell => cell.Grid != 0));
        Assert.Equal(37, map.GridsInUse);
        Assert.Equal(0, map.Ropes);
        Assert.Equal([0, 1, 2, 3, 4], map.CodeObjects);
        Assert.NotNull(map.Shells);
        var shell = Assert.Single(map.Shells);
        Assert.Equal("COMMON", shell.Name);
        Assert.Equal([2, 0], shell.Values);
        Assert.Equal(Enumerable.Repeat(RedguardSaveObject.PlayerId, 9), map.CameraTargets);
        Assert.Equal(3, map.CurrentCamera);
        Assert.Equal(Enumerable.Repeat(RedguardSaveMap.NoObject, RedguardSaveMap.FamilyCount), map.FamilyObjects);
    }

    [Theory]
    [MemberData(nameof(RedguardSaveGameRetailTests.Saves), MemberType = typeof(RedguardSaveGameRetailTests))]
    public void GridHeads_StandInTheirGridsCellWhenACellSpans512Units(string slot, string name, string sha256)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var save = Read(slot, name, sha256);
        Assert.NotNull(save.Objects);
        Assert.NotNull(save.Map.GridHeads);
        Assert.NotNull(save.Map.GridCells);
        IReadOnlyList<RedguardSaveObject> objects = save.Objects;
        IReadOnlyList<RedguardSaveGridHead> heads = save.Map.GridHeads;
        IReadOnlyList<ushort> cells = save.Map.GridCells;
        var firsts = heads.Select(head => objects.Single(item => item.Id == head.FirstObject)).ToList();

        int Filed(int units) => heads.Where((head, i) =>
            InGrid(firsts[i].Position, head.Grid, units) || InGrid(firsts[i].Start, head.Grid, units)).Count();

        bool InGrid(RedguardRgmVector position, int grid, int units)
        {
            var column = ((position.X >> 8) & 0xFFFF) / units;
            var row = ((position.Z >> 8) & 0xFFFF) / units;
            return column < RedguardSaveMap.GridSide && row < RedguardSaveMap.GridSide &&
                   cells[(row * RedguardSaveMap.GridSide) + column] == grid;
        }

        Assert.Equal(19, Filed(RedguardSaveMap.GridCellUnits));
        Assert.Equal(0, Filed(256));
        Assert.Equal(0, Filed(1024));
        // The app's own filing agrees for every head's object where it is now but one (grid 20's object 57, which
        // stands where it started).
        Assert.Equal(18, heads.Where((head, i) => RedguardSaveMap.CellOf(firsts[i].Position) is var cell &&
            cells[(cell.Row * RedguardSaveMap.GridSide) + cell.Column] == head.Grid).Count());
    }

    private static RedguardSaveGame Read(string slot, string name, string sha256)
    {
        var path = Path.Combine(RedguardSaveGameRetailTests.DataRoot(), "SAVEGAME", "SAVEGAME." + slot,
            RedguardSaveGame.FileName);
        var bytes = File.ReadAllBytes(path);
        Assert.Equal(sha256, Convert.ToHexStringLower(SHA256.HashData(bytes))); // the file the oracle read
        var save = RedguardSaveGame.Parse(bytes, path);
        Assert.Equal(name, save.Name);
        return save;
    }
}
