using BethesdaMultitool.Core.Formats.Travels;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels;

/// <summary>
///     The column names of the Stormhold and Dawnstar tables. Every expected value is copied from the specification
///     reader's answers (TestOutput/mobile-20261111/TRV-ACTORS/spec/COLUMNS.md: the Q1 table and the "Names proposed"
///     table for the 17 monster names and the four columns no code reads; the column 11 paragraph for the ailment names;
///     Q3 for the gift levels; Q5 for the prices) or worked out by hand from a bit pattern, never from the code under test.
/// </summary>
public sealed class TravelsColumnNamesTests
{
    /// <summary>monstersin.dat's 17 names in column order (COLUMNS.md Q1 and "Names proposed").</summary>
    private static readonly string[] MonsterFields =
    [
        "Id", "Family", "SkillAdvantageCap", "AttackChance", "AttackRank", "Damage", "DefenseChance", "DefenseRank",
        "Armor", "MagicResistChance", "MagicRank", "Affliction", "Column12", "Column13", "HitPoints", "DropChance",
        "LootRolls"
    ];

    /// <summary>The columns no code of either game reads after the load (COLUMNS.md, the two censuses).</summary>
    private static readonly int[] NotReadColumns = [0, 1, 12, 13];

    /// <summary>Dawnstar's ailments 1 to 8 (COLUMNS.md, column 11).</summary>
    private static readonly string[] DawnstarAilments =
    [
        "Frost Limbs", "Snow Mirage", "Blind", "Troll Thirst", "Glacier Curse", "Grievous Harm", "Terrified",
        "Winter Worn"
    ];

    /// <summary>Stormhold's ailments 1 to 8 (COLUMNS.md, column 11).</summary>
    private static readonly string[] StormholdAilments =
    [
        "Stone Blood", "Delusions", "Blind", "Vampirism", "Mana Burn", "Grievous Harm", "Terrified", "Haunted"
    ];

    /// <summary>
    ///     All 17 names in file order, each row's index its position, and exactly columns 0, 1, 12 and 13 not read. A
    ///     table with columns 6 and 7 swapped gives "DefenseRank" at position 6; Family marked read gives 0, 12, 13.
    /// </summary>
    [Fact]
    public void Monsters_AreTheSeventeenColumnsInFileOrder()
    {
        var columns = TravelsColumnNames.Monsters;

        Assert.Equal(MonsterFields, columns.Select(static column => column.Field));
        Assert.Equal(Enumerable.Range(0, 17), columns.Select(static column => column.Index));
        Assert.Equal(NotReadColumns,
            columns.Where(static column => !column.IsRead).Select(static column => column.Index));
        Assert.All(columns, static column => Assert.False(string.IsNullOrWhiteSpace(column.Meaning)));
        Assert.Equal(TravelsColumnNames.AfflictionField, columns[11].Field);
    }

    /// <summary>
    ///     Each game's own names for values 1 to 8. One table for both games gives "Stone Blood" for Dawnstar's 1; a
    ///     zero-based lookup gives "Snow Mirage" for 1.
    /// </summary>
    [Fact]
    public void AfflictionName_IsEachGamesOwnName()
    {
        for (var value = 1; value <= 8; value++)
        {
            Assert.Equal(DawnstarAilments[value - 1], TravelsColumnNames.AfflictionName(BethesdaGame.Dawnstar, value));
            Assert.Equal(StormholdAilments[value - 1], TravelsColumnNames.AfflictionName(BethesdaGame.Stormhold, value));
        }
    }

    /// <summary>0 is "none", and a value past 8 names nothing; both give no name in both games.</summary>
    [Theory]
    [InlineData(BethesdaGame.Dawnstar, 0)]
    [InlineData(BethesdaGame.Dawnstar, 9)]
    [InlineData(BethesdaGame.Stormhold, 0)]
    [InlineData(BethesdaGame.Stormhold, -1)]
    public void AfflictionName_IsNullOutsideOneToEight(BethesdaGame game, int value)
    {
        Assert.Null(TravelsColumnNames.AfflictionName(game, value));
    }

    /// <summary>The power byte's field is chosen by the type NUMBER (COLUMNS.md Q3), the same in both games.</summary>
    [Theory]
    [InlineData(1, "WeaponValue")]
    [InlineData(4, "WeaponValue")]
    [InlineData(5, "ArmorValue")]
    [InlineData(10, "ArmorValue")]
    [InlineData(11, "GiftAppreciation")]
    [InlineData(12, "Power")]
    [InlineData(13, "Power")]
    [InlineData(15, "Power")]
    [InlineData(0, "Power")]
    public void PowerField_IsChosenByTheTypeNumber(int typeIndex, string expected)
    {
        Assert.Equal(expected, TravelsColumnNames.PowerField(typeIndex));
    }

    /// <summary>
    ///     0x93 is 10 01 00 11: levels 2, 1, 0, 3 from the highest bit pair down (COLUMNS.md Q3: Alhavara bits 7-6,
    ///     Beatrice 5-4, Chung 3-2, Delacroix 1-0; Stormhold's persons 0 to 3 in the same order). Read from the low end
    ///     the levels would be 3, 0, 1, 2.
    /// </summary>
    [Fact]
    public void GiftAppreciation_ReadsFourLevelsFromTheHighBitsDown()
    {
        Assert.Equal("Alhavara: 2, Beatrice: 1, Chung: 0, Delacroix: 3",
            Assert.IsType<string>(TravelsColumnNames.PowerValue(BethesdaGame.Dawnstar, 11, 0x93)));
        Assert.Equal("person 0: 2, person 1: 1, person 2: 0, person 3: 3",
            Assert.IsType<string>(TravelsColumnNames.PowerValue(BethesdaGame.Stormhold, 11, 0x93)));
    }

    /// <summary>
    ///     Types 1 to 10 show the signed value both games read: 0xCE is 206 stored and -50 signed; 0x7F stays 127 and 0x80
    ///     becomes -128 (both sides of the sign bit). Every other type shows the stored byte (Stormhold's Hollow Crystal
    ///     15, Dawnstar's Magic Item 13). An unsigned reading gives 206 for the weapon; a signed one for type 15 gives -50.
    /// </summary>
    [Theory]
    [InlineData(BethesdaGame.Dawnstar, 1, 0xCE, -50)]
    [InlineData(BethesdaGame.Stormhold, 10, 0xCE, -50)]
    [InlineData(BethesdaGame.Dawnstar, 4, 0x7F, 127)]
    [InlineData(BethesdaGame.Stormhold, 5, 0x80, -128)]
    [InlineData(BethesdaGame.Stormhold, 15, 0xCE, 206)]
    [InlineData(BethesdaGame.Dawnstar, 13, 0xCE, 206)]
    public void PowerValue_IsSignedForWeaponsAndArmorOnly(BethesdaGame game, int typeIndex, int power, int expected)
    {
        Assert.Equal(expected, Assert.IsType<int>(TravelsColumnNames.PowerValue(game, typeIndex, (byte)power)));
    }

    /// <summary>
    ///     Columns D and E are Dawnstar's buy and sell prices (COLUMNS.md Q5 items 1 and 2); Stormhold never reads them, so
    ///     they keep their neutral names. Swapped buy and sell give SellPrice for column D.
    /// </summary>
    [Fact]
    public void PriceFields_AreNamedInDawnstarOnly()
    {
        Assert.Equal("BuyPrice", TravelsColumnNames.BuyField(BethesdaGame.Dawnstar));
        Assert.Equal("SellPrice", TravelsColumnNames.SellField(BethesdaGame.Dawnstar));
        Assert.Equal("Value", TravelsColumnNames.BuyField(BethesdaGame.Stormhold));
        Assert.Equal("Value35", TravelsColumnNames.SellField(BethesdaGame.Stormhold));
    }

    /// <summary>Another game has none of these tables, so each per-game member refuses it.</summary>
    [Fact]
    public void AnotherGame_IsRefused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => TravelsColumnNames.AfflictionName(BethesdaGame.Arena, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => TravelsColumnNames.PowerValue(BethesdaGame.Arena, 1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => TravelsColumnNames.BuyField(BethesdaGame.Arena));
        Assert.Throws<ArgumentOutOfRangeException>(() => TravelsColumnNames.SellField(BethesdaGame.Arena));
    }
}
