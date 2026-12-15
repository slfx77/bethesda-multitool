using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Formats.SaveGame;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.SaveGame;

/// <summary>
///     The saves of the October 1996 Daggerfall demo: six prepared ones of version 0x300, and a played save of the full
///     game in the 1.0 CD's version 0x125, left inside the demo's SAVE3. Every expected value was read outside the app
///     by a Python reader, on December 15, 2026.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class DaggerfallSaveVersionsRetailTests
{
    private const string Build = "The Elder Scrolls II - Daggerfall (1996-10-21, PC - Demo)";
    private const string Played = "SAVE3/SAVE1";

    /// <summary>The character and the place of each save.</summary>
    /// <param name="slot">The folder that holds SAVETREE.DAT.</param>
    /// <param name="save">The name the save was given.</param>
    /// <param name="character">Name, sex, race, class and level.</param>
    /// <param name="figures">Health, spell points and gold.</param>
    /// <param name="place">Region and game clock.</param>
    [Theory]
    [InlineData("SAVE0", "Default Ranger", "The Ranger, Female, Nord, Ranger, 1", "43 / 43, 26 / 26, 100",
        "Betony, 13:32, 4 Morning Star 3E405")]
    [InlineData("SAVE1", "Default Spellsword", "The Spellsword, Male, Wood Elf, Spellsword, 1", "37 / 37, 85 / 85, 700",
        "Betony, 13:32, 4 Morning Star 3E405")]
    [InlineData("SAVE2", "Default Protector, custom class", "The Protector, Male, Argonian, Protector, 1",
        "33 / 33, 159 / 159, 100", "Betony, 13:34, 4 Morning Star 3E405")]
    [InlineData("SAVE3", "Default Warrior", "The Warrior, Male, Dark Elf, Warrior, 1", "45 / 45, 25 / 25, 600",
        "Betony, 13:32, 4 Morning Star 3E405")]
    [InlineData("SAVE4", "Default Sorceror", "The Sorceror, Male, High Elf, Sorcerer, 1", "31 / 31, 207 / 207, 200",
        "Betony, 13:33, 4 Morning Star 3E405")]
    [InlineData("SAVE5", "Default Knight", "The Knight, Female, Breton, Knight, 1", "43 / 43, 25 / 25, 200",
        "Betony, 13:32, 4 Morning Star 3E405")]
    [InlineData(Played, "Stuck", "Marc, Male, High Elf, Nightblade, 2", "41 / 41, 108 / 108, 162",
        "Daggerfall, 06:39, 8 Morning Star 3E405")]
    public void EverySaveShowsTheCharacterAndThePlaceReadOutsideTheApp(string slot, string save, string character,
        string figures, string place)
    {
        var details = Read(slot);

        Assert.Equal(BethesdaGame.Daggerfall, details.Game);
        Assert.Equal(save, One(details, "Save", "Name"));
        Assert.Equal(character, Join(details, "Name", "Sex", "Race", "Class", "Level"));
        Assert.Equal(figures, Join(details, "Health", "Spell points", "Gold"));
        Assert.Equal(place, $"{One(details, "Location", "Region")}, {One(details, "Time", "Game clock")}");
        Assert.Equal("Outside", One(details, "Location", "Environment"));
        // The demo's characters stand at no location: their record id is 0xFFFF0001.
        string[] location = slot == Played ? ["19890"] : [];
        Assert.Equal(location, Values(details, "Location", "Location ID"));
    }

    /// <summary>
    ///     The items in the character's containers with their materials, the spells in its spellbook, and what it
    ///     wears.
    /// </summary>
    [Theory]
    [InlineData("SAVE0",
        "Iron Katana|Steel Battle axe|Silver Staff|Arrow|Iron Short bow|Steel Cuirass|Iron Cuirass|Casual pants|" +
        "Short shirt|Spellbook", "",
        "Upper body clothing=Short shirt|Lower body clothing=Casual pants", "1=_DEMO___")]
    [InlineData("SAVE1", "Iron Shortsword|Iron Saber|Amulet|Short shirt|Casual pants|Spellbook",
        "Shock|Slowfalling|Chameleon",
        "Upper body clothing=Short shirt|Lower body clothing=Casual pants", "1=_DEMO___")]
    [InlineData("SAVE2", "Spellbook", "Shock|Slowfalling|Chameleon", "Equipped items=none", "1=_DEMO___")]
    [InlineData("SAVE3",
        "Iron Gauntlets|Iron Broadsword|Iron Cuirass|Ruby|Ring|Short shirt|Casual pants|Spellbook", "",
        "Upper body clothing=Short shirt|Lower body clothing=Casual pants", "1=_DEMO___")]
    [InlineData("SAVE4", "Ebony Dagger|Steel Shortsword|Spellbook|Casual pants|Short shirt",
        "Fenrik's Door Jam|Slowfalling|Buoyancy|Balyna's Balm|Shock",
        "Upper body clothing=Short shirt|Lower body clothing=Casual pants", "1=_DEMO___")]
    [InlineData("SAVE5", "Iron War axe|Iron Longsword|Ruby|Book|Short shirt|Casual pants|Spellbook", "",
        "Upper body clothing=Short shirt|Lower body clothing=Casual pants", "1=_DEMO___")]
    [InlineData(Played, "Iron Mace|Iron Cuirass|Iron Shortsword|Spellbook|Casual pants|Short shirt|Holy dagger",
        "Chameleon|Buoyancy",
        "Upper body clothing=Short shirt|Right hand=Iron Mace|Left hand=Iron Shortsword|" +
        "Lower body clothing=Casual pants",
        "1=_BRISIEN|3=s0000999|2=s0000977")]
    public void EverySaveListsTheBelongingsReadOutsideTheApp(string slot, string items, string spells, string equipment,
        string quests)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(spells);
        ArgumentNullException.ThrowIfNull(equipment);
        ArgumentNullException.ThrowIfNull(quests);
        var details = Read(slot);

        Assert.Equal(items.Split('|').Order(StringComparer.Ordinal), details.Fields
            .Where(field => field.Section.StartsWith("Inventory: ", StringComparison.Ordinal))
            .Select(field => field.Name).Order(StringComparer.Ordinal));
        Assert.Equal((spells.Length == 0 ? ["Known spells"] : spells.Split('|')).Order(StringComparer.Ordinal),
            details.Fields.Where(field => field.Section == "Spells").Select(field => field.Name)
                .Order(StringComparer.Ordinal));
        Assert.Equal(equipment.Split('|'), details.Fields.Where(field => field.Section == "Equipment")
            .Select(field => $"{field.Name}={field.Value}"));
        Assert.Equal(quests.Split('|').Order(StringComparer.Ordinal), details.Fields
            .Where(field => field.Section == "Quests").Select(field => $"{field.Name}={field.Value}")
            .Order(StringComparer.Ordinal));
    }

    /// <summary>The walks end at each file's last byte, with the counts of the Python reader.</summary>
    [Theory]
    [InlineData("SAVE0", 0x300, 62_157, 356, 46, 53)]
    [InlineData("SAVE1", 0x300, 61_461, 341, 33, 58)]
    [InlineData("SAVE2", 0x300, 61_355, 341, 36, 62)]
    [InlineData("SAVE3", 0x300, 61_793, 354, 33, 64)]
    [InlineData("SAVE4", 0x300, 62_777, 357, 37, 65)]
    [InlineData("SAVE5", 0x300, 61_611, 353, 34, 57)]
    [InlineData(Played, 0x125, 21_051, 44, 40, 66)]
    public void EveryFileOfEverySaveTiles(string slot, int version, int length, int records, int rumors, int lines)
    {
        ArgumentNullException.ThrowIfNull(slot);
        var save = DaggerfallSaveSlot.Load(Slot(slot));

        Assert.Equal((version, length, records),
            (save.Tree.Header.Version, save.Tree.Length, save.Tree.Records.Count));
        Assert.Equal(rumors, save.RumorFile?.Rumors.Count);
        Assert.Equal(lines, save.BiographyLines.Count);
        Assert.Equal(366, save.Vars?.Factions.Count);
        int[] automaps = slot == Played ? [19_890, 50_050, 65_535] : [];
        Assert.Equal(automaps, save.Automaps.Select(automap => automap.LocationId));

        // All but the custom class are one of the disc's own CLASS??.CFG files, byte for byte.
        var career = save.Tree.Character?.Career;
        Assert.NotNull(career);
        var files = Directory.GetFiles(Path.Combine(Root(), "Dag", "DAGDEMO", "ARENA2"), "CLASS*.CFG");
        Assert.NotEmpty(files);
        Assert.Equal(slot == "SAVE2" ? 0 : 1,
            files.Count(file => career.Raw.Span.SequenceEqual(File.ReadAllBytes(file))));
    }

    /// <summary>
    ///     The saved building block is MAPS.BSA's building table of the town, in order and in every field but the
    ///     faction, which is 520 where the map holds 0. The table is found by its first record's bytes.
    /// </summary>
    [Fact]
    public void ThePreparedSavesHoldTheMapsOwnBuildings()
    {
        const int length = DaggerfallSaveTree.BuildingRecordLength;
        var maps = File.ReadAllBytes(Path.Combine(Root(), "Dag", "DAGDEMO", "ARENA2", "MAPS.BSA"));
        foreach (var slot in Enumerable.Range(0, 6))
        {
            var bytes = File.ReadAllBytes(Path.Combine(Slot($"SAVE{slot}"), "SAVETREE.DAT"));
            var tree = DaggerfallSaveTree.Parse(bytes, "SAVETREE.DAT");
            var block = bytes.AsSpan(DaggerfallSaveTree.HeaderLength + 4, 166 * length);
            Assert.Equal(166, tree.BuildingRecords.Count);

            var at = maps.AsSpan().IndexOf((byte[])[.. block[..18], 0, 0, .. block[20..length]]);
            Assert.True(at > 0, "MAPS.BSA holds no record like the first saved building.");
            var filled = 0;
            for (var i = 0; i < tree.BuildingRecords.Count; i++)
            {
                var saved = block.Slice(i * length, length);
                var map = maps.AsSpan(at + i * length, length);
                Assert.True(saved[..18].SequenceEqual(map[..18]) && saved[20..].SequenceEqual(map[20..]),
                    $"SAVE{slot} building {i}");
                var faction = BinaryPrimitives.ReadUInt16LittleEndian(map[18..]);
                filled += faction == 0 ? 1 : 0;
                Assert.Equal(faction == 0 ? 520 : faction, tree.BuildingRecords[i].FactionId);
                Assert.Equal(50_002, tree.BuildingRecords[i].LocationId);
                Assert.Equal(map[24], tree.BuildingRecords[i].BuildingType);
                Assert.Equal(map[25], tree.BuildingRecords[i].Quality);
            }

            Assert.Equal(138, filled);
        }
    }

    /// <summary>Explore's Saved games lists the demo's six slots, from the build folder down.</summary>
    [Fact]
    public void TheDemosSixSlotsAreListed()
    {
        Assert.Equal(Enumerable.Range(0, 6).Select(slot => Path.Combine(Slot($"SAVE{slot}"), "SAVETREE.DAT")),
            ClassicTesSaveFields.EnumeratePaths(BethesdaGame.Daggerfall, Root()));
    }

    private static ClassicSaveDetails Read(string slot)
    {
        var details = ClassicSaveDetails.TryRead(Slot(slot));
        Assert.NotNull(details);
        return details;
    }

    private static string Slot(string slot) =>
        Path.Combine([Root(), "Dag", "DAGDEMO", .. slot.Split('/')]);

    private static string Root()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.SampleDirectory(Path.Combine("Builds", Build));
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage(Build));
        return Path.GetFullPath(root);
    }

    private static string Join(ClassicSaveDetails details, params string[] names) =>
        string.Join(", ", names.Select(name => One(details, "Character", name)));

    private static string One(ClassicSaveDetails details, string section, string name) =>
        Assert.Single(Values(details, section, name));

    private static string[] Values(ClassicSaveDetails details, string section, string name) =>
        [.. details.Fields.Where(field => field.Section == section && field.Name == name).Select(field => field.Value)];
}
