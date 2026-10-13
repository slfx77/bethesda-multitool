using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Arena.Generation;
using BethesdaMultitool.Core.Worlds.Arena;
using BethesdaMultitool.Tests.Core.Formats.Arena.Generation;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Arena;

/// <summary>
///     The labels the world map gives generated doors (<see cref="ArenaWorldDoorLabels" />), on synthetic doors and a
///     synthetic wilderness window: the Imperial palace gate names the level it requests and its stage condition, a
///     wilderness window's taverns and temples carry their cell's names, and a labeled wilderness door replaces the
///     generic menu wall at its voxel on the map (<see cref="ArenaWorldMapBuilder" />).
/// </summary>
public sealed class ArenaWorldDoorLabelsTests
{
    /// <summary>A wilderness .INF with three MENU walls: house (MENU[2] = slot 3), tavern (MENU[3] = 4), temple (MENU[4] = 5).</summary>
    private const string WildernessInf = """
                                         @FLOORS
                                         FLOOR.IMG
                                         @WALLS
                                         WALL.IMG
                                         *MENU 2
                                         HOUSE.IMG
                                         *MENU 3
                                         TAVERN.IMG
                                         *MENU 4
                                         TEMPLE.IMG
                                         """;

    [Fact]
    public void DoorLabel_ImperialPalaceGate_NamesTheLevelAndTheStage()
    {
        var gate = new ArenaCityDoor(60, 127, 12, 0xA535, ArenaDoorAction.EnterImperialPalace, null, "imppal.mif");

        Assert.Equal("Imperial Palace gate (IMPPAL.MIF, main-quest stage 8 only)", ArenaWorldDoorLabels.DoorLabel(gate, null));
    }

    [Fact]
    public void DoorLabel_Building_NamesItsKindNameAndInterior()
    {
        var store = new ArenaCityDoor(7, 31, 0, 0x0606, ArenaDoorAction.EnterInterior, 6, "equip3.mif");
        var palace = new ArenaCityDoor(1, 2, 11, 0x3434, ArenaDoorAction.EnterInterior, ArenaCityDoors.PalaceMenuType, "palace1.mif");

        Assert.Equal("Equipment store 'A Store' (EQUIP3.MIF)", ArenaWorldDoorLabels.DoorLabel(store, "A Store"));
        Assert.Equal("Palace (PALACE1.MIF)", ArenaWorldDoorLabels.DoorLabel(palace, null));
        Assert.Equal("City gate",
            ArenaWorldDoorLabels.DoorLabel(store with { Action = ArenaDoorAction.LeaveCity, InteriorName = null }, null));
    }

    /// <summary>
    ///     The RE's window (31, 31) vectors (door (70, 10) names cell (32, 31), door (10, 70) cell (31, 32): on the retail
    ///     file "Crimson Golem" and "Brotherhood of Mercy"); the house is not named; without the .INF nothing is.
    /// </summary>
    [Fact]
    public void Wilderness_LabelsTheTavernsAndTemplesByTheirCell()
    {
        var (planes, inf) = Window();

        var doors = ArenaWorldDoorLabels.Wilderness(planes, inf, 31, 31, ArenaSyntheticNames.Pools);

        Assert.Equal(2, doors.Count);
        Assert.Equal(new ArenaWorldCityDoor(70, 10, ArenaDoorAction.EnterInterior, "Tavern 'T7 I2' (wilderness cell 32,31)"),
            doors[0]);
        Assert.Equal(new ArenaWorldCityDoor(10, 70, ArenaDoorAction.EnterInterior, "Temple 'P1 Q1.0' (wilderness cell 31,32)"),
            doors[1]);
        Assert.Empty(ArenaWorldDoorLabels.Wilderness(planes, null, 31, 31, ArenaSyntheticNames.Pools));
    }

    /// <summary>
    ///     On the map a labeled wilderness door replaces the menu wall the generic scan finds at its voxel; the unnamed house
    ///     keeps its menu-wall marker.
    /// </summary>
    [Fact]
    public void MapBuilder_ShowsALabeledDoorInsteadOfItsMenuWall()
    {
        var (planes, inf) = Window();
        var doors = ArenaWorldDoorLabels.Wilderness(planes, inf, 31, 31, ArenaSyntheticNames.Pools);
        var level = new ArenaWorldLevel(ArenaWorldDocument.ForWilderness(0, 9, "Abcdef wilderness"), planes,
            ArenaMapKind.Wilderness, "WILD.INF", inf, ArenaInfVoxelTextures.FromInf(inf), null, null,
            Array.Empty<ArenaMifStartPoint>(), doors);

        var markers = ArenaWorldMapBuilder.Build(level, new object(), 1).Document.Layers
            .SelectMany(static layer => layer.Markers).ToList();

        var menu = Assert.Single(markers, static marker => marker.CategoryIndex == ArenaWorldLegend.Menu);
        Assert.Equal("Menu wall 2", menu.Label);
        var labeled = markers.Where(static marker => marker.CategoryIndex == ArenaWorldLegend.BuildingDoor)
            .Select(static marker => marker.Label).ToList();
        Assert.Equal(doors.Select(static door => door.Label), labeled);
    }

    /// <summary>A 128 x 128 window: a tavern word at (70, 10), a temple word at (10, 70), a house word at (20, 20).</summary>
    private static (ArenaLevelPlanes Planes, ArenaInfFile Inf) Window()
    {
        var planes = ArenaWorldTestData.Planes(ArenaMemoryPlanes.Pitch, ArenaMemoryPlanes.Pitch);
        ArenaWorldTestData.Set(planes.Map1, ArenaMemoryPlanes.Pitch, 70, 10, 0x0404);
        ArenaWorldTestData.Set(planes.Map1, ArenaMemoryPlanes.Pitch, 10, 70, 0x0505);
        ArenaWorldTestData.Set(planes.Map1, ArenaMemoryPlanes.Pitch, 20, 20, 0x0303);
        return (planes, ArenaInfFile.ParseText(WildernessInf, "WILD.INF"));
    }
}
