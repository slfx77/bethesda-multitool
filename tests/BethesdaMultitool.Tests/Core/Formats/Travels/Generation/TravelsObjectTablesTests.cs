using BethesdaMultitool.Core.Formats.Travels.Generation;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Core.Worlds.Travels;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels.Generation;

/// <summary>
///     <see cref="TravelsObjectTables.Read" /> over synthetic installs unpacked into a directory
///     (<see cref="TravelsWorldTestData.WriteDirectory" />, mounted as Explore mounts one): where each table's bytes
///     come from, the games' load order of the refusals, and which file a refusal names.
/// </summary>
public sealed class TravelsObjectTablesTests
{
    private const string Lump = "datfiles.lmp";

    /// <summary>
    ///     A Dawnstar directory holds the three tables in <c>datfiles.lmp</c>, the lump's <c>monstersin.dat</c> the
    ///     14-type table, and a loose <c>monstersin.dat</c> of 41 types: the tables read, and the monster table has 41
    ///     types (the copy the mount serves wins over the lump member, as for every table of the install). Control:
    ///     the lump member first gives 14.
    /// </summary>
    [Fact]
    public void Read_TakesTheMountedCopyThenTheLumpMember()
    {
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            [Lump] = TravelsWorldTestData.Lump(
            [
                (TravelsObjectTestData.ItemFile, TravelsObjectTestData.Items()),
                (TravelsObjectTestData.DropFile, TravelsObjectTestData.Drops()),
                (TravelsObjectTestData.MonsterFile, TravelsObjectTestData.Monsters(14))
            ]),
            [TravelsObjectTestData.MonsterFile] = TravelsObjectTestData.Monsters(TravelsObjectTestData.WorldMonsterTypes)
        };

        var tables = Read(BethesdaGame.Dawnstar, files, Lump);

        Assert.True(tables.IsRead, tables.Refusal);
        Assert.Null(tables.Refusal);
        Assert.Equal(TravelsObjectTestData.WorldMonsterTypes, tables.Monsters.Monsters.Length);
        Assert.Equal(6, tables.Items.Items.Length);
        Assert.Equal(12, tables.Drops.RowCount);
    }

    /// <summary>
    ///     An install without <c>itemsin.dat</c> AND without <c>monstersin.dat</c> is refused naming
    ///     <c>itemsin.dat</c>, the games' first load: Dawnstar with the lump named, Stormhold (loose) without. Control:
    ///     the order monsters, items, dropped items names <c>monstersin.dat</c>.
    /// </summary>
    [Fact]
    public void Read_RefusesAMissingTable_InLoadOrder()
    {
        var dawnstar = new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            [Lump] = TravelsWorldTestData.Lump([(TravelsObjectTestData.DropFile, TravelsObjectTestData.Drops())])
        };
        var stormhold = new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            [TravelsObjectTestData.DropFile] = TravelsObjectTestData.Drops()
        };

        var dawnstarTables = Read(BethesdaGame.Dawnstar, dawnstar, Lump);
        var stormholdTables = Read(BethesdaGame.Stormhold, stormhold, null);

        Assert.False(dawnstarTables.IsRead);
        Assert.Equal("the install holds no itemsin.dat (neither loose nor in datfiles.lmp)", dawnstarTables.Refusal);
        Assert.False(stormholdTables.IsRead);
        Assert.Equal("the install holds no itemsin.dat", stormholdTables.Refusal);
    }

    /// <summary>
    ///     A Dawnstar lump whose <c>monstersin.dat</c> is one byte (its 4-byte count does not fit): the reason names
    ///     the table, <c>monstersin.dat does not read: </c>. Control: a handler that names the lump for every
    ///     <see cref="InvalidDataException" /> gives <c>datfiles.lmp does not read: </c>.
    /// </summary>
    [Fact]
    public void Read_RefusesAnUnreadableTable()
    {
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            [Lump] = TravelsWorldTestData.Lump(
            [
                (TravelsObjectTestData.ItemFile, TravelsObjectTestData.Items()),
                (TravelsObjectTestData.DropFile, TravelsObjectTestData.Drops()),
                (TravelsObjectTestData.MonsterFile, [0x00])
            ])
        };

        var tables = Read(BethesdaGame.Dawnstar, files, Lump);

        Assert.False(tables.IsRead);
        Assert.NotNull(tables.Refusal);
        Assert.StartsWith("monstersin.dat does not read: ", tables.Refusal, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A Dawnstar directory whose <c>datfiles.lmp</c> is 3 bytes (a lump is at least 9, so its parse throws
    ///     <see cref="InvalidDataException" />): the reason names the lump, <c>datfiles.lmp does not read: </c>.
    ///     Control: a handler that names the table for every <see cref="InvalidDataException" /> gives
    ///     <c>itemsin.dat does not read: </c>.
    /// </summary>
    [Fact]
    public void Read_RefusesAnUnreadableLump()
    {
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            [Lump] = [0x2D, 0x41, 0x2D]
        };

        var tables = Read(BethesdaGame.Dawnstar, files, Lump);

        Assert.False(tables.IsRead);
        Assert.NotNull(tables.Refusal);
        Assert.StartsWith("datfiles.lmp does not read: ", tables.Refusal, StringComparison.Ordinal);
    }

    /// <summary>Writes the files as a directory, mounts it with the game's profile and reads the object tables.</summary>
    private static TravelsObjectTables Read(BethesdaGame game, Dictionary<string, byte[]> files, string? lumpName)
    {
        using var install = TravelsWorldTestData.WriteDirectory(files);
        using var mounted = GameFileSystem.OpenGameRoot(GameProfiles.For(game), install.Root);
        return TravelsObjectTables.Read(mounted, lumpName);
    }
}
