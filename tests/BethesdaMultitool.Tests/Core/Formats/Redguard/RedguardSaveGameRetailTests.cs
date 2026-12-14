using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Formats.SaveGame;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Redguard;

/// <summary>
///     The two saves the staged Steam build holds (<c>SAVEGAME.001</c> "Redguard AutoSave" and <c>SAVEGAME.002</c>
///     "INTRO", 442,695 bytes each), read through the app and checked against values read outside it. The section
///     list, header, flags, items and names are the output of an independent Python oracle (rg_save_oracle.py,
///     December 14, 2026: its own section walk, its own SOUP386.DEF, ITEM.INI, WORLD.INI and ENGLISH.RTX readers);
///     this class also re-reads SOUP386.DEF's <c>[flags]</c> lines and ITEM.INI's <c>[items]</c> with its own parsers.
///     <para>
///         Controls: the 369 flag type bytes equal the DEF's type words line for line, where a reader one flag off
///         matches 311 of them; the 86 item records' <c>total</c> and <c>player_max</c> equal ITEM.INI's index for
///         index, where a reader one item off matches 68.
///     </para>
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class RedguardSaveGameRetailTests
{
    private const string SteamBuild = @"Builds\The Elder Scrolls Adventures - Redguard (2026-8-31, Steam - Final)";

    /// <summary>The oracle's sections (tag:length@payload offset), the same in both saves.</summary>
    private const string OracleSections =
        "SVGM:272@8 THMB:49152@288 SCRN:307200@49448 SVGF:1849@356656 SMGR:32924@358513 SMOB:35040@391445 " +
        "SMRP:0@426493 SMCO:1040@426501 SMSH:198@427549 SVCM:1016@427755 SMFM:7168@428779 SVRG:1528@435955 " +
        "SVGV:1542@437491 SVG2:1666@439041 SVIT:1896@440715 SVCB:32@442619 SVMV:15@442659 SVMD:9@442682";

    /// <summary>The oracle's SHA-256 of the 369 flag type bytes, the same in both saves.</summary>
    private const string OracleFlagTypes = "ef076242a3bca9e596d64b2263be5db9cc59124e588f083694679de8dd65fd98";

    private static readonly string[] TypeWords = ["bool", "flipflop", "counter", "number"];

    /// <summary>The oracle's non-zero flags (index, value): each its SOUP386.DEF start value.</summary>
    private static readonly (int Index, int Value)[] OracleSetFlags =
        [(0, 1), (194, 1), (195, 12), (231, 1), (352, 1), (353, 1)];

    /// <summary>The oracle's held items (index, count): SABRE, GOLD, HEALTH POTION, LETTER.</summary>
    private static readonly (int Index, int Count)[] OracleHeld = [(1, 1), (2, 53), (4, 6), (18, 1)];

    private static readonly string[] OracleFieldsAfterName =
    [
        "Save|Game version|1.31", "Save|Map version|1.0", "Location|World|0", @"Location|Map|MAPS\start.rgm",
        "Inventory|SABRE|1", "Inventory|GOLD|53", "Inventory|HEALTH POTION|6", "Inventory|LETTER|1",
        "Inventory|Selected item|SABRE", "Global flags|timeofday|1", "Global flags|ob_telv|1",
        "Global flags|ob_telh|12", "Global flags|at_shoals|1", "Global flags|rock_1_down|1",
        "Global flags|rock_2_down|1"
    ];

    private static readonly string[] SlotsFromTheWrapper =
        ["Redguard/SAVEGAME/SAVEGAME.001/SAVEGAME.SAV", "Redguard/SAVEGAME/SAVEGAME.002/SAVEGAME.SAV"];

    private static readonly string[] SlotsFromTheDataRoot =
        ["SAVEGAME/SAVEGAME.001/SAVEGAME.SAV", "SAVEGAME/SAVEGAME.002/SAVEGAME.SAV"];

    /// <summary>Slot, save name and the file's SHA-256 as the oracle read it.</summary>
    public static TheoryData<string, string, string> Saves => new()
    {
        { "001", "Redguard AutoSave", "ad4fe6a74981cb9b7722627f52e63c944a8f83d3eca9c1680a698b4325b8fc05" },
        { "002", "INTRO", "0f8fbe54f6a7d1552f1acf2afe433e925b1607a7f136a17d03cd3dadd9c316b3" }
    };

    /// <summary>Slot and save name.</summary>
    public static TheoryData<string, string> Slots => new()
    {
        { "001", "Redguard AutoSave" },
        { "002", "INTRO" }
    };

    [Theory]
    [MemberData(nameof(Saves))]
    public void Save_ReadsAsTheOracleAndTheInstallsOwnFilesSay(string slot, string name, string sha256)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = DataRoot();
        var path = Path.Combine(root, "SAVEGAME", "SAVEGAME." + slot, RedguardSaveGame.FileName);
        var bytes = File.ReadAllBytes(path);
        Assert.Equal(sha256, Convert.ToHexStringLower(SHA256.HashData(bytes))); // the file the oracle read

        var save = RedguardSaveGame.Parse(bytes, path);

        Assert.Equal(OracleSections, string.Join(' ',
            save.Sections.Select(s => FormattableString.Invariant($"{s.Tag}:{s.Length}@{s.Offset}"))));
        Assert.Equal("1.31", save.Version);
        Assert.Equal(1, save.MapVersionMajor);
        Assert.Equal(0, save.MapVersionMinor);
        Assert.Equal(name, save.Name);
        Assert.Equal(0, save.World);
        Assert.Equal(382, save.MapLocals);

        // Flag i is the i-th [flags] line, typed by its first word and starting at its third.
        var definitions = FlagDefinitions(root);
        Assert.Equal(369, definitions.Count);
        Assert.Equal(OracleFlagTypes, Convert.ToHexStringLower(SHA256.HashData(save.FlagTypes.ToArray())));
        Assert.Equal(definitions.Select(d => d.Type), save.FlagTypes);
        Assert.Equal(311, Enumerable.Range(0, 368).Count(i => save.FlagTypes[i] == definitions[i + 1].Type));
        Assert.Equal(definitions.Select(d => d.Start), save.FlagValues);
        Assert.Equal(OracleSetFlags,
            Enumerable.Range(0, save.FlagValues.Count).Where(i => save.FlagValues[i] != 0)
                .Select(i => (i, save.FlagValues[i])));

        // Record k is ITEM.INI item k; the save stops one short of the highest index, 86.
        var items = save.Items;
        Assert.NotNull(items);
        Assert.Equal(86, items.Count);
        var ini = ItemValues(root);
        Assert.Equal(87, ini.Count);
        Assert.All(items, item =>
            Assert.Equal(ini[item.Index], (item.Hidden, item.Total, item.PlayerMaximum)));
        Assert.Equal(68, items.Count(item =>
            (item.Total, item.PlayerMaximum) == (ini[item.Index + 1].Total, ini[item.Index + 1].PlayerMaximum)));
        Assert.Equal(OracleHeld,
            items.Where(item => item.PlayerTotal != 0).Select(item => (item.Index, item.PlayerTotal)));
        Assert.Equal(1, save.SelectedItem);
    }

    [Theory]
    [MemberData(nameof(Slots))]
    public void Fields_NameEveryRowFromTheInstall(string slot, string name)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = Path.Combine(DataRoot(), "SAVEGAME", "SAVEGAME." + slot, RedguardSaveGame.FileName);

        var details = ClassicSaveDetails.TryRead(path);

        Assert.NotNull(details);
        Assert.Equal(BethesdaGame.Redguard, details.Game);
        Assert.Equal(OracleFieldsAfterName.Prepend("Save|Name|" + name),
            details.Fields.Select(f => $"{f.Section}|{f.Name}|{f.Value}"));
    }

    [Fact]
    public void Slots_ListBothSavesFromTheSteamFolderAndTheDataRoot()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = DataRoot();
        var wrapper = Path.GetDirectoryName(root)!;

        Assert.Equal(SlotsFromTheWrapper,
            ClassicSaveSlotRecord.Find(BethesdaGame.Redguard, wrapper).Select(slot => slot.FullName));
        var fromRoot = ClassicSaveSlotRecord.Find(BethesdaGame.Redguard, root);
        Assert.Equal(SlotsFromTheDataRoot, fromRoot.Select(slot => slot.FullName));
        Assert.All(fromRoot, slot => Assert.NotNull(slot.ReadRows(key => key)));
        Assert.Empty(ClassicSaveSlotRecord.Find(BethesdaGame.Daggerfall, wrapper));
    }

    private static string DataRoot()
    {
        var root = RealAssetPaths.SampleDirectory(Path.Combine(SteamBuild, "Redguard")) ??
                   RealAssetPaths.Classics.Redguard();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("the Steam Redguard install"));
        return root;
    }

    /// <summary>SOUP386.DEF's [flags] lines as RG.EXE's flags.c reads them: type word, name, start value.</summary>
    private static List<(byte Type, int Start)> FlagDefinitions(string root)
    {
        var flags = new List<(byte Type, int Start)>();
        var inFlags = false;
        foreach (var raw in File.ReadLines(Path.Combine(root, "soup386", "SOUP386.DEF"), Encoding.Latin1))
        {
            var line = raw.Split(';')[0].Trim();
            if (line.StartsWith('['))
            {
                if (inFlags)
                {
                    break;
                }

                inFlags = line.Equals("[flags]", StringComparison.OrdinalIgnoreCase);
                continue;
            }

            if (!inFlags || line.Length == 0)
            {
                continue;
            }

            var words = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            var type = words.Length >= 3 ? Array.IndexOf(TypeWords, words[0].ToLowerInvariant()) : -1;
            if (type < 0)
            {
                break;
            }

            var start = words[2].ToLowerInvariant() switch
            {
                "true" => 1,
                "false" => 0,
                var number => int.Parse(number, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture)
            };
            flags.Add(((byte)type, start));
        }

        return flags;
    }

    /// <summary>ITEM.INI's [items] <c>hide[x]</c>, <c>total[x]</c> and <c>player_max[x]</c> per index.</summary>
    private static Dictionary<int, (byte Hidden, int Total, int PlayerMaximum)> ItemValues(string root)
    {
        var values = new Dictionary<int, Dictionary<string, int>>();
        var inItems = false;
        foreach (var raw in File.ReadLines(Path.Combine(root, "ITEM.INI"), Encoding.Latin1))
        {
            var line = raw.Split(';')[0].Trim();
            if (line.StartsWith('['))
            {
                inItems = line.Equals("[items]", StringComparison.OrdinalIgnoreCase);
                continue;
            }

            var open = line.IndexOf('[', StringComparison.Ordinal);
            var close = line.IndexOf(']', StringComparison.Ordinal);
            var equals = line.IndexOf('=', StringComparison.Ordinal);
            if (!inItems || open <= 0 || close < open || equals < close)
            {
                continue;
            }

            var key = line[..open].Trim().ToLowerInvariant();
            var index = int.Parse(line[(open + 1)..close], NumberStyles.None, CultureInfo.InvariantCulture);
            if (key is "hide" or "total" or "player_max")
            {
                if (!values.TryGetValue(index, out var item))
                {
                    values[index] = item = new Dictionary<string, int>(StringComparer.Ordinal);
                }

                item[key] = int.Parse(line[(equals + 1)..].Trim(), NumberStyles.AllowLeadingSign,
                    CultureInfo.InvariantCulture);
            }
        }

        return values.ToDictionary(entry => entry.Key,
            entry => ((byte)entry.Value["hide"], entry.Value["total"], entry.Value["player_max"]));
    }
}
