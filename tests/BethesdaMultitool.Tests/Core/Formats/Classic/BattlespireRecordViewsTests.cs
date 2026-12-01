using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Formats.Battlespire;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Xngine.Mesh;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Ui;
using BethesdaMultitool.Core.Worlds.Battlespire;
using BethesdaMultitool.Tests.Core.Formats.Xngine.Mesh;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Battlespire;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     The record panel's views of Battlespire's records (BattlespireRecordViews, BS-RECORD-VIEWS) over one synthetic
///     GAMEDATA that BattlespireRecordSource.Populate reads whole (BSI.BSA, 3D.BSA, two loose meshes, 3D.BS6, BS6.BSA,
///     LEVELS.TXT, TXT.BSA), through the panel's own adapter and rules (RecordDetailPropertyAdapter.Convert,
///     PanelRowRules): labeled rows, links to the form IDs the source stored, and no stored field left under "Fields".
/// </summary>
/// <remarks>
///     The install: BSI.BSA holds NOTE.TXT (no image), GOLD00, GOLD, WALL35, SKY1, CLARENA, CLARENTV, FIRE10 and PANEL
///     (two images), BIMG 0x23000001 to 0x23000008. 3D.BSA holds ANVIL.3D (planes keyed wall35 twice, gold, hand00 and
///     the solid 0xFFFF297E), the stray ADR.TXT and 7ARCH.3D (wall35); the loose ANVIL.3D (wall35) and BOX.3D (fire10)
///     follow, so the BMSH ids are 0x20000000, 0x20000002, 0x20000003 and 0x20000004. 3D.BS6 holds ONLYBS6.3D. BS6.BSA
///     holds ADR.TXT (no level), L1.BS6 (0x22000001, WATR 50) and L5.BS6 (0x22000002, WATR 91); LEVELS.TXT names l1 on
///     lines 1 and 4, l3 (absent) on line 2 and l5 on line 3. TXT.BSA holds SR3T.TXT (a talk table, Saycode in the
///     second column), MG2_SPC.TXT (two items), PROSE.TXT, TF1T.TXT (a talk table whose header puts Saycode in the first
///     column) and SR3B.TXT (SR3's talkcheck file), BTXT 0x21000000 to 0x21000004. L5 holds a talker, the FLAD 32
///     "seducer" naming sr3 (STRU 0x6C).
/// </remarks>
public sealed class BattlespireRecordViewsTests : IDisposable
{
    private const uint Anvil = 0x20000000;
    private const uint Arch = 0x20000002;
    private const uint LooseAnvil = 0x20000003;
    private const uint Box = 0x20000004;
    private const uint Gold00 = 0x23000001;
    private const uint Wall35 = 0x23000003;
    private const uint Sky1 = 0x23000004;
    private const uint Clarena = 0x23000005;
    private const uint Clarentv = 0x23000006;
    private const uint Fire10 = 0x23000007;
    private const uint Panel = 0x23000008;
    private const uint Level1 = 0x22000001;
    private const uint Level5 = 0x22000002;

    private static readonly uint[] MeshIds = [Anvil, Arch, LooseAnvil, Box];

    private static readonly uint[] ImageIds = [0x23000001, 0x23000002, Wall35, Sky1, Clarena, Clarentv, Fire10, Panel];

    private static readonly uint[] LevelIds = [Level1, Level5];

    private static readonly uint[] TextIds = [0x21000000, 0x21000001, 0x21000002, 0x21000003, 0x21000004];

    private static readonly string[] MeshRows =
        ["Source", "Version", "Points", "Planes", "Triangles", "Radius", "Size", "Textures", "Levels"];

    private static readonly string[] AnvilTextures = ["wall35", "gold", "hand00", "Solid color"];

    private static readonly string[] AnvilTextureValues =
    [
        "WALL35.BSI, on 2 of the planes",
        "GOLD00.BSI, the first entry GOLD*.BSI matches, on 1 of the planes",
        "no BSI.BSA entry matches HAND00*.BSI, so it draws white; on 1 of the planes",
        "red 5/31, green 5/31, blue 31/31, on 1 of the planes"
    ];

    private static readonly uint?[] AnvilTextureLinks = [Wall35, Gold00, null, null];

    private static readonly string[] AnvilLevels = ["L1", "L5"];

    private static readonly string[] AnvilPlacements = ["2 placed", "1 placed"];

    private static readonly string[] MeshListNames = ["anvil", "onlybs6", "box", "nowhere", "7arch"];

    private static readonly string[] MeshListValues =
    [
        "2 placed (3D.BSA)", "1 placed (3D.BS6)", "1 placed (Loose file)", "0 placed (in no mesh source)",
        "0 placed (3D.BSA)"
    ];

    private static readonly uint?[] MeshListLinks = [Anvil, null, Box, null, Arch];

    private static readonly string[] LineOneSettings =
    [
        "Line", "Code", "Name", "Far distance", "Flags", "Sky sheet", "Haze table", "Ambient light", "Water",
        "As stored"
    ];

    private static readonly string[] LineOneValues =
    [
        "1", "Lv1", "The Weir Gate", "1336", "NNF", "none (xxxx)", "555", "1024", "off",
        "l1.bs6 | Lv1 | 1336 | NNF | xxxx | 555 | 1024 | nodes.l1 | 1500 | 4096 | 80 | The Weir Gate"
    ];

    private static readonly string[] MarkerKinds = ["start", "restart", "monster1"];

    private static readonly string[] MarkerKindCounts = ["2", "1", "2"];

    private static readonly string[] MarkerValues =
    [
        "start, IDNB 20, at (-11, -61, -507)", "monster1, IDNB 21, at (1, 1, 1)", "MONSTER1, IDNB 22, at (2, 2, 2)",
        "restarX, IDNB 24, at (5, 5, 5)", "start, IDNB 25, at (9, 9, 9)"
    ];

    private static readonly string[] LightValues =
        ["at (1, 2, 3), brightness 30, radius 848", "at (-4, 5, -6), brightness 12, radius 300"];

    private static readonly string[] DrawnFlatNames = ["clarentv", "clarena"];

    private static readonly string[] DrawnFlatValues = ["IDNB 23, at (2112, -43, 2687)", "IDNB 26, at (7, 7, 7)"];

    private static readonly uint?[] DrawnFlatLinks = [Clarena, Clarena];

    private static readonly string[] TalkLabels = ["SR3A11", "", "SR3A21"];

    private static readonly string[] TalkValues =
    [
        "NPC SAY: I SPIT on you.; Replycode: SR3A1A; CHECK1: TRUE; PC REPLY: Wait.; GoTo: SR3A21",
        "Replycode: SR3A1B; CHECK1: &JacielName; PC REPLY: Look.; GoTo: END; DO THIS ACTION: PCTeam; SET1: &Buddy",
        "column 0: Frozen in slavepast (never read); NPC SAY: Lying DOGS!; Replycode: SR3A2A; CHECK1: TRUE; " +
        "PC REPLY: Wait.; GoTo: END; DO THIS ACTION: MonsterAttack; SET1: &Dog"
    ];

    private static readonly string[] FlagTalkLabels = ["Check this flag.", ""];

    private static readonly string[] FlagTalkValues =
    [
        "column 0: TF1A11 (never read); NPC SAY: TF1A1A; CHECK3: &PCFemale : PC is female; PC REPLY: TF1A11; " +
        "DO THIS ACTION: &PCFemale",
        "NPC SAY: TF1A1B; CHECK3: &PCMale : PC is male; PC REPLY: TF1A11; DO THIS ACTION: &PCMale"
    ];

    private static readonly string[] StartNames =
        ["talkcheck &Dog", "talktable First", "talktable Second", "talktable Third", "talktable Fourth +"];

    private static readonly string[] StartValues =
        ["SR3A21", "SR3A11", "SR3A99: no line of the table holds it", "SR3A11", "SR3A11"];

    private static readonly string[] TalkUserNames = ["SR3B_TXT", "L5"];

    private static readonly string[] TalkUserValues = ["Talk starts", "FLAD 32 (seducer)"];

    private static readonly uint?[] TalkUserLinks = [0x21000004, Level5];

    private static readonly string[] ItemNames = ["\u201Cof the Typos Sophia\u201D", "of Lord Methats"];

    private static readonly string[] ItemValues =
    [
        "ID#: 1010; Item: 1; Spell: -1, 16, -1, 4, 0; App: 100; Adv: 36, 37; Uses: 30; Level: 1",
        "ID#: 1011; Item: 0; Spell: -1, -1, -1, -1, -1; App: 4, 15, 100; Adv: -1; Uses: 10; Level: 0"
    ];

    private static readonly string[] WallUsers = ["ANVIL", "7ARCH", "ANVIL"];

    private static readonly string[] WallUses = ["on 2 of the planes", "on 1 of the planes", "on 1 of the planes"];

    private static readonly uint[] WallUserIds = [Anvil, Arch, LooseAnvil];

    private static readonly string[] PanelImages =
    [
        "4 x 2, frames: 1, draw scale: 256",
        "2 x 2, frames: 3, frame period: 100 ms, draw scale: 128"
    ];

    private const string SeducerTalk =
        "\t\tSeducer Oathkin\t\t\t\t\tfile SR3T.xls\t\t\tGood Seducer Talk\t\t\r\n" +
        "\tSaycode\tNPC SAY\tReplycode\tCHECK1\tCHECK2\tCHECK3\tPC REPLY\tGoTo\tDO THIS ACTION\tSET1\tSET2\tSET3\r\n" +
        "\tSR3A11\tI SPIT on you.\tSR3A1A\tTRUE\t\t\tWait.\tSR3A21\t\t\t\t\r\n" +
        "\t\t\tSR3A1B\t&JacielName\t\t\tLook.\tEND\tPCTeam\t&Buddy\t\t\r\n" +
        "\t\t\t\t\t\t\t\t\t\t\t\t\r\n" +
        "Frozen in slavepast\tSR3A21\tLying DOGS!\tSR3A2A\tTRUE\t\t\tWait.\tEND\tMonsterAttack\t&Dog\t\t\r\n";

    private const string SeducerCheck =
        "\tRandom Talk Tables\t\t\r\n\t\t\t\r\n\ttalkcheck\t\t\r\n\t&Dog\tSR3A21\t\r\n\t\t\t\r\n" +
        "\ttalktable\t\t\r\n\tFirst\tSR3A11\t\r\n\tSecond\tSR3A99\t\r\n\tThird\tSR3A11\t\r\n" +
        "\tFourth +\tSR3A11\t\r\n";

    private const string FlagTalk =
        "\tTest flags\t\tfile TF1T.xls\r\n" +
        "Saycode\tNPC SAY\tReplycode\tCHECK1\tCHECK2\tCHECK3\tPC REPLY\tGoTo\tDO THIS ACTION\tSET1\tSET2\tSET3\r\n" +
        "TF1A11\tCheck this flag.\tTF1A1A\t\t\t\t&PCFemale : PC is female\tTF1A11\t\t&PCFemale\t\t\r\n" +
        "\t\tTF1A1B\t\t\t\t&PCMale : PC is male\tTF1A11\t\t&PCMale\t\t\r\n";

    private const string TwoItems =
        "Name\t\u0093of the Typos Sophia\u0094\r\nID#\t1010\r\nItem\t1\r\nSpell\t-1, 16, -1, 4, 0\r\n" +
        "App\t100\r\nAdv\t36, 37\r\nUses\t30\r\nLevel\t1\r\n\r\n\t\r\n" +
        "Name\tof Lord Methats\r\nID#\t1011\r\nItem\t0\r\n" +
        "Spell\t-1, -1, -1, -1, -1\r\n" +
        "App\t4, 15, 100\r\nAdv\t-1\r\nUses\t10\r\nLevel\t0\r\n";

    /// <summary>A LEVELS.TXT line naming a level no test reads, to stand before the line a test reads.</summary>
    private const string OtherLevelLine =
        "other.bs6\tOt\t1000\tNNF\txxxx\t555\t1024\tnodes.ot\t1000\t2048\t55\tOther\r\n";

    private const string LevelsTxt =
        "l1.bs6\t\tLv1\t\t1336\tNNF\txxxx\t\t555\t1024\tnodes.l1\t1500\t4096\t80\tThe Weir Gate\r\n" +
        "l3.bs6\t\tLv2\t\t1024\tNNF\tsky1.bsi\t555\t4000\tnodes.l3\t1000\t2048\t55\tCaitiff\r\n" +
        "l5.bs6\t\tLv5\t\t2000\tNYC\tsky1.bsi\t444\t31000\tnodes.l5\t2500\t6000\t60\tThe Chimera of Desolation\r\n" +
        "l1.bs6\tCf1\t\t2000\tCNC\txxxx\t\t444\t31000\tnodes.m1\t2000\t3072\t100\tCastle flag capture (foggy)\r\n";

    private readonly string _root = Path.Combine(Path.GetTempPath(), "bmt-bs-records-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, true);
        }
    }

    /// <summary>
    ///     Every record type takes its form ID from its archive position, a stray keeping its place: the mesh after
    ///     3D.BSA's stray ADR.TXT is 0x20000002, the loose files follow 3D.BSA's 3 entries, the images skip NOTE.TXT,
    ///     the levels skip BS6.BSA's ADR.TXT. Near misses: numbering by records made (7ARCH 0x20000001, GOLD00
    ///     0x23000000), a record for a stray.
    /// </summary>
    [Fact]
    public void Ids_ArePositions_StraysKeepTheirPlace()
    {
        var records = Load();

        Assert.Equal(MeshIds, Ids(records, BattlespireRecordSource.MeshRecordType));
        Assert.Equal(ImageIds, Ids(records, BattlespireRecordSource.ImageRecordType));
        Assert.Equal(LevelIds, Ids(records, BattlespireRecordSource.LevelRecordType));
        Assert.Equal(TextIds, Ids(records, BattlespireRecordSource.TextRecordType));
        Assert.Equal(records.GenericRecords.Count, records.GenericRecords.Select(r => r.FormId).Distinct().Count());
    }

    /// <summary>
    ///     A mesh's view: its counts and size, then its textures in first-use order, each its stem linked to the BIMG
    ///     of the entry GAME.EXE's first match takes (gold takes GOLD00.BSI, the earlier longer name, and says so), a
    ///     stem no entry matches drawn white with no link, a solid plane by its x555 channels (0xFFFF297E: 0x297E
    ///     shifted right one is 5, 5, 31), the planes of each; the levels that list it; its texture keys in Advanced.
    ///     Near misses: gold linked to GOLD.BSI (the exact name), hand00 linked, the solid color read without the
    ///     shift (10, 11, 30) or as BMT's 8-bit widening (41, 41, 255), a row per stored field.
    /// </summary>
    [Fact]
    public void AMesh_LinksItsTexturesToTheirImages_AndListsItsLevels()
    {
        var records = Load();
        var rows = Rows(records, Anvil);

        Assert.Equal(MeshRows, Visible(rows).Select(row => row.Name));
        Assert.Equal("3D.BSA", Row(rows, "Source").Value);
        Assert.Equal("5", Row(rows, "Planes").Value);
        Assert.Equal("1 x 0 x 1", Row(rows, "Size").Value);
        var textures = Row(rows, "Textures");
        Assert.Equal(4, textures.TotalCount);
        Assert.Equal(AnvilTextures, textures.SubItems!.Select(item => item.Name));
        Assert.Equal(AnvilTextureValues, textures.SubItems!.Select(item => item.Value));
        Assert.Equal(AnvilTextureLinks, textures.SubItems!.Select(item => item.LinkedFormId));
        var levels = Row(rows, "Levels");
        Assert.Equal(AnvilLevels, levels.SubItems!.Select(item => item.Name));
        Assert.Equal(AnvilPlacements, levels.SubItems!.Select(item => item.Value));
        Assert.Contains("0xFFFF297E", Row(rows, "Texture keys", true).Value, StringComparison.Ordinal);
        Assert.DoesNotContain(rows, row => row.Category == "Fields");

        Assert.Equal("Loose file", Row(Rows(records, Box), "Source").Value);
        Assert.DoesNotContain(Rows(records, LooseAnvil), row => row.Name == "Levels");
    }

    /// <summary>
    ///     A mesh built with no BSI.BSA read says so on each named texture and links none. Near miss: "no BSI.BSA entry
    ///     matches" (a reason the analysis never tested).
    /// </summary>
    [Fact]
    public void AMeshWithoutImages_SaysBsiBsaWasNotRead()
    {
        var mesh = XnGineMesh.Parse(Triangles(Key("wall35")), 0, XnGineMeshLayout.Battlespire);
        var record = BattlespireRecordSource.BuildMeshRecord(0, "ANVIL.3D", "3D.BSA", mesh);

        var rows = Convert(record, new RecordCollection { Game = BethesdaGame.Battlespire });
        var item = Assert.Single(Row(rows, "Textures").SubItems!);

        Assert.Equal("wall35", item.Name);
        Assert.Equal("BSI.BSA was not read; on 1 of the planes", item.Value);
        Assert.Null(item.LinkedFormId);
    }

    /// <summary>
    ///     A level's view: each LEVELS.TXT line naming it a list (l1's lines 1 and 4; the absent l3's line 2 none),
    ///     with its settings and the line as stored, the water off on both (flags NNF and CNC) although the level holds
    ///     a WATR (50); its start marker and what chose it; its mesh list, each name linked to the BMSH of the first
    ///     source holding it (3D.BSA's anvil, not the loose one), a 3D.BS6 name and a name no source holds unlinked;
    ///     its lights; its two drawn flats linked to the image GAME.EXE's six-character key takes (clarentv and clarena
    ///     both CLARENA.BSI, the first CLAREN*.BSI); its markers by kind in the loader's test order, MONSTER1 a
    ///     monster1 and restarX a restart. Near misses: the water on whenever a WATR is stored ("on, at 50"), the loose
    ///     anvil (last source wins), CLARENTV.BSI (the FILN's own name), a case-sensitive marker test (MONSTER1 drawn),
    ///     the Placements-outside row missing.
    /// </summary>
    [Fact]
    public void ALevel_ShowsItsTableLinesStartMeshesLightsAndFlats()
    {
        var records = Load();
        var rows = Rows(records, Level1);

        Assert.Equal("1", Row(rows, "Placements outside the list").Value);
        Assert.Equal("7", Row(rows, "Flats").Value);
        Assert.Equal("50", Row(rows, "Water level").Value);
        var lines = rows.Where(row => row.Name == "LEVELS.TXT line").ToList();
        Assert.Equal(2, lines.Count);
        Assert.Equal(LineOneSettings, lines[0].SubItems!.Select(item => item.Name));
        Assert.Equal(LineOneValues, lines[0].SubItems!.Select(item => item.Value));
        Assert.Equal("4", lines[1].SubItems![0].Value);
        Assert.Equal("Castle flag capture (foggy)", lines[1].SubItems![2].Value);
        Assert.Equal("off", Assert.Single(lines[1].SubItems!, item => item.Name == "Water").Value);

        Assert.Equal("start, IDNB 20, at (-11, -61, -507)", Row(rows, "Start marker").Value);
        Assert.Equal("the level's first start marker", Row(rows, "Chosen by").Value);
        Assert.Equal("0", Row(rows, "Flat ordinal", true).Value);

        var meshes = Row(rows, "Mesh list");
        Assert.Equal(5, meshes.TotalCount);
        Assert.Equal(MeshListNames, meshes.SubItems!.Select(item => item.Name));
        Assert.Equal(MeshListValues, meshes.SubItems!.Select(item => item.Value));
        Assert.Equal(MeshListLinks, meshes.SubItems!.Select(item => item.LinkedFormId));

        Assert.Equal(LightValues, Row(rows, "Lights").SubItems!.Select(item => item.Value));
        var drawn = Row(rows, "Drawn flats").SubItems!;
        Assert.Equal(DrawnFlatNames, drawn.Select(item => item.Name));
        Assert.Equal(DrawnFlatValues, drawn.Select(item => item.Value));
        Assert.Equal(DrawnFlatLinks, drawn.Select(item => item.LinkedFormId));
        var kinds = Row(rows, "By kind").SubItems!;
        Assert.Equal(MarkerKinds, kinds.Select(item => item.Name));
        Assert.Equal(MarkerKindCounts, kinds.Select(item => item.Value));
        Assert.Equal(MarkerValues, Row(rows, "Markers").SubItems!.Select(item => item.Value));
        Assert.DoesNotContain(rows, row => row.Category == "Fields");
    }

    /// <summary>
    ///     A level whose LEVELS.TXT line turns the water on (line 3, flags NYC) over its WATR 91 says "on, at 91" and
    ///     links its sky sheet to SKY1.BSI's BIMG; a STRU record of kind 0x65 holding 0 chose its user marker as the
    ///     start. Near misses: the water never shown on, the first start marker (IDNB 30). The line's own test is
    ///     pinned by L1's lines (ALevel_ShowsItsTableLinesStartMeshesLightsAndFlats) and
    ///     ALevelsTxtLine_TurnsTheWaterOn_ByTheGameRule.
    /// </summary>
    [Fact]
    public void ALevelWithWaterAndSky_LinksItsSkySheet_AndNamesTheRecordThatChoseItsStart()
    {
        var records = Load();
        var rows = Rows(records, Level5);

        var line = Assert.Single(rows, row => row.Name == "LEVELS.TXT line").SubItems!;
        var sky = Assert.Single(line, item => item.Name == "Sky sheet");
        Assert.Equal(("sky1.bsi", (uint?)Sky1), (sky.Value, sky.LinkedFormId));
        Assert.Equal("on, at 91", Assert.Single(line, item => item.Name == "Water").Value);
        Assert.Equal("91", Row(rows, "Water level").Value);
        Assert.Equal("user, IDNB 31, at (333, -23, 20828)", Row(rows, "Start marker").Value);
        Assert.Equal("a STRU record of kind 0x65 holding 0", Row(rows, "Chosen by").Value);
    }

    /// <summary>
    ///     A LEVELS.TXT line's water, by GAME.EXE's rule (BattlespireWaterPlane): on, at the level's WATR, exactly
    ///     when the flags' second letter is 'Y' (case-sensitive), the line is not 1, 2 or 7, and the level holds a
    ///     WATR other than 10,000 (retail: lines 3 to 6 on, at 303, 0, 91 and 354; no retail level holds 10,000). Near
    ///     misses: the letter test alone (lines 1, 2 and 7 on), a case-blind letter test ("NyC" on), the water on
    ///     whenever a WATR is stored ("NNC" and 10,000 on), a WATR of 0 taken for none.
    /// </summary>
    [Theory]
    [InlineData(3, "NYC", 91, "on, at 91")]
    [InlineData(4, "NYF", 0, "on, at 0")]
    [InlineData(1, "NYF", 91, "off")]
    [InlineData(2, "NYF", 91, "off")]
    [InlineData(7, "NYC", 91, "off")]
    [InlineData(3, "NNC", 91, "off")]
    [InlineData(3, "NyC", 91, "off")]
    [InlineData(3, "NYC", 10000, "off")]
    [InlineData(3, "NYC", null, "off")]
    public void ALevelsTxtLine_TurnsTheWaterOn_ByTheGameRule(int line, string flags, int? water, string expected)
    {
        var table = string.Concat(Enumerable.Repeat(OtherLevelLine, line - 1)) +
                    "l9.bs6\tLv9\t1000\t" + flags + "\txxxx\t555\t1024\tnodes.l9\t1000\t2048\t55\tNine\r\n";
        var context = new BattlespireLevelContext(BattlespireImageDirectory.None,
            [.. BattlespireLevelTable.Parse(table).Rows]);
        var builder = new Bs6TestLevelBuilder { Water = water };
        builder.AddMesh("block");
        builder.AddObject(1, 0, (0, 0, 0), (0, 0, 0));
        var record = BattlespireRecordSource.BuildLevelRecord(0, Bs6File.Parse(builder.Build(), "L9.BS6"), context);

        var rows = Convert(record, new RecordCollection { Game = BethesdaGame.Battlespire });
        var settings = Assert.Single(rows, row => row.Name == "LEVELS.TXT line").SubItems!;
        Assert.Equal(line.ToString(CultureInfo.InvariantCulture), settings[0].Value);
        Assert.Equal(expected, Assert.Single(settings, item => item.Name == "Water").Value);
    }

    /// <summary>
    ///     A talk table's rows show their cells by the column numbers GAME.EXE reads, labeled by column 1 (the Saycode;
    ///     empty on a reply row), column 0 marked as never read; the title as the game draws it and the note above
    ///     them, the header in Advanced, and the records that open the table (its talkcheck file, the level whose talker
    ///     names sr3), linked. TF1T.TXT's header puts Saycode in column 0, but the game reads column 1, so its rows are
    ///     labeled "Check this flag." and "". An item table's items show each stored key, the name's bytes 0x93 and
    ///     0x94 read as Windows-1252 quotes. Near misses: the old title (the title line's cells joined, "Seducer Oathkin;
    ///     file SR3T.xls; Good Seducer Talk"), the header's words deciding the columns (TF1T's rows labeled TF1A11), the
    ///     verse cell dropped, the reply row's Replycode read as its Saycode, the item's id missing, the quotes read as
    ///     Latin-1 C1 controls (U+0093, U+0094).
    /// </summary>
    [Fact]
    public void ATextRecord_ShowsTalkRowsAndItemsAsStored()
    {
        var records = Load();
        var talk = Rows(records, 0x21000000);

        Assert.Equal("Seducer Oathkin", Row(talk, "Title").Value);
        Assert.StartsWith("Columns by the number GAME.EXE reads", Row(talk, "Note").Value, StringComparison.Ordinal);
        var rows = Row(talk, "Rows");
        Assert.Equal(3, rows.TotalCount);
        Assert.Equal(TalkLabels, rows.SubItems!.Select(item => item.Name));
        Assert.Equal(TalkValues, rows.SubItems!.Select(item => item.Value));
        Assert.StartsWith("Saycode | NPC SAY | Replycode", Row(talk, "Columns", true).Value, StringComparison.Ordinal);
        Assert.DoesNotContain(talk, row => row.Category == "Fields");

        var users = Row(talk, "Talkers").SubItems!;
        Assert.Equal(TalkUserNames, users.Select(item => item.Name));
        Assert.Equal(TalkUserValues, users.Select(item => item.Value));
        Assert.Equal(TalkUserLinks, users.Select(item => item.LinkedFormId));

        var flagRows = Row(Rows(records, 0x21000003), "Rows").SubItems!;
        Assert.Equal(FlagTalkLabels, flagRows.Select(item => item.Name));
        Assert.Equal(FlagTalkValues, flagRows.Select(item => item.Value));

        var items = Row(Rows(records, 0x21000001), "Items");
        Assert.Equal(ItemNames, items.SubItems!.Select(item => item.Name));
        Assert.Equal(ItemValues, items.SubItems!.Select(item => item.Value));
        Assert.DoesNotContain(Rows(records, 0x21000001), row => row.Category == "Fields");
    }

    /// <summary>
    ///     A talkcheck file's view: its table linked, the names its lines declare, its starts in the game's order, each
    ///     labeled by its section and stored label, its value the code or, for a code no line of the table holds, that it
    ///     holds none; the level's talker links the table. Near misses: the starts in another order, the missing code
    ///     shown as a conversation, the talker unlinked.
    /// </summary>
    [Fact]
    public void ATalkcheckFile_ShowsItsStartsAndALevelItsTalkers()
    {
        var records = Load();
        var check = Rows(records, 0x21000004);

        var table = Row(check, "Talk table");
        Assert.Equal(("SR3T.TXT", (uint?)0x21000000), (table.Value, table.LinkedFormId));
        Assert.Equal("Dog", Row(check, "Local flags").Value);
        var starts = Row(check, "Talk starts").SubItems!;
        Assert.Equal(StartNames, starts.Select(item => item.Name));
        Assert.Equal(StartValues, starts.Select(item => item.Value));
        Assert.DoesNotContain(check, row => row.Category == "Fields");

        var talker = Assert.Single(Row(Rows(records, Level5), "Talkers").SubItems!);
        Assert.Equal(("sr3", "FLAD 32 (seducer)", (uint?)0x21000000),
            (talker.Name, talker.Value, talker.LinkedFormId));
    }

    /// <summary>
    ///     An image's view: its decoded size, its size, frames and frame period (only for an animated image, alone or
    ///     in a list), its draw scale in Advanced, several images as a list, and what uses it: meshes with their
    ///     planes, levels by their sky sheet or drawn flats, each user once (L1 draws CLARENA.BSI on two flats).
    ///     GOLD.BSI, which no first match takes, has no user. Near misses: a frame period on a still image (WALL35, or
    ///     PANEL's first image in its list), L1 listed twice under CLARENA, GOLD.BSI used by ANVIL.
    /// </summary>
    [Fact]
    public void AnImage_ShowsItsImagesAndTheRecordsThatUseIt()
    {
        var records = Load();

        var wall = Rows(records, Wall35);
        Assert.Equal("58 bytes", Row(wall, "Decoded size").Value);
        Assert.Equal("4 x 2", Row(wall, "Image size").Value);
        Assert.DoesNotContain(wall, row => row.Name == "Frame period");
        Assert.Equal("256", Row(wall, "Draw scale", true).Value);
        var meshes = Row(wall, "Meshes").SubItems!;
        Assert.Equal(WallUsers, meshes.Select(item => item.Name));
        Assert.Equal(WallUses, meshes.Select(item => item.Value));
        Assert.Equal(WallUserIds, meshes.Select(item => item.LinkedFormId!.Value));

        var fire = Rows(records, Fire10);
        Assert.Equal("12", Row(fire, "Frames").Value);
        Assert.Equal("71 ms a frame", Row(fire, "Frame period").Value);

        Assert.Equal(("L5", "Sky sheet"), Pair(Assert.Single(Row(Rows(records, Sky1), "Levels").SubItems!)));
        Assert.Equal(("L1", "drawn flats: 2"), Pair(Assert.Single(Row(Rows(records, Clarena), "Levels").SubItems!)));
        Assert.DoesNotContain(Rows(records, Clarentv), row => row.Name is "Meshes" or "Levels");
        Assert.DoesNotContain(Rows(records, 0x23000002), row => row.Name is "Meshes" or "Levels");

        var panel = Rows(records, Panel);
        var images = Row(panel, "Images");
        Assert.Equal(2, images.TotalCount);
        Assert.Equal(PanelImages, images.SubItems!.Select(item => item.Value));
        Assert.DoesNotContain(panel, row => row.Category == "Fields");
    }

    /// <summary>
    ///     The kind line names the four types by game, and another game's record of the same signature keeps it. Near
    ///     miss: the kind keyed by signature alone.
    /// </summary>
    [Theory]
    [InlineData(BethesdaGame.Battlespire, "BMSH", "Mesh")]
    [InlineData(BethesdaGame.Battlespire, "BTXT", "Text")]
    [InlineData(BethesdaGame.Battlespire, "BLVL", "Level")]
    [InlineData(BethesdaGame.Battlespire, "BIMG", "Image")]
    [InlineData(BethesdaGame.Daggerfall, "BIMG", "BIMG")]
    public void TheKindLine_NamesBattlespireTypes(BethesdaGame game, string signature, string kind)
    {
        Assert.Equal(kind, RecordKindNames.For(signature, game));
    }

    private RecordCollection Load()
    {
        var data = Directory.CreateDirectory(Path.Combine(_root, "GAMEDATA")).FullName;
        File.WriteAllBytes(Path.Combine(data, "BSI.BSA"), Bsa(
            ("NOTE.TXT", Encoding.ASCII.GetBytes("not an image")),
            ("GOLD00.BSI", Image((2, 1, 1, 71, 256))),
            ("GOLD.BSI", Image((2, 1, 1, 71, 256))),
            ("WALL35.BSI", Image((4, 2, 1, 71, 256))),
            ("SKY1.BSI", Image((8, 8, 1, 71, 256))),
            ("CLARENA.BSI", Image((2, 1, 1, 71, 90))),
            ("CLARENTV.BSI", Image((3, 5, 1, 71, 90))),
            ("FIRE10.BSI", Image((2, 4, 12, 71, 256))),
            ("PANEL.BSI", Image((4, 2, 1, 71, 256), (2, 2, 3, 100, 128)))));
        File.WriteAllBytes(Path.Combine(data, "3D.BSA"), Bsa(
            ("ANVIL.3D", Triangles(Key("wall35"), Key("gold"), Key("wall35"), Key("hand00"), 0xFFFF297Eu)),
            ("ADR.TXT", Encoding.ASCII.GetBytes("8272")),
            ("7ARCH.3D", Triangles(Key("wall35")))));
        File.WriteAllBytes(Path.Combine(data, "ANVIL.3D"), Triangles(Key("wall35")));
        File.WriteAllBytes(Path.Combine(data, "BOX.3D"), Triangles(Key("fire10")));
        File.WriteAllBytes(Path.Combine(data, "3D.BS6"), Bsa(("ONLYBS6.3D", [1, 2, 3])));
        File.WriteAllBytes(Path.Combine(data, "BS6.BSA"), Bsa(
            ("ADR.TXT", Encoding.ASCII.GetBytes("8272")),
            ("L1.BS6", LevelOne()),
            ("L5.BS6", LevelFive())));
        File.WriteAllText(Path.Combine(data, "LEVELS.TXT"), LevelsTxt, Encoding.Latin1);
        File.WriteAllBytes(Path.Combine(data, "TXT.BSA"), Bsa(
            ("SR3T.TXT", Encoding.Latin1.GetBytes(SeducerTalk)),
            ("MG2_SPC.TXT", Encoding.Latin1.GetBytes(TwoItems)),
            ("PROSE.TXT", Encoding.Latin1.GetBytes("Where the waters rise.\r\n")),
            ("TF1T.TXT", Encoding.Latin1.GetBytes(FlagTalk)),
            ("SR3B.TXT", Encoding.Latin1.GetBytes(SeducerCheck))));

        var records = new RecordCollection { Game = BethesdaGame.Battlespire };
        BattlespireRecordSource.Populate(data, records, TestContext.Current.CancellationToken);
        return records;
    }

    /// <summary>
    ///     L1: five listed meshes, five placements (one outside the list), two lights, seven flats (two drawn, both
    ///     keyed CLAREN), WATR 50.
    /// </summary>
    private static byte[] LevelOne()
    {
        var level = new Bs6TestLevelBuilder { Water = 50 };
        foreach (var name in MeshListNames)
        {
            level.AddMesh(name);
        }

        level.AddObject(1, 0, (0, 0, 0), (0, 0, 0))
            .AddObject(2, 0, (1, 0, 0), (0, 0, 0))
            .AddObject(3, 2, (2, 0, 0), (0, 0, 0))
            .AddObject(4, 1, (3, 0, 0), (0, 0, 0))
            .AddObject(5, 9, (4, 0, 0), (0, 0, 0))
            .AddLight(10, (1, 2, 3), 30, 848)
            .AddLight(11, (-4, 5, -6), 12, 300)
            .AddFlat(20, "start", (-11, -61, -507))
            .AddFlat(21, "monster1", (1, 1, 1))
            .AddFlat(22, "MONSTER1", (2, 2, 2))
            .AddFlat(23, "clarentv", (2112, -43, 2687))
            .AddFlat(24, "restarX", (5, 5, 5))
            .AddFlat(25, "start", (9, 9, 9))
            .AddFlat(26, "clarena", (7, 7, 7));
        return level.Build();
    }

    /// <summary>
    ///     L5: one mesh placed once, a first start marker and a user marker a STRU record of kind 0x65 holding 0 chose;
    ///     WATR 91.
    /// </summary>
    private static byte[] LevelFive()
    {
        var level = new Bs6TestLevelBuilder { Water = 91 };
        level.AddMesh("anvil");
        level.AddObject(1, 0, (0, 0, 0), (0, 0, 0))
            .AddFlat(30, "start", (0, 0, 0))
            .AddFlatWithStruct(31, "user", (333, -23, 20828), Bs6StartMarker.RecordKind, Bs6TestLevelBuilder.Value(0))
            .AddFlatWithStruct(32, "seducer", (1, 2, 3), BattlespireTalkInstall.TalkerKind, "sr3\0"u8.ToArray());
        return level.Build();
    }

    /// <summary>A Battlespire mesh of one triangle per key over four points, in the order given.</summary>
    private static byte[] Triangles(params uint[] keys)
    {
        return XnGineMeshFixture.Build("v2.7",
            [(0, 0, 0), (256, 0, 0), (256, 0, 256), (0, 0, 256)],
            keys.Select(key => new XnGineMeshFixture.Plane(0, [(0, 0, 0), (1, 0, 0), (2, 0, 0)], (0, -256, 0), key))
                .ToList(),
            layout: XnGineMeshLayout.Battlespire);
    }

    private static uint Key(string stem)
    {
        return BattlespireTextureName.Encode(stem);
    }

    /// <summary>
    ///     A BSI file of one image per header (width, height, frames, frame period at BHDR +0x10, draw scale at +22):
    ///     BHDR then DATA each, then END; chunk lengths BIG-endian, BHDR fields little-endian.
    /// </summary>
    private static byte[] Image(params (int Width, int Height, int Frames, int Period, int Scale)[] images)
    {
        var file = new List<byte>();
        foreach (var (width, height, frames, period, scale) in images)
        {
            var header = new byte[26];
            BinaryPrimitives.WriteInt16LittleEndian(header.AsSpan(4), (short)width);
            BinaryPrimitives.WriteInt16LittleEndian(header.AsSpan(6), (short)height);
            BinaryPrimitives.WriteInt16LittleEndian(header.AsSpan(14), (short)frames);
            BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(16), (ushort)period);
            BinaryPrimitives.WriteInt16LittleEndian(header.AsSpan(22), (short)scale);
            file.AddRange(Chunk("BHDR", header));
            file.AddRange(Chunk("DATA", new byte[width * height * frames]));
        }

        file.AddRange(Chunk("END ", []));
        return [.. file];
    }

    private static byte[] Chunk(string tag, byte[] payload)
    {
        var header = new byte[8];
        Encoding.ASCII.GetBytes(tag).CopyTo(header, 0);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(4), (uint)payload.Length);
        return [.. header, .. payload];
    }

    /// <summary>
    ///     An XnGine name-record BSA: u16 count, u16 0x0100, the payloads stored, then 18-byte directory records.
    /// </summary>
    private static byte[] Bsa(params (string Name, byte[] Payload)[] entries)
    {
        var file = new List<byte>();
        file.AddRange(BitConverter.GetBytes((ushort)entries.Length));
        file.AddRange(BitConverter.GetBytes((ushort)0x0100));
        foreach (var (_, payload) in entries)
        {
            file.AddRange(payload);
        }

        foreach (var (name, payload) in entries)
        {
            var record = new byte[18];
            Encoding.ASCII.GetBytes(name).CopyTo(record, 0);
            BinaryPrimitives.WriteInt32LittleEndian(record.AsSpan(14), payload.Length);
            file.AddRange(record);
        }

        return [.. file];
    }

    private static List<uint> Ids(RecordCollection records, string type)
    {
        return records.GenericRecords.Where(record => record.RecordType == type).Select(record => record.FormId)
            .ToList();
    }

    private static List<EsmPropertyEntry> Rows(RecordCollection records, uint formId)
    {
        return Convert(records.GenericRecords.Single(record => record.FormId == formId), records);
    }

    private static List<EsmPropertyEntry> Convert(GenericEsmRecord record, RecordCollection records)
    {
        Assert.True(ClassicRecordViews.TryBuild(record, records, out var model));
        return RecordDetailPropertyAdapter.Convert(model!);
    }

    private static IEnumerable<EsmPropertyEntry> Visible(List<EsmPropertyEntry> rows)
    {
        return rows.Where(row => !row.IsAdvanced);
    }

    private static EsmPropertyEntry Row(List<EsmPropertyEntry> rows, string name, bool advanced = false)
    {
        return Assert.Single(rows, row => row.Name == name && row.IsAdvanced == advanced);
    }

    private static (string Name, string Value) Pair(EsmPropertyEntry item)
    {
        return (item.Name, item.Value);
    }
}
