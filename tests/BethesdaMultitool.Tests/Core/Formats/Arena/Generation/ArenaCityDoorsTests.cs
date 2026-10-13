using BethesdaMultitool.Core.Formats.Arena.Generation;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Arena.Generation;

/// <summary>
///     The door formula (0000:4438..0000:4448), the palace index, the interior names (0000:506D) and the Imperial palace
///     gate (0000:4192 in province 8).
/// </summary>
public sealed class ArenaCityDoorsTests
{
    private static readonly string[] Prefixes = ["k1", "k2", "k3", "k4", "k5", "k6", "k7", "k8", "k9", "k10", "k11"];

    [Theory]
    [InlineData(72, 0, 1)]
    [InlineData(16, 2, 2)]
    [InlineData(14, 5, 5)]
    [InlineData(0, 0, 0)]
    public void InteriorIndex_IsTheRotatedXorOfTheByteOffsetModuloEight(int column, int row, int expected)
    {
        // (72, 0): D = 0x0090, ror16(D, 4) = 0x0009, xor = 0x0099 = 153, 153 % 8 = 1.
        // (16, 2): D = 0x0220, ror16 = 0x0022, xor = 0x0202, low byte 2.
        Assert.Equal(expected, ArenaCityDoors.InteriorIndex(column, row));
    }

    [Theory]
    [InlineData(7, 1)]
    [InlineData(0x6584, 0x6584 % 3)]
    public void PalaceIndex_IsTheRecordWordModuloThree(int word, int expected)
    {
        Assert.Equal(expected, ArenaCityDoors.PalaceIndex((ushort)word));
    }

    [Fact]
    public void InteriorName_UsesTypeMinusOneAndTheSettlementPalace()
    {
        Assert.Equal("k7_6.x", ArenaCityDoors.InteriorName("%s_%d.x", Prefixes, 7, 5, ArenaCityType.CityState));
        Assert.Equal("k1_1.x", ArenaCityDoors.InteriorName("%s_%d.x", Prefixes, 1, 0, ArenaCityType.CityState));
        Assert.Equal("k9_1.x", ArenaCityDoors.InteriorName("%s_%d.x", Prefixes, 1, 0, ArenaCityType.Town));
        Assert.Equal("k10_3.x", ArenaCityDoors.InteriorName("%s_%d.x", Prefixes, 1, 2, ArenaCityType.Village));
    }

    [Fact]
    public void Find_DispatchesOnTheMenuMatchAndTheDoorForm()
    {
        var tables = ArenaGenerationTables.Read(ArenaSyntheticExecutable.CreateLoadImage());
        var map1 = new ushort[ArenaMemoryPlanes.CellCount];
        byte[] menu = [0x06, 0x0B, 0x11, 0x18, 0x1F, 0x24, 0x29, 0x2D, 0x2E, 0x36, 0xFF, 0x34, 0x35, 0x33, 0xFF, 0xFF];
        map1[0 * 128 + 72] = 0x3434;      // MENU[11]: palace, index = word % 3
        map1[2 * 128 + 16] = 0x1111;      // MENU[2]: mages guild (menu type 7)
        map1[3 * 128 + 3] = 0x2D2D;       // MENU[7]: city gate
        map1[4 * 128 + 4] = 0x1112;       // bytes differ and bit 15 clear: not a door
        map1[5 * 128 + 5] = 0x9206;       // bit 15 set, low six bits 0x06: MENU[0], equipment (6)

        var doors = ArenaCityDoors.Find(map1, menu, ArenaCityType.Village, 7, tables, 0);

        Assert.Equal(4, doors.Count);

        // Palace in a village: type 10, prefix 10 - 1 = "p9"; number 7 % 3 + 1 = 2.
        Assert.Equal(1, doors[0].MenuType);
        Assert.Equal("p92.int", doors[0].InteriorName);

        // Mages guild: prefix 7 - 1 = "p6"; number InteriorIndex(16, 2) + 1 = 3.
        Assert.Equal("p63.int", doors[1].InteriorName);

        Assert.Equal(ArenaDoorAction.LeaveCity, doors[2].Action);
        Assert.Null(doors[2].InteriorName);

        // (5, 5): D = 0x050A, ror16 = 0xA050, xor = 0xA55A, 0x5A % 8 = 2: "p5" + 3.
        Assert.Equal((5, 5, 0), (doors[3].Column, doors[3].Row, doors[3].MenuIndex));
        Assert.Equal("p53.int", doors[3].InteriorName);
    }

    /// <summary>
    ///     In province 8 the palace entries (MENU 11-13) are the Imperial palace gate: no palace interior, the level the
    ///     executable names (the planted one, not a compiled IMPPAL.MIF) and the main-quest stage note. The same plane and
    ///     record word in province 0, which shares the Imperial City's location id byte 0 (North Point), keeps the ordinary
    ///     palace: word 0x5A00 % 3 = 0, the "palace1" a rule keyed on the id byte or the record word would have named.
    /// </summary>
    [Fact]
    public void Find_ImperialProvince_TurnsThePalaceDoorsIntoTheImperialPalaceGate()
    {
        var tables = ArenaGenerationTables.Read(ArenaSyntheticExecutable.CreateLoadImage());
        var map1 = new ushort[ArenaMemoryPlanes.CellCount];
        byte[] menu = [0x06, 0x0B, 0x11, 0x18, 0x1F, 0x24, 0x29, 0x2D, 0x2E, 0x36, 0xFF, 0x34, 0x35, 0x33, 0xFF, 0xFF];
        map1[5 * 128 + 5] = 0x9206;       // MENU[0]: equipment, the same in both provinces
        map1[127 * 128 + 60] = 0xA535;    // MENU[12], the Imperial City's first gate word and cell
        map1[127 * 128 + 61] = 0xA534;    // MENU[11]

        var imperial = ArenaCityDoors.Find(map1, menu, ArenaCityType.CityState, 0x5A00, tables, 8);
        var northPoint = ArenaCityDoors.Find(map1, menu, ArenaCityType.CityState, 0x5A00, tables, 0);

        Assert.Equal(3, imperial.Count);
        Assert.Equal(northPoint[0], imperial[0]);
        Assert.Equal((60, 127, 12), (imperial[1].Column, imperial[1].Row, imperial[1].MenuIndex));
        Assert.Equal((61, 127, 11), (imperial[2].Column, imperial[2].Row, imperial[2].MenuIndex));
        foreach (var gate in imperial.Skip(1))
        {
            Assert.Equal(ArenaDoorAction.EnterImperialPalace, gate.Action);
            Assert.Null(gate.MenuType);
            Assert.Equal(ArenaSyntheticExecutable.ImperialPalaceLevel, gate.InteriorName);
            Assert.Contains("IPALACE.MIF", gate.Note, StringComparison.Ordinal);
            Assert.Contains("stage 8", gate.Note, StringComparison.Ordinal);
            Assert.Contains("stage 9", gate.Note, StringComparison.Ordinal);
        }

        foreach (var palace in northPoint.Skip(1))
        {
            Assert.Equal(ArenaDoorAction.EnterInterior, palace.Action);
            Assert.Equal(ArenaCityDoors.PalaceMenuType, palace.MenuType);
            Assert.Equal("palace1.int", palace.InteriorName);
            Assert.Null(palace.Note);
        }
    }
}
