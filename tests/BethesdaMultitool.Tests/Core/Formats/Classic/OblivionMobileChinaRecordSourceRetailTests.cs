using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.FileFormat;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of <see cref="OblivionMobileRecordSource" /> on the two China J2ME builds of
///     Oblivion mobile, each from its JAR and from the folder it was unpacked into, through the analyzer the CLI and
///     Explore use. The builds are fixed files, so every count is exact.
///     <para>
///         Every number was Measured on 2026-11-11 by an independent Python mirror of the readers
///         (<c>TestOutput/mobile-20261111/OBL-CHINA/design/measure/</c>) and recomputed by the design review's own script;
///         both reproduce every English pin they can be checked against. China 2007-9-20 is the English data set (its 32
///         scripts and 17 maps byte-identical) with Chinese <c>lang_N.dat</c> tables and re-cut sheets: 1,261 records, 20
///         of them actor templates, 550 definition block records and 75 conversation records. China 2007-9-10 is a larger
///         data set with one <c>lang.dat</c> looked up by record position: 1,307 records, 23 of them actor templates, 551
///         definition block records and 78 conversation records (block identities Measured:
///         TestOutput/mobile-20261111/OM-BLOCKS/measure/measure-out.txt lines 91 and 179; conversations Measured:
///         TestOutput/mobile-20261111/OM-DIALOGUE/measure/measure-out-3.txt lines 210 and 287).
///     </para>
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class OblivionMobileChinaRecordSourceRetailTests
{
    /// <summary>The China 2007-9-10 levels: stem, W, H, layers, blocked cells, distinct ids, placed tiles, atlas.</summary>
    private static readonly (string Stem, int Width, int Height, int Layers, int Blocked, int Ids, int Placed, string
        Atlas)[] China0910Levels =
        [
            ("end_1", 46, 33, 5, 58, 7, 407, "l13_clrl.cml"),
            ("l01_1", 44, 59, 5, 420, 26, 2435, "l01_1.cml"),
            ("l01_r", 1, 1, 2, 0, 1, 1, "l01_1.cml"),
            ("l02_1", 33, 27, 5, 210, 18, 612, "l02_l2.cml"),
            ("l03_1", 51, 53, 5, 375, 31, 2174, "l03_l3.cml"),
            ("l04_1", 40, 39, 5, 280, 23, 1629, "l01_1.cml"),
            ("l05_1", 35, 35, 5, 414, 17, 1290, "l05_l5.cml"),
            ("l06_1", 52, 53, 5, 350, 29, 2180, "l03_l3.cml"),
            ("l06_a", 1, 1, 2, 0, 1, 1, "l11_l11.cml"),
            ("l06_b", 1, 1, 2, 0, 1, 1, "l02_l2.cml"),
            ("l07_1", 48, 34, 5, 399, 17, 1216, "l05_l5.cml"),
            ("l08_1", 53, 50, 4, 1040, 12, 2077, "l08_l8.cml"),
            ("l09_1", 57, 52, 5, 986, 26, 3132, "l09_l9.cml"),
            ("l10_1", 42, 32, 4, 318, 17, 712, "l02_l2.cml"),
            ("l11_1", 46, 40, 5, 705, 24, 2397, "l11_l11.cml"),
            ("l12_1", 43, 52, 5, 868, 17, 2374, "l12_l12.cml"),
            ("l13_clrl", 17, 22, 4, 61, 6, 402, "l13_clrl.cml"),
            ("l14_1", 15, 15, 3, 55, 6, 202, "l14_l14.cml")
        ];

    /// <summary>The China 2007-9-10 atlases that define one id twice, and that id (the first definition is kept).</summary>
    private static readonly Dictionary<string, string> China0910RepeatedIds = new(StringComparer.Ordinal)
    {
        ["l03_l3"] = "63",
        ["l11_l11"] = "111",
        ["l13_clrl"] = "89",
        ["l14_l14"] = "22"
    };

    public static TheoryData<string, bool, int, int, int, int, int, int, int> Builds()
    {
        // (date, from the unpacked folder, maps, atlases, scripts, text records, actor templates, definition block records,
        // conversation records)
        return new TheoryData<string, bool, int, int, int, int, int, int, int>
        {
            { "2007-9-20", false, 17, 21, 32, 546, 20, 550, 75 },
            { "2007-9-20", true, 17, 21, 32, 546, 20, 550, 75 },
            { "2007-9-10", false, 18, 31, 32, 574, 23, 551, 78 },
            { "2007-9-10", true, 18, 31, 32, 574, 23, 551, 78 }
        };
    }

    /// <summary>
    ///     The owner's own route: each build is detected from its JAR and from its folder, the file type detector calls it
    ///     classic game data, and the analyzer synthesizes the measured census, every FormID unique and inside 0x4C..0x4E.
    ///     Before this package the JARs were "Unrecognized file format" and the folders "File not found".
    /// </summary>
    [Theory]
    [MemberData(nameof(Builds))]
    public async Task EachBuild_IsDetectedFromItsJarAndItsFolder_AndSynthesizesItsCensus(
        string date, bool folder, int maps, int atlases, int scripts, int text, int templates, int blocks,
        int conversations)
    {
        var path = Resolve(date, folder);

        var profile = folder ? ClassicGameLocator.DetectFromDirectory(path) : ClassicGameLocator.DetectFromArchive(path);
        Assert.Equal(BethesdaGame.OblivionMobile, profile?.Game);
        Assert.Equal(AnalysisFileType.ClassicGameData, FileTypeDetector.Detect(path));

        using var result = await ClassicGameAnalyzer.LoadAsync(path, TestContext.Current.CancellationToken);
        var records = result.Records;

        Assert.Equal(BethesdaGame.OblivionMobile, records.Game);
        Assert.Equal(maps, Count(records, OblivionMobileRecordSource.TileMapRecordType));
        Assert.Equal(atlases, Count(records, OblivionMobileRecordSource.AtlasRecordType));
        Assert.Equal(scripts, Count(records, OblivionMobileRecordSource.ScriptRecordType));
        Assert.Equal(text, Count(records, OblivionMobileRecordSource.TextRecordType));
        Assert.Equal(templates, Count(records, OblivionMobileRecordSource.ActorTemplateRecordType));
        Assert.Equal(blocks, records.GenericRecords.Count(static record =>
            OblivionMobileRecordSource.BlockRecordTypes.Contains(record.RecordType)));
        Assert.Equal(conversations, Count(records, OblivionMobileRecordSource.ConversationRecordType));
        Assert.Equal(maps + atlases + scripts + text + templates + blocks + conversations, records.GenericRecords.Count);
        Assert.Equal(date == "2007-9-20" ? 1261 : 1307, records.GenericRecords.Count);
        Assert.Equal(records.GenericRecords.Count, records.GenericRecords.Select(r => r.FormId).Distinct().Count());
        Assert.All(records.GenericRecords, r => Assert.InRange(
            ClassicFormIdScheme.DomainOf(r.FormId),
            OblivionMobileRecordSource.FirstDomain,
            OblivionMobileRecordSource.LastDomain));
    }

    /// <summary>A JAR and the folder it was unpacked into hold the same files, so they give the same records.</summary>
    [Theory]
    [InlineData("2007-9-20")]
    [InlineData("2007-9-10")]
    public void TheJarAndItsFolder_GiveTheSameRecords(string date)
    {
        var fromJar = Populate(date, false);
        var fromFolder = Populate(date, true);

        Assert.Equal(
            fromJar.GenericRecords.Select(r => (r.FormId, r.RecordType, r.EditorId)),
            fromFolder.GenericRecords.Select(r => (r.FormId, r.RecordType, r.EditorId)));
    }

    /// <summary>
    ///     China 2007-9-20 text: 546 records over 13 <c>lang_N.dat</c> tables keyed by their stored ids, as the English
    ///     text tables are. Nine overlay records share an id with <c>lang_0.dat</c>; seven carry the same text, and two
    ///     (<c>lang_8.dat</c> id 366, <c>lang_10.dat</c> id 365) do not and are never shown by the game, whose getter answers
    ///     from the base table first: <c>l08_8.scr</c> (overlay 8 in force) shows table 0's id 366 and <c>l10_10.scr</c>
    ///     (overlay 10 in force) table 0's id 365. Every script's text resolves.
    /// </summary>
    [Fact]
    public void China0920_TextRecords_AreKeyedByStoredId_AndEveryScriptResolves()
    {
        var records = Populate("2007-9-20", false);
        var text = OfType(records, OblivionMobileRecordSource.TextRecordType);

        Assert.Equal(546, text.Count);
        Assert.Equal(13, text.Select(r => Field<int>(r, "Overlay")).Distinct().Count());
        Assert.Equal(305, text.Count(r => Field<int>(r, "Overlay") == 0));
        Assert.Equal(7, text.Count(r => Field<bool>(r, "DuplicatesBaseTable")));
        Assert.All(text, r => Assert.False(r.Fields.ContainsKey("StoredId")));

        var byEditorId = text.ToDictionary(r => r.EditorId!, StringComparer.Ordinal);
        var first = byEditorId["Lang0_1"];
        Assert.Equal("lang_0.dat", Field<string>(first, "File"));
        Assert.Equal("\u8BED\u8A00", Field<string>(first, "Text"));
        Assert.Equal(6, Field<int>(first, "Offset"));
        var last = byEditorId["Lang0_574"];
        Assert.Equal(113, Field<int>(last, "Length"));
        Assert.Equal(5049, Field<int>(last, "Offset"));

        foreach (var (overlay, id) in new[] { (8, 366), (10, 365) })
        {
            var shadowed = byEditorId[$"Lang{overlay}_{id}"];
            Assert.Equal($"lang_{overlay}.dat", Field<string>(shadowed, "File"));
            Assert.False(Field<bool>(shadowed, "DuplicatesBaseTable"));
            Assert.NotEqual(Field<string>(byEditorId[$"Lang0_{id}"], "Text"), Field<string>(shadowed, "Text"));
        }

        var scripts = OfType(records, OblivionMobileRecordSource.ScriptRecordType);
        Assert.All(scripts, r => Assert.Equal(0, Field<int>(r, "UnresolvedLangIds")));
        Assert.Equal(331, ResolvedTextKeys(scripts).Count);
        Assert.Equal(31, scripts.Count(r => Field<string>(r, "OverlayInForce") != "(none)"));

        // The two script fields whose text depends on the lookup order: each script runs with the
        // overlay that holds the other text, and shows table 0's. Asking the overlay first fails both.
        var byName = scripts.ToDictionary(r => r.EditorId!, StringComparer.Ordinal);
        var l08 = byName["l08_8"];
        Assert.Equal("8", Field<string>(l08, "OverlayInForce"));
        Assert.Equal("\u4F60\u83B7\u5F97\u4E86\u8BE5\u7269\u54C1", Field<string>(l08, "Lang366"));
        var l10 = byName["l10_10"];
        Assert.Equal("10", Field<string>(l10, "OverlayInForce"));
        Assert.Equal("\u6536\u8D77\u7269\u54C1", Field<string>(l10, "Lang365"));
    }

    /// <summary>
    ///     China 2007-9-20 levels and atlases: the English maps, so the English level totals; the re-cut sheets move only
    ///     the mirrored and overhanging frame counts (English 99 and 5). No atlas repeats an id or carries a pair.
    /// </summary>
    [Fact]
    public void China0920_LevelAndAtlasRecords_MatchTheMeasuredCensus()
    {
        var records = Populate("2007-9-20", false);
        var maps = OfType(records, OblivionMobileRecordSource.TileMapRecordType);
        var atlases = OfType(records, OblivionMobileRecordSource.AtlasRecordType);

        Assert.Equal(24_999, maps.Sum(r => Field<int>(r, "Cells")));
        Assert.Equal(22_828, maps.Sum(r => Field<int>(r, "PlacedTiles")));
        Assert.Equal(71, maps.Sum(r => Field<int>(r, "Layers")));
        var paired = maps.Where(r => r.Fields.ContainsKey("UnresolvedTileIds")).ToList();
        Assert.Equal(16, paired.Count);
        Assert.All(paired, r => Assert.Equal(0, Field<int>(r, "UnresolvedTileIds")));

        Assert.Equal(48, atlases.Sum(r => Field<int>(r, "Sheets")));
        Assert.Equal(513, atlases.Sum(r => Field<int>(r, "Sprites")));
        Assert.Equal(612, atlases.Sum(r => Field<int>(r, "Frames")));
        Assert.Equal(8, atlases.Sum(r => Field<int>(r, "WholeImageSheets")));
        Assert.Equal(100, atlases.Sum(r => Field<int>(r, "MirroredFrames")));
        Assert.Equal(3, atlases.Sum(r => Field<int>(r, "OutOfBoundsFrames")));
        var missing = Assert.Single(atlases, r => Field<string>(r, "MissingSheets") != "(none)");
        Assert.Equal("startup", missing.EditorId);
        Assert.Equal("/4.png", Field<string>(missing, "MissingSheets"));
        Assert.All(atlases, r => Assert.False(r.Fields.ContainsKey("RepeatedTileIds")));
        Assert.All(atlases, r => Assert.False(r.Fields.ContainsKey("PalettePairs")));
    }

    /// <summary>
    ///     China 2007-9-10 text: one <c>lang.dat</c> of 574 records whose engine answers an id by record position (1-based)
    ///     and keeps no overlay; the stored ids 0 to 573 are kept beside it. Every script's text resolves, and no script has
    ///     an overlay in force although 25 carry LOADLANG. Near miss: keyed by stored id, every text shifts by one id.
    /// </summary>
    [Fact]
    public void China0910_TextRecords_AreKeyedByPosition_WithNoOverlayInForce()
    {
        var records = Populate("2007-9-10", false);
        var text = OfType(records, OblivionMobileRecordSource.TextRecordType);

        Assert.Equal(574, text.Count);
        Assert.All(text, r => Assert.Equal("lang.dat", Field<string>(r, "File")));
        Assert.All(text, r => Assert.Equal(0, Field<int>(r, "Overlay")));
        Assert.Equal(Enumerable.Range(1, 574), text.Select(r => Field<int>(r, "Id")));
        Assert.All(text, r => Assert.Equal(Field<int>(r, "Id") - 1, Field<int>(r, "StoredId")));
        Assert.DoesNotContain(text, r => Field<bool>(r, "DuplicatesBaseTable"));

        var byEditorId = text.ToDictionary(r => r.EditorId!, StringComparer.Ordinal);
        Assert.Equal("\u8BED\u8A00", Field<string>(byEditorId["Lang0_1"], "Text"));
        Assert.Equal(6, Field<int>(byEditorId["Lang0_1"], "Offset"));
        Assert.Equal("\u65B0\u6E38\u620F", Field<string>(byEditorId["Lang0_2"], "Text"));
        Assert.Equal(109, Field<int>(byEditorId["Lang0_574"], "Length"));
        Assert.Equal(19_810, Field<int>(byEditorId["Lang0_574"], "Offset"));

        var scripts = OfType(records, OblivionMobileRecordSource.ScriptRecordType);
        Assert.All(scripts, r => Assert.Equal(0, Field<int>(r, "UnresolvedLangIds")));
        Assert.Equal(342, ResolvedTextKeys(scripts).Count);
        Assert.Equal(25, scripts.Count(r => Field<string>(r, "OverlayIndex") != "(none)"));
        Assert.All(scripts, r => Assert.Equal("(none)", Field<string>(r, "OverlayInForce")));
    }

    /// <summary>
    ///     China 2007-9-10 levels: 18 maps, each paired by the scripts with one atlas (l01_r with l01_1.cml through
    ///     l04_4r.scr, end_1 with l13_clrl.cml through end_16.scr), every tile id resolving.
    /// </summary>
    [Fact]
    public void China0910_LevelRecords_MatchTheMeasuredCensus()
    {
        var maps = OfType(Populate("2007-9-10", false), OblivionMobileRecordSource.TileMapRecordType)
            .ToDictionary(r => r.EditorId!, StringComparer.Ordinal);

        Assert.Equal(China0910Levels.Length, maps.Count);
        foreach (var (stem, width, height, layers, blocked, ids, placed, atlas) in China0910Levels)
        {
            var record = maps[stem];
            Assert.Equal(width, Field<int>(record, "Width"));
            Assert.Equal(height, Field<int>(record, "Height"));
            Assert.Equal(layers, Field<int>(record, "Layers"));
            Assert.Equal(blocked, Field<int>(record, "BlockedCells"));
            Assert.Equal(ids, Field<int>(record, "DistinctTileIds"));
            Assert.Equal(placed, Field<int>(record, "PlacedTiles"));
            Assert.Equal(atlas, Field<string>(record, "Atlas"));
            Assert.Equal(0, Field<int>(record, "UnresolvedTileIds"));
        }

        Assert.Equal(26_517, maps.Values.Sum(r => Field<int>(r, "Cells")));
        Assert.Equal(23_242, maps.Values.Sum(r => Field<int>(r, "PlacedTiles")));
        Assert.Equal(76, maps.Values.Sum(r => Field<int>(r, "Layers")));
        Assert.Equal("/gray.png", Field<string>(maps["end_1"], "PrimarySheet"));
    }

    /// <summary>
    ///     China 2007-9-10 atlases and scripts. Four atlases define one id twice and name it; fourteen carry palette pairs
    ///     (66 in all, 8 on each of the three level atlases with a recolored wall sheet), applied when a level is
    ///     drawn. Scripts: 397 labels, 574 definition blocks, 3,971 instructions, and the five dead bytes of l04_4b
    ///     alone.
    /// </summary>
    [Fact]
    public void China0910_AtlasAndScriptRecords_MatchTheMeasuredCensus()
    {
        var records = Populate("2007-9-10", false);
        var atlases = OfType(records, OblivionMobileRecordSource.AtlasRecordType);

        Assert.Equal(103, atlases.Sum(r => Field<int>(r, "Sheets")));
        Assert.Equal(745, atlases.Sum(r => Field<int>(r, "Sprites")));
        Assert.Equal(1_407, atlases.Sum(r => Field<int>(r, "Frames")));
        Assert.Equal(11, atlases.Sum(r => Field<int>(r, "WholeImageSheets")));
        Assert.Equal(462, atlases.Sum(r => Field<int>(r, "MirroredFrames")));
        Assert.Equal(1, atlases.Sum(r => Field<int>(r, "OutOfBoundsFrames")));
        Assert.Equal(752, atlases.Sum(r => Field<int>(r, "DistinctTileIds")));
        var missing = Assert.Single(atlases, r => Field<string>(r, "MissingSheets") != "(none)");
        Assert.Equal("startup", missing.EditorId);
        Assert.Equal("/4.png", Field<string>(missing, "MissingSheets"));

        var repeated = atlases.Where(r => r.Fields.ContainsKey("RepeatedTileIds"))
            .ToDictionary(r => r.EditorId!, r => Field<string>(r, "RepeatedTileIds"), StringComparer.Ordinal);
        Assert.Equal(China0910RepeatedIds.OrderBy(p => p.Key, StringComparer.Ordinal),
            repeated.OrderBy(p => p.Key, StringComparer.Ordinal));

        var paired = atlases.Where(r => r.Fields.ContainsKey("PalettePairs")).ToList();
        Assert.Equal(14, paired.Count);
        Assert.Equal(66, paired.Sum(r => Field<int>(r, "PalettePairs")));
        foreach (var stem in new[] { "l01_1", "l03_l3", "l14_l14" })
        {
            Assert.Equal(8, Field<int>(paired.Single(r => r.EditorId == stem), "PalettePairs"));
        }

        var scripts = OfType(records, OblivionMobileRecordSource.ScriptRecordType);
        Assert.Equal(397, scripts.Sum(r => Field<int>(r, "Labels")));
        Assert.Equal(574, scripts.Sum(r => Field<int>(r, "Blocks")));
        Assert.Equal(3_971, scripts.Sum(r => Field<int>(r, "Instructions")));
        var dead = Assert.Single(scripts, r => Field<int>(r, "DeadBytes") > 0);
        Assert.Equal("l04_4b", dead.EditorId);
        Assert.Equal(5, Field<int>(dead, "DeadBytes"));
    }

    private static string Resolve(string date, bool folder)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = folder
            ? RealAssetPaths.Travels.OblivionMobileChinaRoot(date)
            : RealAssetPaths.Travels.OblivionMobileChinaJar(date);
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage(
            $"the Oblivion mobile China {date} {(folder ? "Unpacked folder" : "JAR")}"));
        return path;
    }

    private static RecordCollection Populate(string date, bool folder)
    {
        var path = Resolve(date, folder);
        var records = new RecordCollection();
        if (folder)
        {
            using var install = new LooseFileSystem(path);
            OblivionMobileRecordSource.Populate(install, records);
        }
        else
        {
            using var install = new ArchiveFileSystem(path);
            OblivionMobileRecordSource.Populate(install, records);
        }

        return records;
    }

    private static int Count(RecordCollection records, string recordType)
    {
        return records.GenericRecords.Count(r => r.RecordType == recordType);
    }

    private static List<GenericEsmRecord> OfType(RecordCollection records, string recordType)
    {
        return [.. records.GenericRecords.Where(r => r.RecordType == recordType)];
    }

    private static T Field<T>(GenericEsmRecord record, string key)
    {
        Assert.True(record.Fields.ContainsKey(key), $"{record.EditorId}: no field '{key}'.");
        return Assert.IsType<T>(record.Fields[key]);
    }

    /// <summary>The distinct per-id resolved-text field names (<c>Lang43</c>), not the <c>LangIds</c> count.</summary>
    private static HashSet<string> ResolvedTextKeys(List<GenericEsmRecord> scripts)
    {
        return scripts
            .SelectMany(r => r.Fields.Keys)
            .Where(key => key.StartsWith("Lang", StringComparison.Ordinal)
                          && key.Length > 4
                          && key.Skip(4).All(char.IsAsciiDigit))
            .ToHashSet(StringComparer.Ordinal);
    }
}
