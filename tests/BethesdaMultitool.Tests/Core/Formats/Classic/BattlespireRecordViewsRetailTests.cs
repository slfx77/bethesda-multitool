using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>) checks of Battlespire's record views (BS-RECORD-VIEWS) on the Steam install and
///     on the 1997 CD's <c>batspire</c> folder staged under Sample/Builds (skipped when absent): the record counts, the
///     form IDs the two builds share, and the links the views draw.
/// </summary>
/// <remarks>
///     Every figure was measured before the code by an independent reading of the files (tools/bs_dirs.py, bs_links.py,
///     bs_bsi.py, bs_talk.py and bs_pins.py of package BS-RECORD-VIEWS, 2026-11-30): Steam 2,640 meshes (3D.BSA's 2,400
///     entries less five strays, plus 245 loose), the CD 2,395 (no loose file); 254 texts, 45 levels and 2,591 image
///     records (BSI.BSA's 2,599 entries less eight that hold no image; 2,621 images, the 34 of the four entries that
///     hold several all stills: bs_fixpass.py) on both. 3D.BSA, BSI.BSA and TXT.BSA are byte-identical,
///     BS6.BSA lists the same names at the same positions, so ANVIL.3D is 0x200003F4, L1.BS6 0x2200001F and WALL35.BSI
///     0x23000392 on both. Texture rows over the meshes: Steam 8,445 exact entries, 16 longer names, 8 unmatched stems
///     (EPUNCH's hand keys) and 104 solid planes; the CD 7,875, 15, 8 and 92. Mesh-list names: Steam 3,500, 3,456
///     linked, 44 in no source, 2 placements outside their list (DMSC and BACKUP, which drop scgrate); the CD 3,502,
///     3,456, 46, none.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class BattlespireRecordViewsRetailTests
{
    private const uint Anvil = 0x200003F4;
    private const uint LooseAnvil = 0x20000961;
    private const uint Epunch = 0x20000594;
    private const uint LevelOne = 0x2200001F;
    private const uint LevelFive = 0x22000012;
    private const uint Dmkk = 0x22000004;
    private const uint Dmsc = 0x22000007;
    private const uint Wall35 = 0x23000392;
    private const uint Sky1 = 0x2300037F;
    private const uint Fire10 = 0x2300001C;
    private const uint SeducerTalk = 0x21000004;
    private const uint MagicItems = 0x21000000;

    private static readonly string[] AnvilTextures = ["bone00", "metl02"];

    private static readonly string[] AnvilTextureValues =
        ["BONE00.BSI, on 31 of the planes", "METL02.BSI, on 2 of the planes"];

    private static readonly uint?[] AnvilTextureLinks = [0x230003C0, 0x23000376];

    private static readonly string[] SkyLevels = ["L8", "L3"];

    private static readonly int[] SteamTextureRows = [8445, 16, 8, 104];

    private static readonly int[] CdTextureRows = [7875, 15, 8, 92];

    private static readonly int[] SteamMeshNames = [3500, 3456, 44];

    private static readonly int[] CdMeshNames = [3502, 3456, 46];

    /// <summary>GH2T.TXT's four rows, 0x240000E0 to 0x240000E3, as their editor IDs and names.</summary>
    private static readonly (string Code, string Line)[] GhostRows =
    [
        ("GH1A11", "Death is the Mother of Beauty."),
        ("GH1A1B", "Would you please tell me how to get out of here?"),
        ("GH1A1C", "\"You're wasting your breath. So to speak. I'm alive, I like\u2026"),
        ("GH1A31", "The ghost glimmers and keens, but does not reply.")
    ];

    /// <summary>
    ///     Steam: 2,640 BMSH, 254 BTXT, 45 BLVL, 2,591 BIMG, every form ID distinct; the texture rows and mesh-list
    ///     names resolve in the measured proportions. Near misses: 2,595 BIMG (a record per entry), a texture linked by
    ///     the exact name only (0 longer names), a level's name linked to the loose ANVIL.3D.
    /// </summary>
    [Fact]
    public async Task Steam_HoldsTheMeasuredRecordsAndLinks()
    {
        var records = await LoadAsync(RequireSteam());

        AssertCounts(records, 2640);
        Assert.Equal(SteamTextureRows, TextureRows(records));
        Assert.Equal(SteamMeshNames, MeshNames(records));
        Assert.Equal(2, records.GenericRecords
            .Where(record => record.RecordType == BattlespireRecordSource.LevelRecordType)
            .Sum(record => record.Fields.GetValueOrDefault("Unlisted") as int? ?? 0));
        Assert.Contains(records.GenericRecords, record => record.FormId == LooseAnvil);
        AssertSharedPins(records);
        Assert.Equal("1", Row(Rows(records, Dmsc), "Placements outside the list").Value);

        // The install loads as Battlespire, so the record tree and stats take its category table (look 114, ticket B1).
        Assert.Same(BattlespireRecordCategories.Rows, ClassicRecordCategories.RowsFor(records));
    }

    /// <summary>
    ///     The CD (skipped when the build is not staged): 2,395 BMSH (no loose mesh), 254 BTXT, 45 BLVL, 2,591 BIMG,
    ///     and the same form IDs and links Steam's shared archives give. DMSC lists 24 names here, its 24th, scgrate,
    ///     placed once and in no source (Steam's list drops the name and that placement indexes past it), and places
    ///     nothing outside its list. Near misses: the loose meshes counted, a renumbered level, DMSC's Steam list.
    /// </summary>
    [Fact]
    public async Task Cd_SharesSteamsFormIds_WithoutTheLooseMeshes()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var cd = RealAssetPaths.Classics.BattlespireCd();
        Assert.SkipWhen(cd is null, RealAssetPaths.SkipMessage("the Battlespire CD (batspire)"));
        Assert.Equal(BethesdaGame.Battlespire, ClassicGameLocator.DetectFromDirectory(cd)?.Game);

        var records = await LoadAsync(cd);

        AssertCounts(records, 2395);
        Assert.Equal(CdTextureRows, TextureRows(records));
        Assert.Equal(CdMeshNames, MeshNames(records));
        Assert.DoesNotContain(records.GenericRecords, record => record.FormId == LooseAnvil);
        AssertSharedPins(records);
        var dmsc = Rows(records, Dmsc);
        Assert.Equal(24, Row(dmsc, "Meshes").TotalCount);
        Assert.Equal("1 placed (in no mesh source)", Row(dmsc, "Meshes").SubItems!
            .Single(item => item.Name == "scgrate").Value);
        Assert.DoesNotContain(dmsc, row => row.Name == "Placements outside the list");
    }

    /// <summary>The pins both builds share (their archives agree at these positions).</summary>
    private static void AssertSharedPins(RecordCollection records)
    {
        var anvil = Rows(records, Anvil);
        Assert.Equal("33", Row(anvil, "Planes").Value);
        Assert.Equal("74", Row(anvil, "Triangles").Value);
        var textures = Row(anvil, "Textures").SubItems!;
        Assert.Equal(AnvilTextures, textures.Select(item => item.Name));
        Assert.Equal(AnvilTextureValues, textures.Select(item => item.Value));
        Assert.Equal(AnvilTextureLinks, textures.Select(item => item.LinkedFormId));

        var epunch = Row(Rows(records, Epunch), "Textures").SubItems!;
        Assert.Equal(8, epunch.Count);
        Assert.All(epunch, item =>
        {
            Assert.StartsWith("no BSI.BSA entry matches HAND0", item.Value, StringComparison.Ordinal);
            Assert.Null(item.LinkedFormId);
        });

        var one = Rows(records, LevelOne);
        var line = Assert.Single(one, row => row.Name == "LEVELS.TXT line").SubItems!;
        Assert.Equal("Lv1", Assert.Single(line, item => item.Name == "Code").Value);
        Assert.Equal("The Weir Gate", Assert.Single(line, item => item.Name == "Name").Value);
        Assert.Equal("start, flat 561, at (-11, -61, -507)", Row(one, "Start marker").Value);
        Assert.Equal("nodes.l1", Assert.Single(line, item => item.Name == "Column 8").Value);
        Assert.Equal("4096", Assert.Single(line, item => item.Name == "Collision cell size").Value);
        Assert.Equal("393233, half the diagonal of the bounds", Row(one, "Radius").Value);
        Assert.Equal("from (-5728, -784814, -6995) to (5266, 1458, 6596)", Row(one, "Bounds").Value);
        Assert.Equal("object 450 sets it when used",
            Row(one, "Talk flags").SubItems!.Single(item => item.Name == "cogpage").Value);
        var meshes = Row(one, "Meshes");
        Assert.Equal(319, meshes.TotalCount);
        var first = meshes.SubItems![0];
        Assert.Equal(("1blok1", "1 placed (3D.BSA)", (uint?)0x2000000A), (first.Name, first.Value, first.LinkedFormId));
        Assert.Equal(103, Row(one, "Lights").TotalCount);
        Assert.Equal(("458", "at (-6, -420, 112), brightness 30, radius 848"),
            (Row(one, "Lights").SubItems![0].Name, Row(one, "Lights").SubItems![0].Value));
        var drawn = Row(one, "Drawn flats").SubItems!;
        Assert.Equal(6, drawn.Count);
        Assert.Equal((uint?)0x23000107, drawn.First(item => item.Name == "clarentv").LinkedFormId);
        Assert.Equal((uint?)0x2300036C, drawn.First(item => item.Name == "flmw00").LinkedFormId);

        var five = Rows(records, LevelFive);
        Assert.Equal("user, flat 635, at (333, -23, 20828)", Row(five, "Start marker").Value);
        Assert.Equal("a STRU record of kind 0x65 holding 0", Row(five, "Chosen by").Value);
        var settings = Assert.Single(five, row => row.Name == "LEVELS.TXT line").SubItems!;
        Assert.Equal(("l5sky.bsi", (uint?)0x23000753),
            Pair(Assert.Single(settings, item => item.Name == "Sky sheet")));
        Assert.Equal("on, at 91", Assert.Single(settings, item => item.Name == "Water").Value);
        Assert.Equal(("85 placed (3D.BSA)", (uint?)0x20000475),
            Pair(Row(five, "Meshes").SubItems!.Single(item => item.Name == "tree2")));
        Assert.Equal(2, Rows(records, Dmkk).Count(row => row.Name == "LEVELS.TXT line"));

        var flats = records.GenericRecords.Where(record => record.RecordType == BattlespireRecordSource.LevelRecordType)
            .Select(record => Rows(records, record.FormId)).ToList();
        Assert.Equal(90, flats.Sum(rows => rows.SingleOrDefault(row => row.Name == "Drawn flats")?.SubItems!
            .Count(item => item.LinkedFormId is not null) ?? 0));
        Assert.Equal(2182, flats.Sum(rows => rows.SingleOrDefault(row => row.Name == "Markers")?.TotalCount ?? 0));

        var talk = Rows(records, SeducerTalk);
        Assert.Equal(18, Row(talk, "Rows").TotalCount);
        Assert.Equal("SR3A11", Row(talk, "Rows").SubItems![0].Name);
        Assert.Equal(("flat 588 (monster1)", "flat 706 (monster1)"),
            (Row(talk, "Talkers").SubItems!.Single(item => item.Name == "L4").Value,
                Row(talk, "Talkers").SubItems!.Single(item => item.Name == "L4_OLD").Value));
        Assert.Equal("Seducer Oathkin", records.GenericRecords.Single(record => record.FormId == SeducerTalk).FullName);
        Assert.Equal(76, records.GenericRecords.Count(record => record.Fields.ContainsKey("TalkColumns")));
        AssertTalk(records);
        var items = Row(Rows(records, MagicItems), "Items");
        Assert.Equal(232, items.TotalCount);
        Assert.Equal("\u201Cof the Typos Sophia\u201D", items.SubItems![0].Name);
        Assert.Equal("Name: \u201Cof the Typos Sophia\u201D",
            records.GenericRecords.Single(record => record.FormId == MagicItems).FullName);

        Assert.Equal(24, Row(Rows(records, Wall35), "Meshes").SubItems!.Count);
        Assert.Equal(SkyLevels, Row(Rows(records, Sky1), "Levels").SubItems!.Select(item => item.Name));
        var fire = Rows(records, Fire10);
        Assert.Equal("22,054 bytes: the .BSI file as BSI.BSA unpacks it, its headers and palettes included",
            Row(fire, "File size").Value);
        Assert.Equal("32 x 64", Row(fire, "Image size").Value);
        Assert.Equal("12", Row(fire, "Frames").Value);
        Assert.Equal("71 ms a frame", Row(fire, "Frame period").Value);

        // The four entries holding several images (SPMENU, SPMENU00, RACEPICK, PANEL): 34 images, all stills, so no
        // list item names a frame period.
        var lists = records.GenericRecords
            .Where(record => record.RecordType == BattlespireRecordSource.ImageRecordType &&
                             record.Fields.GetValueOrDefault("Images") is int and > 1)
            .Select(record => Row(Rows(records, record.FormId), "Images").SubItems!)
            .ToList();
        Assert.Equal(4, lists.Count);
        Assert.Equal(34, lists.Sum(images => images.Count));
        Assert.DoesNotContain(lists.SelectMany(images => images),
            item => item.Value.Contains("frame period", StringComparison.Ordinal));
    }

    /// <summary>
    ///     The talk tables as GAME.EXE reads them (BS-TALK-VIEW, measured before the code by its own Python model:
    ///     measure/m5_rows.py, m7_records.py): 1,500 rows from 1,520 lines (20 continue a cell), 10 reply rows whose
    ///     click reads another action than their own cell, 4 whose SET1 is read past a short line (DN1T's, DN1A9A
    ///     setting DN1A9B and running MONSTERWANDER_120 from line 22, VERIFY 2.3), 1 whose SET1 lies past the end of
    ///     the file (ZZ1T's ZZ1B1A, VERIFY 2.4: no action note for it), 82 talkcheck files read with a table and 2 the
    ///     game never reads (ZN1F, ZN1M), 478 level talkers, 471 linked to a table (031, CF5 and DM3 open none). Since
    ///     BS-RECORDS-POLISH (its measure/m3_starts.py and m4_titles.py): the click notes say what a click runs
    ///     (DN1A91, WR1A2D after its lines 11 to 16), 5 of the 10 moved actions run no verb (WR1A2D's "TRUE", ZN1A5A,
    ///     VM1A2D, SK3A1D, SK2A1D), 8 talkcheck lines never fire (all bare names: SK1M's first, SKNoTalk), 2 range rows
    ///     give a shared number to an earlier row (SK1M's and SK1F's 63-76). Since its fix pass (review M1, m4;
    ///     measure/m6_fixpass.py): 72 talk tables are named by the title GAME.EXE draws, their Title row (DN1T "Dremora
    ///     Rathine"), the 4 that draw none by their first line's cells (GH2T "Ghosts; file Gh2T.xls"), a talkcheck file
    ///     by its first line's cells (SM1M), an item table as "Name: " and its first item (MG2_SPC, in
    ///     AssertSharedPins). Since BS-RECORDS-PLAIN (look 129 triage D3; its bsplain/census.py and ids.py): the row
    ///     records are named by their header's words, a status line by the message the game shows, and line breaks as
    ///     " / "; the notes are shorter (WR1A2D's "Lines" 11 to 16 and "a click runs no action", SK1A42's quoted
    ///     status, "63 goes to 51-63"). Near misses: 1,520 rows (a row per line), ZN1M read, DN1A9A's SET1 empty, an
    ///     11th action note for ZZ1B1A ("line 0"), HEAD's words ("the game sets DN1A9B (line 22)"), DN1T's name with
    ///     its tabs or its cells joined ("Dremora Rathine; file DN1T.xls; ..."), GH2T unnamed, a click on "TRUE" said
    ///     to run it, GH2T's rows named by column number, "[[It hisses and spits at you.]]" as SK1A42's name, the words
    ///     before BS-RECORDS-PLAIN ("its cells span lines 11 to 16 of the file", "Never passes (ignored: SKNoTalk)",
    ///     "Status message: ...", "63 uses 51-63").
    /// </summary>
    private static void AssertTalk(RecordCollection records)
    {
        var texts = records.GenericRecords.Where(record => record.RecordType == BattlespireRecordSource.TextRecordType)
            .ToList();
        Assert.Equal(1500, texts.Sum(record => record.Fields.GetValueOrDefault("TalkRows") as int? ?? 0));
        Assert.Equal(10, texts.Sum(record => record.Fields.Keys.Count(key =>
            key.StartsWith("TalkRow", StringComparison.Ordinal) && key.EndsWith("Action", StringComparison.Ordinal))));
        Assert.Equal(4, texts.Sum(record => record.Fields.Keys.Count(key =>
            key.StartsWith("TalkRow", StringComparison.Ordinal) && key.EndsWith("Set", StringComparison.Ordinal))));
        var pastFile = texts.Single(record => record.Fields.Keys.Any(key =>
            key.StartsWith("TalkRow", StringComparison.Ordinal) && key.EndsWith("PastFile", StringComparison.Ordinal)));
        Assert.Equal("ZZ1T_TXT", pastFile.EditorId);
        Assert.Single(pastFile.Fields.Keys, key => key.EndsWith("PastFile", StringComparison.Ordinal));
        Assert.Equal(82, texts.Count(record => record.Fields.ContainsKey("TalkStarts")));
        Assert.Equal(2, texts.Count(record => record.Fields.ContainsKey("TalkNeverRead")));

        var dagon = texts.Single(record => record.EditorId == "DN1T_TXT");
        var row = Row(Rows(records, dagon.FormId), "Rows").SubItems!.Single(item => item.Name == "DN1A91");
        var click = Row(Rows(records, row.LinkedFormId!.Value), "Actions").Value;
        Assert.Contains("a click sets a flag named DN1A9B, read from line 22 past this row's empty SET1 cell",
            click, StringComparison.Ordinal);
        Assert.Contains("a click runs \"MONSTERWANDER_120\" from line 22 instead of this row's DO THIS ACTION cell",
            click, StringComparison.Ordinal);
        Assert.Equal("Dremora Rathine", dagon.FullName);
        Assert.Equal(72, texts.Count(record =>
            record.Fields.GetValueOrDefault("TalkTitle") is string title && title == record.FullName));
        Assert.Equal(4, texts.Count(record =>
            record.Fields.ContainsKey("TalkColumns") && !record.Fields.ContainsKey("TalkTitle")));
        Assert.Equal("Ghosts; file Gh2T.xls", texts.Single(record => record.EditorId == "GH2T_TXT").FullName);
        Assert.Equal("Random Talk Tables; file SM1M.xls",
            texts.Single(record => record.EditorId == "SM1M_TXT").FullName);

        // WR1T's WR1A2D (VERIFY 2.2; look 118, ticket N1): its cells span lines 11 to 16, and a click reads line 17's
        // "TRUE", which no verb takes, so it runs no action. 5 of the 10 moved actions run no verb
        // (measure/m6_fixpass.py). Its name joins its lines by " / " (BS-RECORDS-PLAIN, bsplain/ids.py).
        var wraith = texts.Single(record => record.EditorId == "WR1T_TXT");
        var verse = Row(Rows(records, wraith.FormId), "Rows").SubItems!
            .Single(item => item.Name == "WR1A2D");
        var verseRows = Rows(records, verse.LinkedFormId!.Value);
        Assert.Equal("a click runs no action", Row(verseRows, "Actions").Value);
        Assert.Equal("11 to 16", Row(verseRows, "Lines").Value);
        Assert.Equal((0x240002B6u, "From fifty Fathers / Frozen in slavepast / Rip from the wra\u2026"),
            (verse.LinkedFormId!.Value,
                records.GenericRecords.Single(record => record.FormId == verse.LinkedFormId).FullName));
        var reply = Row(Rows(records, wraith.FormId), "Rows").SubItems!.Single(item => item.Name == "WR1A11");
        var next = Assert.Single(Row(Rows(records, reply.LinkedFormId!.Value), "Destinations").SubItems!);
        var target = records.GenericRecords.Single(record => record.FormId == next.LinkedFormId);
        Assert.Equal(("WR1A61", "BROW"), (target.EditorId, target.RecordType));
        Assert.Equal(5, texts.Sum(record => record.Fields.Keys.Count(key =>
            key.StartsWith("TalkRow", StringComparison.Ordinal) &&
            key.EndsWith("ActionNoVerb", StringComparison.Ordinal))));

        // The talkcheck lines that never fire (talk doc 7.2: 8, all bare names) and the range rows that share a number
        // with an earlier row (SK1M's and SK1F's 63-76), measured by measure/m3_starts.py of package BS-RECORDS-POLISH.
        Assert.Equal(8, texts.Sum(record => record.Fields.Keys.Count(key =>
            key.StartsWith("TalkStart", StringComparison.Ordinal) &&
            key.EndsWith("Never", StringComparison.Ordinal))));
        Assert.Equal(2, texts.Sum(record => record.Fields.Keys.Count(key =>
            key.StartsWith("TalkStart", StringComparison.Ordinal) &&
            key.EndsWith("Shared", StringComparison.Ordinal))));
        var scamp = Row(Rows(records, texts.Single(record => record.EditorId == "SK1M_TXT").FormId), "Talk starts")
            .SubItems!;
        Assert.Equal(("SK1A42", "talkcheck SKNoTalk\nCondition never passes\n" +
                                "\"It hisses and spits at you.\" (no conversation)"), (scamp[0].Name, scamp[0].Value));
        var shared = scamp.Single(item => item.Value.StartsWith("random 63-76", StringComparison.Ordinal));
        Assert.Equal(("SK1A42",
                "random 63-76\n\"It hisses and spits at you.\" (no conversation)\n63 goes to 51-63"),
            (shared.Name, shared.Value));
        Assert.NotNull(shared.LinkedFormId);
        Assert.Equal(shared.LinkedFormId, scamp[0].LinkedFormId);
        var scampRow = records.GenericRecords.Single(record => record.FormId == shared.LinkedFormId);
        Assert.Equal((0x24000061u, "SK1A42", "It hisses and spits at you."),
            (scampRow.FormId, scampRow.EditorId, scampRow.FullName));

        // Row names by the header's words, a status line by its message, line breaks as " / " (BS-RECORDS-PLAIN, look
        // 129 triage D3; bsplain/census.py and ids.py, measured before the code): GH2T's four rows, by number named
        // "Death is the Mother of Beauty." and "TRUE" as editor IDs; no name keeps "[[" (123 did), 3 join lines
        // (WR1A2D, KA1A71, VM1A2D), and 4 rows hold no code (FR1T's line 12, SK1T's line 12, SA1T's line 21, CH1T's
        // empty line 118), where 17 did by number (TF1T's 13 among them).
        var talkRows = records.GenericRecords.Where(record => record.RecordType == BattlespireTalkRowRecords.RecordType)
            .ToList();
        Assert.Equal(1500, talkRows.Count);
        Assert.Equal(GhostRows, talkRows.Where(record => record.FormId is >= 0x240000E0 and <= 0x240000E3)
            .OrderBy(record => record.FormId)
            .Select(record => (record.EditorId ?? string.Empty, record.FullName ?? string.Empty)));
        Assert.DoesNotContain(talkRows, record => record.FullName?.Contains("[[", StringComparison.Ordinal) == true);
        Assert.Equal(3, talkRows.Count(record => record.FullName?.Contains(" / ", StringComparison.Ordinal) == true));
        Assert.Equal(4, talkRows.Count(record => record.EditorId?.Contains(".TXT:", StringComparison.Ordinal) == true));
        Assert.Contains(Row(Rows(records, LevelOne), "Talkers").SubItems!,
            item => item.Name == "Scamp Oathkin (sk1)" && item.LinkedFormId is not null);

        var levels = records.GenericRecords.Where(record => record.RecordType == BattlespireRecordSource.LevelRecordType)
            .ToList();
        Assert.Equal(478, levels.Sum(record => record.Fields.GetValueOrDefault("Talkers") as int? ?? 0));
        Assert.Equal(471, levels.Sum(record => record.Fields.Count(pair =>
            pair.Key.StartsWith("Talker", StringComparison.Ordinal) &&
            pair.Key.EndsWith(BattlespireRecordSource.RecordSuffix, StringComparison.Ordinal))));
    }

    private static string RequireSteam()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var gameData = RealAssetPaths.Classics.Battlespire();
        Assert.SkipWhen(gameData is null, RealAssetPaths.SkipMessage("Battlespire (GAMEDATA)"));
        return Path.GetDirectoryName(gameData)!;
    }

    private static async Task<RecordCollection> LoadAsync(string root)
    {
        var result = await ClassicGameAnalyzer.LoadAsync(root, TestContext.Current.CancellationToken);
        return result.Records;
    }

    private static void AssertCounts(RecordCollection records, int meshes)
    {
        Assert.Equal(meshes, Count(records, BattlespireRecordSource.MeshRecordType));
        Assert.Equal(254, Count(records, BattlespireRecordSource.TextRecordType));
        Assert.Equal(1500, Count(records, BattlespireTalkRowRecords.RecordType));
        Assert.Equal(45, Count(records, BattlespireRecordSource.LevelRecordType));
        Assert.Equal(2591, Count(records, BattlespireRecordSource.ImageRecordType));
        Assert.Equal(records.GenericRecords.Count, records.GenericRecords.Select(r => r.FormId).Distinct().Count());
    }

    private static int Count(RecordCollection records, string type)
    {
        return records.GenericRecords.Count(record => record.RecordType == type);
    }

    /// <summary>
    ///     The mesh texture rows by outcome, from the stored fields: an exact entry, a longer entry name, a stem no
    ///     entry matches, a solid color plane (no stem).
    /// </summary>
    private static int[] TextureRows(RecordCollection records)
    {
        var counts = new int[4];
        foreach (var mesh in records.GenericRecords.Where(r => r.RecordType == BattlespireRecordSource.MeshRecordType))
        {
            foreach (var key in mesh.Fields.Keys)
            {
                if (!key.StartsWith("Texture", StringComparison.Ordinal) ||
                    !key.EndsWith("Key", StringComparison.Ordinal))
                {
                    continue;
                }

                var prefix = key[..^3];
                var stem = mesh.Fields.GetValueOrDefault(prefix) as string;
                var entry = mesh.Fields.GetValueOrDefault(prefix + "Entry") as string;
                int slot;
                if (stem is null)
                {
                    slot = 3;
                }
                else if (entry is null)
                {
                    slot = 2;
                }
                else
                {
                    slot = string.Equals(entry, stem + ".BSI", StringComparison.OrdinalIgnoreCase) ? 0 : 1;
                }

                counts[slot]++;
            }
        }

        return counts;
    }

    /// <summary>The levels' mesh-list names: all, those linked to a BMSH, those in no source.</summary>
    private static int[] MeshNames(RecordCollection records)
    {
        var counts = new int[3];
        foreach (var level in records.GenericRecords
                     .Where(r => r.RecordType == BattlespireRecordSource.LevelRecordType))
        {
            foreach (var key in level.Fields.Keys)
            {
                if (!ClassicRecordViewBuilder.TrySplitNumbered(key, out var prefix, out _, out var suffix) ||
                    prefix != "Mesh")
                {
                    continue;
                }

                counts[0] += suffix.Length == 0 ? 1 : 0;
                counts[1] += suffix == BattlespireRecordSource.RecordSuffix ? 1 : 0;
                counts[2] += suffix == "Placed" && !level.Fields.ContainsKey(key[..^6] + "Source") ? 1 : 0;
            }
        }

        return counts;
    }

    private static List<EsmPropertyEntry> Rows(RecordCollection records, uint formId)
    {
        var record = records.GenericRecords.Single(candidate => candidate.FormId == formId);
        Assert.True(ClassicRecordViews.TryBuild(record, records, out var model));
        return RecordDetailPropertyAdapter.Convert(model!);
    }

    private static EsmPropertyEntry Row(List<EsmPropertyEntry> rows, string name)
    {
        return Assert.Single(rows, row => row.Name == name && !row.IsAdvanced);
    }

    private static (string Value, uint? Link) Pair(EsmPropertyEntry item)
    {
        return (item.Value, item.LinkedFormId);
    }
}
