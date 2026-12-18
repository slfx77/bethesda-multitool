using System.Buffers.Binary;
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
///     <para>
///         The objects (<c>SMOB</c>) are the output of a second oracle (RG-SAVE-OBJECTS/oracle, December 17, 2026:
///         its own section, record and MPOB walk). Control: 26 of the 29 objects start where exactly one placement of
///         MAPS\start.rgm stands, where the triples one word before or after the start match none.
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
        "Location|Player|x 32705.98, y -274, z 33646.02, facing 180\u00B0",
        "Inventory|SABRE|1", "Inventory|GOLD|53", "Inventory|HEALTH POTION|6", "Inventory|LETTER|1",
        "Inventory|Selected item|SABRE", "Global flags|timeofday|1", "Global flags|ob_telv|1",
        "Global flags|ob_telh|12", "Global flags|at_shoals|1", "Global flags|rock_1_down|1",
        "Global flags|rock_2_down|1",
        "Objects|SVANDAR (MPOB row 6)|x 30383.89, y -252, z 32351.71, facing 292.5\u00B0",
        "Objects|SPIRATE3 (MPOB row 3)|x 30239.88, y -260, z 32404.71, facing 292.5\u00B0",
        "Objects|SPIRATE4 (MPOB row 4)|x 30203.89, y -259, z 32341.73, facing 292.5\u00B0",
        "Objects|VANDBOAT (MPOB row 7)|x 30496, y -2, z 32096, facing 45\u00B0",
        "Objects|SPIRATE5 (MPOB row 5)|x 30345.89, y -250, z 32240.72, facing 292.5\u00B0",
        "Objects|SHARK (MPOB row 10)|x 34594, y -2, z 32251, facing 0\u00B0",
        "Objects|SHARK (MPOB row 9)|x 32449.37, y -2, z 32832.53, facing 45\u00B0",
        "Objects|SHARK (MPOB row 14)|x 32372.53, y -2, z 32971.37, facing 225\u00B0",
        "Objects|SCENEST (MPOB row 15)|x 32335, y -416, z 33211, facing 0\u00B0",
        "Objects|BOAT1 (MPOB row 16)|x 33123, y 384, z 33255, facing 0\u00B0",
        "Objects|SBOAT (MPOB row 20)|x 32864, y -2, z 33488, facing 225\u00B0",
        "Objects|SPIRATE2 (MPOB row 19)|x 32830.82, y -278, z 33368.34, facing 24.08\u00B0",
        "Objects|SPIRATE1 (MPOB row 18)|x 33049.83, y -278, z 33558.33, facing 80.51\u00B0",
        "Objects|SHARK (MPOB row 25)|x 35001, y -2, z 34832, facing 0\u00B0",
        "Objects|SHARK (MPOB row 27)|x 30128, y -2, z 35295, facing 0\u00B0",
        "Objects|SHARK (MPOB row 29)|x 33657, y -2, z 35792, facing 0\u00B0",
        "Objects|SHARK (MPOB row 28)|x 30967, y -2, z 36187, facing 0\u00B0",
        "Objects|SHARK (MPOB row 8)|x 31531, y -2, z 32585, facing 0\u00B0",
        "Objects|SHARK (MPOB row 30)|x 31809, y -2, z 37143, facing 0\u00B0",
        "Objects|SHARK (MPOB row 0)|x 32619, y -2, z 31497, facing 0\u00B0",
        "Objects|SHARK (MPOB row 11)|x 36034, y -2, z 32897, facing 0\u00B0",
        "Objects|SHARK (MPOB row 12)|x 30715, y -2, z 33401, facing 0\u00B0",
        "Objects|SHARK (MPOB row 26)|x 36372.46, y -2, z 34413.37, facing 357.19\u00B0",
        "Objects|SHARK (MPOB row 2)|x 33920, y -2, z 31813, facing 0\u00B0",
        "Objects|SHARK (MPOB row 22)|x 29813, y -2, z 34337, facing 0\u00B0",
        "Objects|Object 2|x 32868.73, y -432.59, z 33820.13, facing 0\u00B0",
        "Objects|GREMLIN|x 32706, y -274, z 33646, facing 180\u00B0",
        "Objects|SBRENNAN (MPOB row 17)|x 33054.98, y -288, z 33201.01, facing 45\u00B0",
        "Map state|Camera view|Combat (camera 3)", "Map state|Camera target|CYRUS",
        "Map state|Shell scripts|COMMON", "Map state|Map grids|37", "Map state|Code objects|5"
    ];

    /// <summary>The second oracle's SHA-256 of its object lines (id;position;start;angles;start angles).</summary>
    private const string OracleObjects = "03d8d5fd8f86f84c4a02c4589002a280463ed99700c03c44ef9f7c06d67669de";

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
    public void Objects_ReadAsTheOracleAndStartWhereTheMapPlacesThem(string slot, string name)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = DataRoot();
        var path = Path.Combine(root, "SAVEGAME", "SAVEGAME." + slot, RedguardSaveGame.FileName);
        var bytes = File.ReadAllBytes(path);

        var save = RedguardSaveGame.Parse(bytes, path);

        Assert.Equal(name, save.Name);
        var objects = save.Objects;
        Assert.NotNull(objects);
        Assert.Equal(29, objects.Count);
        static string Triple(RedguardRgmVector v) => FormattableString.Invariant($"{v.X},{v.Y},{v.Z}");
        var lines = string.Join('\n', objects.Select(o =>
            FormattableString.Invariant(
                $"{o.Id};{Triple(o.Position)};{Triple(o.Start)};{Triple(o.Angles)};{Triple(o.StartAngles)}")));
        Assert.Equal(OracleObjects, Convert.ToHexStringLower(SHA256.HashData(Encoding.ASCII.GetBytes(lines))));
        var player = Assert.Single(objects, o => o.Id == RedguardSaveObject.PlayerId);
        Assert.Equal(new RedguardRgmVector(8372731, -70144, 8613380), player.Position);
        Assert.Equal(new RedguardRgmVector(0, 1024, 0), player.Angles);

        // Each map object starts where one MPOB placement stands, with its rotation; one word either side, none.
        var map = RedguardRgmFile.Parse(File.ReadAllBytes(Path.Combine(root, "MAPS", "start.rgm")), "start.rgm");
        var placed = objects.Where(o => map.Placements.Count(p => p.Position == o.Start) == 1).ToList();
        Assert.Equal(26, placed.Count);
        Assert.All(placed, o => Assert.Equal(map.Placements.Single(p => p.Position == o.Start).Rotation,
            o.StartAngles, (rotation, angles) =>
                (rotation.X & 0x7FF, rotation.Y & 0x7FF, rotation.Z & 0x7FF) == (angles.X, angles.Y, angles.Z)));
        var positions = map.Placements.Select(static p => p.Position).ToHashSet();
        var section = save.Sections.Single(static s => s.Tag == "SMOB");
        var offWord = 0;
        for (var offset = section.Offset; offset < section.Offset + section.Length;)
        {
            var body = offset + 13;
            offWord += new[] { 0xBE - 4, 0xBE + 4 }.Count(at => positions.Contains(new RedguardRgmVector(
                BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(body + at)),
                BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(body + at + 4)),
                BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(body + at + 8)))));
            offset += 4 + BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(offset));
        }

        Assert.Equal(0, offWord);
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

    internal static string DataRoot()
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
