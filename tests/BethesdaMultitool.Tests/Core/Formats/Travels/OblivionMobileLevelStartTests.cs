using BethesdaMultitool.Core.Formats.Travels.OblivionMobile;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Travels.OblivionMobileScriptBytes;

namespace BethesdaMultitool.Tests.Core.Formats.Travels;

/// <summary>
///     <see cref="OblivionMobileLevelStart" /> over synthetic scripts (<see cref="OblivionMobileScriptBytes" />) on a 4 x 3
///     level <c>lv.jtm</c> (W = 4 along i, H = 3 along j): the start walk through CALLs, the cell operands' order, the
///     regions and their label summaries, the names, the stops, the walk target, the player's revive. Every expected
///     byte offset, cell and text was derived by hand from the fixture bytes and the design's rules, and is printed by
///     the fixture mirror <c>TestOutput/mobile-20261111/OBL-MARKERS/stage/fixtures.py</c> from bytes it builds itself.
/// </summary>
public sealed class OblivionMobileLevelStartTests
{
    /// <summary><c>LOADMAP /lv.jtm /lv.cml</c>: 17 bytes.</summary>
    private static readonly byte[] Lv = LoadMap("/lv.jtm", "/lv.cml");

    /// <summary>A kind-6 (tile attribute) row: key 0 = 1, key 2 = 0x0032 (50 gold, BIG-endian u16); 8 bytes.</summary>
    private static readonly byte[] GoldRow = [0x1E, 0x06, 0x00, 0x01, 0x02, 0x00, 0x32, 0x1F];

    /// <summary>
    ///     A: labels 1 to 4 and kind-6 row 1 (gold 50). Label 1 (at 24): LOADMAP, CALL 2 (41), SPAWN slot 3 at (256, 128)
    ///     (43), RET (52). Label 2 (56): CALL 3, RET (58). Label 3 (62): PLACELOOT 1 2 1 (62), PLACELOOT 2 0 0 (66), RET
    ///     (70). Label 4 (74): SPAWN slot 5 (74), RET (83); no CALL reaches it. 84 bytes.
    /// </summary>
    private static readonly byte[] FixtureA = Build(
    [
        Chunk(1, [.. Lv, 0x17, 0x02, .. Spawn(0, 3, 1, 256, 128), 0x02]),
        Chunk(2, 0x17, 0x03, 0x02),
        Chunk(3, 0x31, 0x01, 0x02, 0x01, 0x31, 0x02, 0x00, 0x00, 0x02),
        Chunk(4, [.. Spawn(0, 5, 1, 64, 64), 0x02])
    ], GoldRow);

    /// <summary>
    ///     B: label 1 (at 16): LOADMAP, TRIGRECT 1 0 2 1 labels 5 6 7 (33), TRIGCELLCLR 2 1 (41), TRIGCELL 0 2 labels
    ///     5 255 255 (44), RET (50). Label 5: MSG inline "Hi". Label 6: MSGCLR. Label 7 (at 71): MSG inline "Go" (71),
    ///     LOADSCR /next.scr (79), RET (90). 91 bytes.
    /// </summary>
    private static readonly byte[] FixtureB = Build(
    [
        Chunk(1, [.. Lv, 0x32, 0x01, 0x00, 0x02, 0x01, 0x05, 0x06, 0x07, 0x1B, 0x02, 0x01, 0x10, 0x00, 0x02, 0x05, 0xFF,
            0xFF, 0x02]),
        Chunk(5, 0x27, 0x00, 0x02, 0x48, 0x69, 0x3C, 0x02, 0x00, 0x02),
        Chunk(6, 0x28, 0x02),
        Chunk(7, [0x27, 0x00, 0x02, 0x47, 0x6F, 0x3C, 0x02, 0x00, 0x1D, .. Text8("/next.scr"), 0x02])
    ]);

    /// <summary>
    ///     D: label 1 (at 7): LOADMAP, TRIGCELL 1 3 label 5 (24), TRIGCELL 3 3 label 5 (30), SPAWN slot 1 (36), RET (45).
    /// </summary>
    private static readonly byte[] FixtureD = Build(
    [
        Chunk(1, [.. Lv, 0x10, 0x01, 0x03, 0x05, 0x00, 0x00, 0x10, 0x03, 0x03, 0x05, 0x00, 0x00, .. Spawn(0, 1, 1, 0, 0),
            0x02])
    ]);

    /// <summary>
    ///     E: label 1 (at 7): LOADMAP, SPAWN lang 414 slot 1 (24), STATE0 (33), SPAWN inline "Bob" slot 2 at (128, 128)
    ///     (34), SPAWN lang 415 slot 3 (46), RET (55).
    /// </summary>
    private static readonly byte[] FixtureE = Build(
    [
        Chunk(1, [.. Lv, .. Spawn(0xF19E, 1, 1, 0, 0), 0x0C, .. Spawn(3, 2, 1, 128, 128, "Bob"),
            .. Spawn(0xF19F, 3, 1, 0, 0), 0x02])
    ]);

    /// <summary>F: label 1 (at 7): LOADMAP, SPAWN slot 2 template 2 (24), CALL 9 (33), SPAWN slot 4 (35), RET (44).</summary>
    private static readonly byte[] FixtureF = Build(
    [
        Chunk(1, [.. Lv, .. Spawn(0, 2, 2, 0, 0), 0x17, 0x09, .. Spawn(0, 4, 1, 0, 0), 0x02])
    ]);

    /// <summary>G: label 1 (at 7): LOADMAP, SPAWN slot 1 (24), GENLEVEL 1 2 3 (33), RET (37).</summary>
    private static readonly byte[] FixtureG = Build(
    [
        Chunk(1, [.. Lv, .. Spawn(0, 1, 1, 0, 0), 0x2F, 0x01, 0x02, 0x03, 0x02])
    ]);

    /// <summary>
    ///     H: label 1 (at 7): LOADMAP, SPAWN slot 1 at (256, 128) (24), STATE0 (33), MOVETO slot 1 to (384, 128) (34),
    ///     RET (40).
    /// </summary>
    private static readonly byte[] FixtureH = Build(
    [
        Chunk(1, [.. Lv, .. Spawn(0, 1, 1, 256, 128), 0x0C, 0x11, 0x01, 0x01, 0x80, 0x00, 0x80, 0x02])
    ]);

    /// <summary>I: label 1 (at 7): LOADMAP, TRIGRECT 3 0 3 3 labels 5 0 0 (24), RET (32). 33 bytes.</summary>
    private static readonly byte[] FixtureI = Build(
    [
        Chunk(1, [.. Lv, 0x32, 0x03, 0x00, 0x03, 0x03, 0x05, 0x00, 0x00, 0x02])
    ]);

    /// <summary>
    ///     J: label 1 (at 7): LOADMAP, SPAWN slot 0 at (256, 128) (24), SETRESPAWN 64 64 (33), DESPAWN 0 (38), RET (40).
    ///     41 bytes.
    /// </summary>
    private static readonly byte[] FixtureJ = Build(
    [
        Chunk(1, [.. Lv, .. Spawn(0, 0, 1, 256, 128), 0x47, 0x00, 0x40, 0x00, 0x40, 0x14, 0x00, 0x02])
    ]);

    /// <summary>B's first region after the clear: (2, 1) is gone.</summary>
    private static readonly (int I, int J)[] RegionBCells = [(1, 0), (1, 1), (2, 0)];

    /// <summary>I's region: the three cells written before the stop.</summary>
    private static readonly (int I, int J)[] RegionICells = [(3, 0), (3, 1), (3, 2)];

    /// <summary>H's only key: one MOVETO.</summary>
    private static readonly KeyValuePair<string, int>[] OneMoveTo = [new("MOVETO", 1)];

    /// <summary>
    ///     A: label 1 CALLs 2, which CALLs 3, whose two PLACELOOTs run before label 1's SPAWN; label 4 is never reached.
    ///     The pickups land at m = first * 3 + second: 7 is (2, 1), 0 is (0, 0). The template is startup.scr's.
    /// </summary>
    [Fact]
    public void CallChain_PlacesInExecutionOrder_AndSkipsUnreachedLabels()
    {
        var start = Read(FixtureA, "lv.jtm");

        Assert.Equal(OblivionMobileStartEnd.Return, start.End);
        Assert.Null(start.EndDetail);
        Assert.True(start.OnLevel);
        var actor = Assert.Single(start.Actors);
        Assert.Equal((byte)3, actor.Slot);
        Assert.Equal(new OblivionMobileStartSource(1, 43, "SPAWN", false), actor.Spawn);
        Assert.Equal(256, actor.X);
        Assert.Equal(128, actor.Y);
        Assert.Equal((byte)1, actor.Template);
        Assert.Equal("/oh_pc.cml", actor.SpriteSet);
        Assert.Equal(OblivionMobileTemplateSource.Startup, actor.TemplateSource);
        Assert.Null(actor.Moved);

        Assert.Equal(2, start.Pickups.Count);
        Assert.Equal(new OblivionMobileStartSource(3, 62, "PLACELOOT", false), start.Pickups[0].Source);
        Assert.Equal((2, 1), (start.Pickups[0].I, start.Pickups[0].J));
        Assert.Equal(0, start.Pickups[0].Occurrence);
        Assert.Equal(new OblivionMobileStartSource(3, 66, "PLACELOOT", false), start.Pickups[1].Source);
        Assert.Equal((0, 0), (start.Pickups[1].I, start.Pickups[1].J));
        Assert.Equal(0, start.Pickups[1].Occurrence);
        Assert.Empty(start.Regions);
        Assert.Null(start.Respawn);
        Assert.Empty(start.NotDrawn);
    }

    /// <summary>
    ///     A's pickups: item 1 is the script's kind-6 row 1, whose key 2 (a BIG-endian u16) is 50 gold and lang 38 "Gold";
    ///     item 2 has no row.
    /// </summary>
    [Fact]
    public void Pickup_GivesItsKindSixRow_AndNamesAMissingRow()
    {
        var start = Read(FixtureA, "lv.jtm");

        Assert.Equal((byte)1, start.Pickups[0].Item);
        Assert.Equal("50 Gold", start.Pickups[0].Gives);
        Assert.Equal((byte)2, start.Pickups[1].Item);
        Assert.Equal("item 2: this script defines no row 2", start.Pickups[1].Gives);
    }

    /// <summary>
    ///     B: the TRIGRECT sets (1, 0), (1, 1), (2, 0) and (2, 1); the TRIGCELLCLR removes (2, 1), so the region is
    ///     incomplete; the TRIGCELL's region is one complete cell.
    /// </summary>
    [Fact]
    public void RegionClearedBeforeReturn_KeepsOnlyItsSurvivingCells()
    {
        var start = Read(FixtureB, "lv.jtm");

        Assert.Equal(2, start.Regions.Count);
        var rectangle = start.Regions[0];
        Assert.Equal(new OblivionMobileStartSource(1, 33, "TRIGRECT", false), rectangle.Source);
        Assert.Equal((byte)1, rectangle.FirstFrom);
        Assert.Equal((byte)0, rectangle.SecondFrom);
        Assert.Equal((byte)2, rectangle.FirstTo);
        Assert.Equal((byte)1, rectangle.SecondTo);
        Assert.Equal(RegionBCells, rectangle.Cells);
        Assert.False(rectangle.Complete);
        var cell = start.Regions[1];
        Assert.Equal(44, cell.Source.Offset);
        Assert.True(cell.Complete);
    }

    /// <summary>
    ///     B's TRIGCELL 0 2 writes m = 0 * 3 + 2, cell (0, 2): the first operand runs along the width (column i), the
    ///     second along the height (row j). Swapped operands would give (2, 0).
    /// </summary>
    [Fact]
    public void CellOperands_AreFirstAlongWidthThenSecondAlongHeight()
    {
        var start = Read(FixtureB, "lv.jtm");

        Assert.Equal((0, 2), Assert.Single(start.Regions[1].Cells));
    }

    /// <summary>
    ///     B's labels: 5 shows the inline "Hi", 6 clears the message, 7 shows "Go" and then loads next.scr, which makes the
    ///     first region an exit; the LOADSCR part comes first although its instruction runs second, and RET is not
    ///     counted; 255 is its number; a label the script lacks says so.
    /// </summary>
    [Fact]
    public void LabelSummaries_SayWhatEachLabelDoes()
    {
        var script = OblivionMobileScript.Parse(FixtureB, "b.scr");
        var start = OblivionMobileLevelStart.Read(script, "lv.jtm", 4, 3, Startup(), Lang);

        var rectangle = start.Regions[0];
        Assert.Equal("shows \"Hi\"; 1 instruction", rectangle.Enter.Text);
        Assert.Equal("Hi", rectangle.Enter.FirstMessage);
        Assert.Null(rectangle.Enter.LoadsScript);
        Assert.Equal("clears the message; 1 instruction", rectangle.Leave.Text);
        Assert.Null(rectangle.Leave.FirstMessage);
        Assert.Equal("loads next.scr; shows \"Go\"; 2 instructions", rectangle.Action.Text);
        Assert.Equal("next.scr", rectangle.Action.LoadsScript);
        Assert.Equal("next.scr", rectangle.ExitScript);
        Assert.Equal("255", start.Regions[1].Leave.Text);
        Assert.Equal("255", start.Regions[1].Action.Text);
        Assert.Null(start.Regions[1].ExitScript);
        Assert.Equal("label 8 is not in the script", OblivionMobileLevelStart.DescribeLabel(script, 8, Lang).Text);
    }

    /// <summary>
    ///     An action label can load another script only through 127. Label 128 retains its source summary but cannot
    ///     make the region an exit, because the action key never selects it.
    /// </summary>
    /// <param name="actionLabel">The action label at the runtime boundary.</param>
    /// <param name="isExit">Whether the action key can reach its LOADSCR.</param>
    [Theory]
    [InlineData(127, true)]
    [InlineData(128, false)]
    public void ActionLabelBoundary_OnlyRunnableLabelMakesAnExit(byte actionLabel, bool isExit)
    {
        var bytes = Build(
        [
            Chunk(1, [.. Lv, 0x10, 0x00, 0x00, 0x00, 0x00, actionLabel, 0x02]),
            Chunk(actionLabel, [0x1D, .. Text8("/next.scr"), 0x02])
        ]);

        var region = Assert.Single(Read(bytes, "lv.jtm").Regions);

        Assert.Equal(actionLabel, region.Action.Label);
        Assert.Equal("next.scr", region.Action.LoadsScript);
        Assert.Equal("loads next.scr; 1 instruction", region.Action.Text);
        Assert.Null(region.Enter.LoadsScript);
        Assert.Null(region.Leave.LoadsScript);
        Assert.Equal(isExit ? "next.scr" : null, region.ExitScript);
    }

    /// <summary>
    ///     E: a lang id resolves through the table in force (414 "Champion"); an inline name keeps its length and text; an
    ///     unresolved id keeps the id and no text. The SPAWNs after STATE0 say so.
    /// </summary>
    [Fact]
    public void SpawnNames_ResolveLangIdsAndInlineText()
    {
        var start = Read(FixtureE, "lv.jtm");

        Assert.Equal(3, start.Actors.Count);
        Assert.Equal(new OblivionMobileStartName(OblivionMobileOperandKind.LangId, 414, "Champion"), start.Actors[0].Name);
        Assert.Equal(new OblivionMobileStartSource(1, 24, "SPAWN", false), start.Actors[0].Spawn);
        Assert.Equal(new OblivionMobileStartName(OblivionMobileOperandKind.InlineText, 3, "Bob"), start.Actors[1].Name);
        Assert.Equal(new OblivionMobileStartSource(1, 34, "SPAWN", true), start.Actors[1].Spawn);
        Assert.Equal(new OblivionMobileStartName(OblivionMobileOperandKind.LangId, 415, null), start.Actors[2].Name);
        Assert.Equal(new OblivionMobileStartSource(1, 46, "SPAWN", true), start.Actors[2].Spawn);
    }

    /// <summary>
    ///     F: CALL 9 names a label the script lacks: the walk stops there, keeping what it placed before (slot 2, whose
    ///     template 2 no script defines) and placing nothing after (slot 4).
    /// </summary>
    [Fact]
    public void CallToAMissingLabel_StopsTheWalk()
    {
        var start = Read(FixtureF, "lv.jtm");

        Assert.Equal(OblivionMobileStartEnd.Stopped, start.End);
        Assert.Equal("CALL to label 9, which the script lacks", start.EndDetail);
        var actor = Assert.Single(start.Actors);
        Assert.Equal((byte)2, actor.Slot);
        Assert.Equal((byte)2, actor.Template);
        Assert.Null(actor.SpriteSet);
        Assert.Equal(OblivionMobileTemplateSource.Undefined, actor.TemplateSource);
    }

    /// <summary>
    ///     D: TRIGCELL 1 3 on a level 3 high writes m = 1 * 3 + 3 = 6, cell (2, 0), as the engine's unchecked index does
    ///     (the second operand wraps into the next column), and the region is incomplete (its second operand is past the
    ///     rows); TRIGCELL 3 3 writes m = 12, past the 12 cells, and the walk stops before the SPAWN.
    /// </summary>
    [Fact]
    public void SecondOperandPastTheRow_WrapsLikeTheEngine()
    {
        var start = Read(FixtureD, "lv.jtm");

        var region = Assert.Single(start.Regions);
        Assert.Equal(24, region.Source.Offset);
        Assert.Equal((2, 0), Assert.Single(region.Cells));
        Assert.False(region.Complete);
        Assert.Equal("label 5 is not in the script", region.Enter.Text);
        Assert.Equal(OblivionMobileStartEnd.Stopped, start.End);
        Assert.Equal("TRIGCELL at byte 30 writes cell (3, 3), past the level's 12 cells", start.EndDetail);
        Assert.Empty(start.Actors);
    }

    /// <summary>
    ///     I: TRIGRECT 3 0 3 3 writes m = 9, 10 and 11, cells (3, 0), (3, 1) and (3, 2), then reaches m = 12, past the 12
    ///     cells: the walk stops there and the region keeps the three cells it wrote, incomplete (its span is four cells
    ///     and its second operand runs past the rows).
    /// </summary>
    [Fact]
    public void RectanglePastTheLevel_StopsAndKeepsTheCellsItWrote()
    {
        var start = Read(FixtureI, "lv.jtm");

        Assert.Equal(OblivionMobileStartEnd.Stopped, start.End);
        Assert.Equal("TRIGRECT at byte 24 writes cell (3, 3), past the level's 12 cells", start.EndDetail);
        var region = Assert.Single(start.Regions);
        Assert.Equal(new OblivionMobileStartSource(1, 24, "TRIGRECT", false), region.Source);
        Assert.Equal(RegionICells, region.Cells);
        Assert.False(region.Complete);
        Assert.Equal((byte)3, region.SecondTo);
    }

    /// <summary>
    ///     J: DESPAWN of slot 0 after a SETRESPAWN revives the player at the respawn point (64, 64), and the DESPAWN is
    ///     what moved it; the actor keeps its SPAWN as its source.
    /// </summary>
    [Fact]
    public void DespawnOfThePlayer_RevivesItAtTheRespawnPoint()
    {
        var start = Read(FixtureJ, "lv.jtm");

        var player = Assert.Single(start.Actors);
        Assert.Equal((byte)0, player.Slot);
        Assert.Equal(new OblivionMobileStartSource(1, 24, "SPAWN", false), player.Spawn);
        Assert.Equal(64, player.X);
        Assert.Equal(64, player.Y);
        Assert.Equal(new OblivionMobileStartSource(1, 38, "DESPAWN", false), player.Moved);
        Assert.Null(player.WalkTarget);
        Assert.NotNull(start.Respawn);
        Assert.Equal(33, start.Respawn.Source.Offset);
        Assert.Empty(start.NotDrawn);
    }

    /// <summary>
    ///     H: the MOVETO after STATE0 gives the actor a walk target; the actor stays where its SPAWN placed it, and the
    ///     MOVETO is counted as not drawn.
    /// </summary>
    [Fact]
    public void WalkTarget_IsAFactOfTheActor_NotItsPosition()
    {
        var start = Read(FixtureH, "lv.jtm");

        var actor = Assert.Single(start.Actors);
        Assert.Equal((byte)1, actor.Slot);
        Assert.Equal(256, actor.X);
        Assert.Equal(128, actor.Y);
        Assert.Null(actor.Moved);
        Assert.Equal(
            new OblivionMobileStartPoint(new OblivionMobileStartSource(1, 34, "MOVETO", true), 384, 128),
            actor.WalkTarget);
        Assert.Equal(OneMoveTo, start.NotDrawn);
    }

    /// <summary>
    ///     G runs GENLEVEL after its LOADMAP: the level is random and nothing is placed on the <c>.jtm</c>. A read for
    ///     another level than the one A loads places nothing either.
    /// </summary>
    [Fact]
    public void GeneratedOrAnotherLevel_PlacesNothing()
    {
        var generated = Read(FixtureG, "lv.jtm");
        Assert.True(generated.Generated);
        Assert.False(generated.OnLevel);
        Assert.False(generated.PlacesAnything);
        Assert.Empty(generated.Actors);

        var other = Read(FixtureA, "other.jtm");
        Assert.False(other.OnLevel);
        Assert.False(other.PlacesAnything);
        Assert.Equal(OblivionMobileStartEnd.Return, other.End);
    }

    private static OblivionMobileLevelStart Read(byte[] bytes, string tileMap)
    {
        return OblivionMobileLevelStart.Read(OblivionMobileScript.Parse(bytes, "fixture.scr"), tileMap, 4, 3,
            Startup(), Lang);
    }
}
