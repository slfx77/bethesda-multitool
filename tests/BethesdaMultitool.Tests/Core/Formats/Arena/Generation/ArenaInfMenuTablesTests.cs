using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Arena.Generation;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Arena.Generation;

/// <summary>The MENU and ITEM tables the .INF loader (0000:EC03) builds, on a synthetic .INF.</summary>
public sealed class ArenaInfMenuTablesTests
{
    private const string Inf = """
                               @FLOORS
                               FLOOR1.IMG
                               TILES.SET #3
                               @WALLS
                               WALL1.IMG
                               *MENU 2
                               DOOR.IMG
                               *MENU 0
                               SHOP.SET #2
                               @FLATS
                               TREE.IMG
                               *ITEM 17
                               LAMP.IMG
                               *ITEM 29
                               BUSH.IMG
                               """;

    [Fact]
    public void FromInf_NumbersSlotsFromOneAcrossFloorsThenWalls()
    {
        var tables = ArenaInfMenuTables.FromInf(ArenaInfFile.ParseText(Inf, "TEST.INF"));

        // Slots: FLOOR1 1, TILES 2-4, WALL1 5, DOOR 6, SHOP 7-8.
        Assert.Equal(6, tables.Menu[2]);
        Assert.Equal(7, tables.Menu[0]);
        Assert.Equal(ArenaInfMenuTables.None, tables.Menu[1]);
        Assert.Equal(ArenaInfMenuTables.MenuCount, tables.Menu.Count);
    }

    [Fact]
    public void FromInf_NumbersFlatsFromZero()
    {
        var tables = ArenaInfMenuTables.FromInf(ArenaInfFile.ParseText(Inf, "TEST.INF"));

        Assert.Equal(1, tables.Items[17]);
        Assert.Equal(2, tables.Items[29]);
        Assert.Equal(ArenaInfMenuTables.None, tables.Items[18]);
        Assert.Equal(new byte[] { 1, 0xFF, 0xFF, 0xFF, 2 }, tables.SnowRemovableFlats);
    }
}
