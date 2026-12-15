using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.SaveGame;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.SaveGame;

/// <summary>
///     The player's side of real Daggerfall saves. The corpus save's rows were read outside the app, by a Python
///     reader of SAVETREE.DAT, and its item texts worked out from FALL.EXE's rules.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class DaggerfallSaveCharacterFieldsRetailTests
{
    [Fact]
    public void CorpusSave_ListsThePlayersSideAndNobodyElses()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        const string build = "The Elder Scrolls II - Daggerfall (2026-8-31, Steam - Final)";
        var root = RealAssetPaths.SampleDirectory(Path.Combine("Builds", build));
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage(build));
        var details = ClassicSaveDetails.TryRead(
            Assert.Single(ClassicTesSaveFields.EnumeratePaths(BethesdaGame.Daggerfall, root)));
        Assert.NotNull(details);

        Assert.Equal(["117 / 121"], Values(details, "Character", "Fatigue"));
        Assert.Equal(["27 / 27"], Values(details, "Character", "Spell points"));
        Assert.Equal(["Male"], Values(details, "Character", "Sex"));
        Assert.Equal(["none"], Values(details, "Character", "Guilds"));
        Assert.Equal(["Daggerfall"], Values(details, "Location", "Region"));
        Assert.Equal(["65", "55", "55", "65", "56", "50", "60", "50"], Values(details, "Attributes"));
        Assert.Equal(["Hand-to-Hand=33%", "Critical Strike=31%", "Dodging=30%"], Rows(details, "Primary skills"));
        Assert.Equal(["Swimming=20%", "Medical=25%", "Blunt Weapon=21%"], Rows(details, "Major skills"));
        Assert.Equal(["Axe=22%", "Long Blade=15%", "Archery=15%", "Short Blade=15%", "Jumping=16%", "Climbing=16%"],
            Rows(details, "Minor skills"));
        Assert.Equal(23, Rows(details, "Miscellaneous skills").Length);
        Assert.Equal(["10", "0", "0", "0", "0"], Values(details, "Reputation"));
        Assert.Equal(["none", "none", "none"], Values(details, "Status effects"));
        Assert.Equal(["Upper body clothing=Challenger straps", "Lower body clothing=Casual pants"],
            Rows(details, "Equipment"));
        Assert.Equal(
        [
            "Iron War axe=New, 7.50 kg", "Steel Staff=New, 2.50 kg", "Silver Staff=New, 2 kg",
            "Arrow=quantity 12, 3 kg", "Elven Flail=New, 7 kg"
        ], Rows(details, "Inventory: weapons and armor"));
        Assert.Equal(["Spellbook=New, 50 gold, 0.75 kg"], Rows(details, "Inventory: magic items"));
        Assert.Equal(
        [
            "Casual pants=New, 5 gold, 0.50 kg, equipped", "Challenger straps=New, 4 gold, 0.50 kg, equipped",
            "Short shirt=New, 5 gold, 0.50 kg"
        ], Rows(details, "Inventory: clothing and miscellaneous"));
        Assert.Equal(["1=_BRISIEN"], Rows(details, "Quests"));

        // The tree holds 15 items and 6 spells: the rest are a corpse's, a quest's or of a missing parent.
        var records = Records(details.SourcePath);
        Assert.Equal((15, 6), (records.Count(record => record.Type == 2), records.Count(record => record.Type == 9)));
        Assert.Equal(["Known spells=none"], Rows(details, "Spells"));
        Assert.Equal(9, details.Fields.Count(IsBelonging));
    }

    [Fact]
    public void InstalledSaves_ListEveryItemAndSpellUnderTheCharacter()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        const string folder = "The Elder Scrolls Daggerfall";
        var root = RealAssetPaths.SteamGameDirectory(folder, string.Empty);
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage(folder));
        var paths = ClassicTesSaveFields.EnumeratePaths(BethesdaGame.Daggerfall, root).ToArray();
        Assert.SkipWhen(paths.Length == 0, "The installed Daggerfall has no saves.");
        foreach (var path in paths)
        {
            var details = ClassicSaveDetails.TryRead(path);
            Assert.NotNull(details);
            var records = Records(path);
            var player = records.First(record => record.Type == 3).Id;
            var containers = records.Where(record => record.Type == 0x34 && record.Parent == player)
                .Select(record => record.Id).ToHashSet();
            var items = records.Where(record => record.Type == 2 && containers.Contains(record.Parent)).ToArray();
            var spellbooks = items.Where(item => Word(item.Data, 32) == 27 && Word(item.Data, 34) == 0)
                .Select(item => item.Id).ToHashSet();
            var spells = records.Where(record => record.Type == 9 && spellbooks.Contains(record.Parent))
                .Select(record => Text(record.Data.AsSpan(47, 25))).ToArray();

            var belongings = details.Fields.Where(IsBelonging).ToArray();
            Assert.NotEmpty(items);
            Assert.Equal(items.Length, belongings.Length);
            Assert.All(items, item => Assert.Contains(belongings,
                field => field.Name.EndsWith(Text(item.Data.AsSpan(0, 32)), StringComparison.Ordinal)));
            Assert.Equal(spells.Length == 0 ? ["Known spells"] : spells,
                details.Fields.Where(field => field.Section == "Spells").Select(field => field.Name));
            Assert.DoesNotContain(details.Fields, field => field.Section == "Equipment" &&
                field.Value.EndsWith("not among the character's", StringComparison.Ordinal));
        }
    }

    private static bool IsBelonging(ClassicSaveField field) =>
        field.Section.StartsWith("Inventory: ", StringComparison.Ordinal) ||
        field.Section is "Wagon" or "House" or "Ship" or "Tavern rooms" or "Items left for repair";

    /// <summary>
    ///     A second reader of the tree: after the 19-byte header and the sized building block, records of a length
    ///     and a 71-byte root, until a length that is no record starts the trailer.
    /// </summary>
    private static List<(byte Type, uint Id, uint Parent, byte[] Data)> Records(string path)
    {
        var bytes = File.ReadAllBytes(path);
        var records = new List<(byte, uint, uint, byte[])>();
        var at = 23 + BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(19));
        while (at + 4 <= bytes.Length)
        {
            var length = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(at));
            at += 4;
            if (length == 0)
            {
                continue;
            }

            if (length < 71 || at + length > bytes.Length)
            {
                break;
            }

            var record = bytes.AsSpan(at, length);
            records.Add((record[0], BinaryPrimitives.ReadUInt32LittleEndian(record[31..]),
                BinaryPrimitives.ReadUInt32LittleEndian(record[39..]), record[71..].ToArray()));
            at += length;
        }

        return records;
    }

    private static ushort Word(byte[] data, int offset) =>
        BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(offset));

    private static string Text(ReadOnlySpan<byte> field)
    {
        var end = field.IndexOf((byte)0);
        return Encoding.ASCII.GetString(end < 0 ? field : field[..end]);
    }

    private static string[] Rows(ClassicSaveDetails details, string section) =>
        [.. details.Fields.Where(field => field.Section == section).Select(field => $"{field.Name}={field.Value}")];

    private static string[] Values(ClassicSaveDetails details, string section, string? name = null) =>
        [.. details.Fields.Where(field => field.Section == section && (name is null || field.Name == name))
            .Select(field => field.Value)];
}
