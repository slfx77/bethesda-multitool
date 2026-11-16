using System.Globalization;
using BethesdaMultitool.Core.Formats.Travels;
using BethesdaMultitool.Core.Formats.Travels.Generation;
using BethesdaMultitool.Core.Formats.Travels.View;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Worlds.Travels;
using BethesdaMultitool.Tests.Core.Formats.Travels.Generation;
using BethesdaMultitool.Tests.Core.Worlds.Travels;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Travels.View.TravelsObjectTestPictures;

namespace BethesdaMultitool.Tests.Core.Formats.Travels.View;

/// <summary>
///     The object layer of the view over synthetic windows: which objects the slots take, which pictures and points
///     they are drawn with, the order of the draws and the report's entries. The walls are composed by the committed
///     compositor from <see cref="TravelsViewTestPictures.For" />; the object pictures are handed in directly.
/// </summary>
/// <remarks>
///     <para>
///         <b>Expected values.</b> Every slot, picture, point and pixel below was worked out by hand from TRAVELS-3D
///         S6-slots-dawnstar 2 to 9 and S6-slots-stormhold 2 to 9 (the scenes named per test) and the pattern of
///         <see cref="TravelsObjectTestPictures" />: pixel (u, v) of a picture is (u, v, tag, 255), transparent where
///         (u + 2 v) mod 7 is 3. None was computed by the code under test.
///     </para>
/// </remarks>
public sealed class TravelsViewObjectPassTests
{
    private const byte ChestMidTag = 30;
    private const byte ChestFarTag = 31;
    private const byte ChestNearTag = 32;
    private const byte BanditMidTag = 33;

    private const string NewGameHeader =
        "Objects as a new game places them, drawn from the game's own pictures by the written slot rules; in play " +
        "monsters move and chests can be emptied. The object slots were compared with the running game only in " +
        "captures of one Dawnstar monster: a figure 36 x 96 at (62, 38), the middle slot's position, and, with the " +
        "monster in the cell ahead, a figure from (43, 48) down to row 155, the near figure's place:";

    private static readonly IReadOnlyList<(int Id, TravelsEdge Edge, sbyte Neighbor)> NoLinks = [];

    private static readonly IReadOnlyList<(int X, int Y, TravelsCellBits Value)> NoCells = [];

    // S6-slots-dawnstar 9.1: the corridor north from (10, 10).
    private static readonly IReadOnlyList<(int X, int Y)> NorthCorridor = [(10, 10), (10, 9), (10, 8), (10, 7)];

    // S6-slots-dawnstar 9.2: rock at (9, 9) only.
    private static readonly IReadOnlyList<(int X, int Y, TravelsCellBits Value)> RockLeftAhead =
        [(9, 9, TravelsCellBits.Rock)];

    // S6-slots-stormhold scene 2: the cells open around (10, 10) facing east.
    private static readonly IReadOnlyList<(int X, int Y)> SceneTwoOpen =
        [(10, 10), (11, 10), (12, 10), (13, 10), (11, 9), (13, 9)];

    // S6-slots-stormhold scene 6: rock at (10, 7) only, the slot 10 cell from (10, 10) facing north.
    private static readonly IReadOnlyList<(int X, int Y, TravelsCellBits Value)> RockFarAhead =
        [(10, 7, TravelsCellBits.Rock)];

    private static readonly string[] ChestNearOnly = ["chestnearclosed.png"];

    private static readonly string[] UndeadBodyOnly = ["undeadbodyf3.cus"];

    private static readonly TravelsObjectPictures ChestPictures = new(
    [
        TravelsObjectTestPictures.Picture("chestmidclosed.png", 27, 23, ChestMidTag),
        TravelsObjectTestPictures.Picture("chestfarclosed.png", 13, 11, ChestFarTag),
        TravelsObjectTestPictures.Picture("chestnearclosed.png", 40, 30, ChestNearTag)
    ]);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>
    ///     S6-slots-dawnstar 9.1: (10, 10) facing north, the corridor (10, 9) to (10, 7) open, the rest rock; a chest at
    ///     (10, 8) lands in slot 5 and is <c>chestmidclosed.png</c> (27 x 23) whole at (68, 97) (S6-slots-dawnstar 5.4):
    ///     canvas (68, 97) is the picture's (0, 0); (69, 98) is its (1, 1), transparent ((1 + 2) mod 7 = 3), so the
    ///     walls' pixel; (94, 119) its (26, 22), opaque ((26 + 44) mod 7 = 0); (95, 119) and (94, 120) lie outside the
    ///     picture (x 68 to 94, y 97 to 119). Far variant: the chest at (10, 7), slot 10 (slots 1 and 5 open, so no rule
    ///     hides it), is <c>chestfarclosed.png</c> at (84, 87). Control (S6-slots-stormhold M17's kind, the distance
    ///     index reversed): the far slot would draw <c>chestnearclosed.png</c> and canvas (84, 87) would carry tag 32.
    /// </summary>
    [Fact]
    public void Dawnstar_AChestTwoAhead_IsTheMidPictureAt68_97()
    {
        var grid = TravelsViewTestWorlds.RockExcept(35, NorthCorridor);
        Func<int, int, TravelsCellBits> sample = (x, y) => grid[x, y];
        var walls = Walls(TravelsViewGame.Dawnstar, sample, 2, 10, 10, 1);

        var plan = TravelsViewObjectPass.Plan(TravelsViewGame.Dawnstar, Objects(2, [], [Chest(10, 8)]), sample, 2,
            10, 10, 1);
        var drawn = TravelsViewObjectPass.Draw(walls, plan, ChestPictures).Rgba;

        Assert.Equal(Expected(0, 0, ChestMidTag), Pixel(drawn, 68, 97));
        Assert.Equal(Pixel(walls.Rgba, 69, 98), Pixel(drawn, 69, 98));
        Assert.Equal(Expected(26, 22, ChestMidTag),
            Pixel(drawn, 94, 119));
        Assert.Equal(Pixel(walls.Rgba, 95, 119),
            Pixel(drawn, 95, 119));
        Assert.Equal(Pixel(walls.Rgba, 94, 120),
            Pixel(drawn, 94, 120));
        var lines = TravelsViewReport.Lines(walls, plan);
        Assert.Equal(NewGameHeader, lines[13]);
        Assert.Equal("- slot 5 (L 0, F 2): chest at cell (10, 8): chestmidclosed.png at (68, 97).", lines[14]);

        var far = TravelsViewObjectPass.Plan(TravelsViewGame.Dawnstar, Objects(2, [], [Chest(10, 7)]), sample, 2, 10,
            10, 1);
        var farDraw = Assert.Single(far.Draws);
        Assert.Equal(10, farDraw.Slot);
        Assert.Equal(Expected(0, 0, ChestFarTag),
            Pixel(TravelsViewObjectPass.Draw(walls, far, ChestPictures).Rgba, 84, 87));
    }

    /// <summary>
    ///     S6-slots-dawnstar 9.2 with a type-2 monster: (10, 10) facing north, rock at (9, 9) only, so R0 hides slots 4,
    ///     8 and 9; a chest at (9, 8) (slot 4) is refused; the monster at (10, 8) (slot 5) is <c>ban_male_mid.png</c>
    ///     36 x 96 whole at (62, 38) (S6-slots-dawnstar 5.3, 5.4; the running game drew a figure of this size at this place: Measured,
    ///     emulator/COMPARE-MAP.md section 3): canvas (62, 38) is its
    ///     (0, 0); (97, 133) its (35, 95), opaque ((35 + 190) mod 7 = 1); (98, 38) is the walls'. Variant: a chest on the monster's cell too draws the monster (the first
    ///     offer wins). Controls: with the lateral positive to the left (S6-slots-dawnstar mutation 5) the chest at
    ///     (9, 8) would land in slot 6, which R0 does not hide, at (125, 97); with chests offered first (mutation 2) the
    ///     shared cell would show the chest.
    /// </summary>
    [Fact]
    public void Dawnstar_AMonsterTwoAhead_IsTheBanditMidAt62_38()
    {
        var grid = TravelsViewTestWorlds.Grid(35, TravelsCellBits.Open, RockLeftAhead);
        Func<int, int, TravelsCellBits> sample = (x, y) => grid[x, y];
        var walls = Walls(TravelsViewGame.Dawnstar, sample, 2, 10, 10, 1);
        var pictures = new TravelsObjectPictures(
        [
            TravelsObjectTestPictures.Picture("ban_male_mid.png", 36, 96, BanditMidTag)
        ]);

        var plan = TravelsViewObjectPass.Plan(TravelsViewGame.Dawnstar,
            Objects(2, [Monster(10, 8, 2)], [Chest(9, 8)]), sample, 2, 10, 10, 1);
        var draw = Assert.Single(plan.Draws);
        Assert.Equal(5, draw.Slot);
        var drawn = TravelsViewObjectPass.Draw(walls, plan, pictures).Rgba;

        Assert.Equal(Expected(0, 0, BanditMidTag),
            Pixel(drawn, 62, 38));
        Assert.Equal(Expected(35, 95, BanditMidTag),
            Pixel(drawn, 97, 133));
        Assert.Equal(Pixel(walls.Rgba, 98, 38), Pixel(drawn, 98, 38));
        Assert.Equal("- slot 5 (L 0, F 2): monster type 2 (M2) at cell (10, 8): ban_male_mid.png at (62, 38).",
            TravelsViewReport.Lines(walls, plan)[14]);

        var shared = TravelsViewObjectPass.Plan(TravelsViewGame.Dawnstar,
            Objects(2, [Monster(10, 8, 2)], [Chest(10, 8)]), sample, 2, 10, 10, 1);
        Assert.Equal(TravelsSlotKind.Monster, Assert.Single(shared.Draws).Object.Kind);
    }

    /// <summary>
    ///     A type-12 monster at (10, 8), slot 5, is named and not drawn (S6-slots-dawnstar 11.1): canvas (62, 38) stays
    ///     the walls'; its entry is followed by the stop line, once, because a later slot entry follows (a chest at
    ///     (10, 9), slot 1, drawn after slot 5: <c>chestnearclosed.png</c> at (60, 110)); the plan reads no troll
    ///     picture. Control: drawing the type as its mid picture (<c>trollmid.png</c>, S6-slots-dawnstar 5.3) would
    ///     change canvas (62, 38).
    /// </summary>
    [Fact]
    public void Dawnstar_TypesElevenToForty_AreNamedNotDrawn()
    {
        var grid = TravelsViewTestWorlds.Grid(35, TravelsCellBits.Open, NoCells);
        Func<int, int, TravelsCellBits> sample = (x, y) => grid[x, y];
        var walls = Walls(TravelsViewGame.Dawnstar, sample, 2, 10, 10, 1);

        var plan = TravelsViewObjectPass.Plan(TravelsViewGame.Dawnstar,
            Objects(2, [Monster(10, 8, 12)], [Chest(10, 9)]), sample, 2, 10, 10, 1);
        var drawn = TravelsViewObjectPass.Draw(walls, plan, ChestPictures).Rgba;

        Assert.Equal(ChestNearOnly, plan.PictureNames);
        Assert.Equal(Pixel(walls.Rgba, 62, 38), Pixel(drawn, 62, 38));
        var lines = TravelsViewReport.Lines(walls, plan);
        Assert.Equal(
            "- slot 5 (L 0, F 2): monster type 12 (M12) at cell (10, 8) is not drawn: the game's picture loader loads " +
            "the troll and ice pictures crosswise to the drawing (S6-slots-dawnstar 11.1), so whether the game draws " +
            "this type is not settled.", lines[14]);
        Assert.Equal(
            "- the slots after it are drawn as if the game had drawn this monster; if the game fails on its picture, " +
            "it draws none of them (S6-slots-dawnstar 4 step 3, not settled).", lines[15]);
        Assert.Equal("- slot 1 (L 0, F 1): chest at cell (10, 9): chestnearclosed.png at (60, 110).", lines[16]);
    }

    /// <summary>
    ///     A type-5 monster at (10, 9), slot 1, composed (S6-slots-dawnstar 6.3 row 0, 6.4 type 5: body frame 0, head
    ///     frame 2; 6.5: parts A, B and C): <c>ban_male_body.png</c> 144 x 108 frame 0 of 2 (72 wide) at (43, 48):
    ///     canvas (43, 48) is its (0, 0) and (114, 48) its (71, 0), opaque (71 mod 7 = 1), and (115, 48) the walls';
    ///     <c>ban_male_heads.png</c> 72 x 24 frame 2 of 3 (columns 48 to 71) at (66, 55): canvas (66, 55) is its (48, 0)
    ///     (48 mod 7 = 6); then the gloves at (43, 112), the neck at (61, 75) and the mask (21 x 11, no transparent pixel)
    ///     at (67, 67): canvas (67, 67) is the mask's (0, 0). Controls: a frame width of the whole picture
    ///     (S6-slots-dawnstar mutation 6) would draw body column 72 at (115, 48); head frame 0 would give the heads'
    ///     (0, 0) at (66, 55).
    /// </summary>
    [Fact]
    public void Dawnstar_TheNearBandit_IsComposed()
    {
        var grid = TravelsViewTestWorlds.Grid(35, TravelsCellBits.Open, NoCells);
        Func<int, int, TravelsCellBits> sample = (x, y) => grid[x, y];
        var walls = Walls(TravelsViewGame.Dawnstar, sample, 2, 10, 10, 1);
        var pictures = new TravelsObjectPictures(
        [
            TravelsObjectTestPictures.Picture("ban_male_body.png", 144, 108, 34),
            TravelsObjectTestPictures.Picture("ban_male_heads.png", 72, 24, 35),
            TravelsObjectTestPictures.Picture("ban_male_gloves.png", 73, 44, 36),
            TravelsObjectTestPictures.Picture("ban_male_neck.png", 31, 21, 37),
            TravelsObjectTestPictures.Opaque("ban_male_mask.png", 21, 11, 38)
        ]);

        var plan = TravelsViewObjectPass.Plan(TravelsViewGame.Dawnstar, Objects(2, [Monster(10, 9, 5)], []), sample,
            2, 10, 10, 1);
        var drawn = TravelsViewObjectPass.Draw(walls, plan, pictures).Rgba;

        Assert.Equal(Expected(0, 0, 34), Pixel(drawn, 43, 48));
        Assert.Equal(Expected(71, 0, 34), Pixel(drawn, 114, 48));
        Assert.Equal(Pixel(walls.Rgba, 115, 48),
            Pixel(drawn, 115, 48));
        Assert.Equal(Expected(48, 0, 35), Pixel(drawn, 66, 55));
        Assert.Equal(Expected(0, 0, 38), Pixel(drawn, 67, 67));
        Assert.Equal(
            "- slot 1 (L 0, F 1): monster type 5 (M5) at cell (10, 9): ban_male_body.png frame 0 of 2 at (43, 48); " +
            "ban_male_heads.png frame 2 of 3 at (66, 55); ban_male_gloves.png at (43, 112); ban_male_neck.png at " +
            "(61, 75); ban_male_mask.png at (67, 67).", TravelsViewReport.Lines(walls, plan)[14]);
    }

    /// <summary>
    ///     The town's arrival cell (13, 6) facing west (S6-slots-dawnstar 9.5): the cell ahead (12, 6) has bit 32 and is
    ///     Eustacia's (people row 4), drawn as type 8 with head frame 1 (S6-slots-dawnstar 7.2): body frame 0 of 2 of
    ///     <c>ban_fem_body.png</c> at (43, 49), head frame 1 of 3 of <c>ban_fem_heads.png</c> at (61, 57), the gloves at
    ///     (43, 129) (6.3 row 1, 6.5 type 8: part C). Test pictures of the retail sizes (Measured:
    ///     TRAVELS-3D/measure/pictures-dawnstar.tsv lines 4, 7 and 6: 102 x 108, 72 x 24, 52 x 28). Canvas (43, 49) is
    ///     the body's (0, 0); (61, 57) is the heads' (24, 0), transparent (24 mod 7 = 3), so the body's (18, 8), opaque
    ///     ((18 + 16) mod 7 = 6); (43, 129) is the gloves' (0, 0). Her name in slot 1 draws nothing in the object pass,
    ///     and no other town person stands in a slot (Jakar's at (12, 8) is at (-2, 1)), so the report has one entry: 29
    ///     lines. Control (S6-slots-dawnstar mutation 7, the head override ignored): head frame 2 would give the heads'
    ///     (48, 0) at (61, 57).
    /// </summary>
    [Fact]
    public void Dawnstar_EustaciaAhead_FromTheTownArrival()
    {
        var graph = TravelsWorldTestData.Graph();
        var interiors = TravelsWorldInteriors.Build(TravelsWorldGame.Dawnstar, graph, Token);
        var objects = TravelsWorldObjects.Build(TravelsWorldGame.Dawnstar, graph, interiors, null, Token).Map(1);
        var sampler = new TravelsCellSampler(BethesdaGame.Dawnstar, graph,
            [.. interiors.Maps.Select(static map => map.Grid!)]);
        Func<int, int, TravelsCellBits> sample = (x, y) => sampler.Sample(1, x, y);
        var walls = Walls(TravelsViewGame.Dawnstar, sample, 1, 13, 6, 4);
        var pictures = new TravelsObjectPictures(
        [
            TravelsObjectTestPictures.Picture("ban_fem_body.png", 102, 108, 40),
            TravelsObjectTestPictures.Picture("ban_fem_heads.png", 72, 24, 41),
            TravelsObjectTestPictures.Picture("ban_fem_gloves.png", 52, 28, 42)
        ]);

        var plan = TravelsViewObjectPass.Plan(TravelsViewGame.Dawnstar, objects, sample, 1, 13, 6, 4);
        Assert.Equal(TravelsObjectDraw.AheadSlot, Assert.Single(plan.Draws).Slot);
        var drawn = TravelsViewObjectPass.Draw(walls, plan, pictures).Rgba;

        Assert.Equal(Expected(0, 0, 40), Pixel(drawn, 43, 49));
        Assert.Equal(Expected(18, 8, 40), Pixel(drawn, 61, 57));
        Assert.Equal(Expected(0, 0, 42), Pixel(drawn, 43, 129));
        var lines = TravelsViewReport.Lines(walls, plan);
        Assert.Equal(29, lines.Length);
        Assert.Equal(NewGameHeader, lines[13]);
        Assert.Equal(
            "- the person ahead (L 0, F 1): Eustacia at cell (12, 6), drawn as monster type 8 with head frame 1: " +
            "ban_fem_body.png frame 0 of 2 at (43, 49); ban_fem_heads.png frame 1 of 3 at (61, 57); ban_fem_gloves.png " +
            "at (43, 129).", lines[14]);
    }

    /// <summary>
    ///     S6-slots-stormhold scene 2: (10, 10) facing east, open (11, 10), (12, 10), (13, 10), (11, 9), (13, 9). M1, type
    ///     13 at (12, 10), is (0, 2), slot 5, guard slot 1 empty: written, drawn in the monster pass as
    ///     <c>overseermidcf.cus</c> whole at (62, 38) (S6-slots-stormhold 5.1, 5.3): canvas (62, 38) is its (0, 0). M2,
    ///     type 3 at (13, 9), is (-1, 3), slot 9, whose guard slot 4 ((12, 9)) is rock: refused, so one draw. Control
    ///     (S6-slots-stormhold M6, the guard of slot 9 without slot 4): M2 would be drawn as
    ///     <c>trainer_male_far.cus</c> at (44, 44). R4 also hides slot 9 here, so this scene does not tell the guarded
    ///     write from Dawnstar's empty-only offer: <see cref="Stormhold_SceneSix_TheGuardRefusesWhatDawnstarDraws" />
    ///     does.
    /// </summary>
    [Fact]
    public void Stormhold_SceneTwo_GuardSlotFourRefusesSlotNine()
    {
        var grid = TravelsViewTestWorlds.RockExcept(35, SceneTwoOpen);
        Func<int, int, TravelsCellBits> sample = (x, y) => grid[x, y];
        var walls = Walls(TravelsViewGame.Stormhold, sample, 2, 10, 10, 2);
        var pictures = new TravelsObjectPictures(
        [
            TravelsObjectTestPictures.Picture("overseermidcf.cus", 30, 60, 50)
        ]);

        var plan = TravelsViewObjectPass.Plan(TravelsViewGame.Stormhold,
            Objects(2, [Monster(12, 10, 13), Monster(13, 9, 3)], []), sample, 2, 10, 10, 2);
        var draw = Assert.Single(plan.Draws);
        Assert.Equal(5, draw.Slot);

        Assert.Equal(Expected(0, 0, 50),
            Pixel(TravelsViewObjectPass.Draw(walls, plan, pictures).Rgba, 62, 38));
        Assert.Equal("- slot 5 (L 0, F 2): monster type 13 (M13) at cell (12, 10): overseermidcf.cus at (62, 38).",
            TravelsViewReport.Lines(walls, plan)[14]);
    }

    /// <summary>
    ///     S6-slots-stormhold scene 6 and difference D3: (10, 10) facing north, every cell open except (10, 7), the slot
    ///     10 cell (0, 3), rock; a chest at (8, 7), (-2, 3), slot 8. The hiding pass leaves slot 8 empty (R10 hides 9 and
    ///     11 after R9 ran; R11 hides 12). Stormhold's guard of slot 8 (0, 1, 3, 4, 9) meets the hidden slot 9: refused,
    ///     nothing drawn. Dawnstar stores it (the slot is empty) and draws <c>chestfarclosed.png</c> at (10, 87)
    ///     (S6-slots-dawnstar 9.4, 5.4). Controls: Stormhold with Dawnstar's empty-only offer (D1) draws the chest at
    ///     (10, 87); Dawnstar with Stormhold's guard draws nothing.
    /// </summary>
    [Fact]
    public void Stormhold_SceneSix_TheGuardRefusesWhatDawnstarDraws()
    {
        var grid = TravelsViewTestWorlds.Grid(35, TravelsCellBits.Open, RockFarAhead);
        Func<int, int, TravelsCellBits> sample = (x, y) => grid[x, y];

        var stormhold = TravelsViewObjectPass.Plan(TravelsViewGame.Stormhold, Objects(2, [], [Chest(8, 7)]), sample,
            2, 10, 10, 1);
        var dawnstar = TravelsViewObjectPass.Plan(TravelsViewGame.Dawnstar, Objects(2, [], [Chest(8, 7)]), sample, 2,
            10, 10, 1);

        Assert.Empty(stormhold.Draws);
        var draw = Assert.Single(dawnstar.Draws);
        Assert.Equal(8, draw.Slot);
        Assert.Equal(new TravelsObjectPart("chestfarclosed.png", 0, 1, 10, 87, false, false),
            Assert.Single(draw.Parts));
    }

    /// <summary>
    ///     S6-slots-stormhold 2.3: a chest and a monster on one cell, (10, 8) from (10, 10) facing north, every cell
    ///     open: slot 5. The chest is written first, then the type-1 monster replaces it (guard slot 1 empty), so the floor
    ///     pass draws nothing and the monster pass draws <c>trainer_male_mid.cus</c> whole at (62, 38)
    ///     (S6-slots-stormhold 5.1, 5.3). Controls: monsters offered before chests (S6-slots-stormhold M2) or Dawnstar's
    ///     empty-only offer (D1) would keep the chest, and the one draw would be a chest.
    /// </summary>
    [Fact]
    public void Stormhold_ASharedCell_ShowsTheMonster()
    {
        var grid = TravelsViewTestWorlds.Grid(35, TravelsCellBits.Open, NoCells);
        Func<int, int, TravelsCellBits> sample = (x, y) => grid[x, y];

        var plan = TravelsViewObjectPass.Plan(TravelsViewGame.Stormhold,
            Objects(2, [Monster(10, 8, 1)], [Chest(10, 8)]), sample, 2, 10, 10, 1);

        var draw = Assert.Single(plan.Draws);
        Assert.Equal(5, draw.Slot);
        Assert.Equal(TravelsSlotKind.Monster, draw.Object.Kind);
        Assert.Equal(new TravelsObjectPart("trainer_male_mid.cus", 0, 1, 62, 38, false, false),
            Assert.Single(draw.Parts));
    }

    /// <summary>
    ///     A type-41 monster (the Warden) in Stormhold's slot 1, (10, 9) from (10, 10) facing north, every cell open
    ///     (S6-slots-stormhold 6.3, choice 2): <c>wardenbody2f2half.cus</c> (test size 20 x 30) at (15, 32); the same
    ///     picture mirrored at (15 + 20, 32), so canvas (35 + k, 32) is the picture's (19 - k, 0): canvas (35, 32) its
    ///     (19, 0), opaque (19 mod 7 = 5), canvas (54, 32) its (0, 0), and (55, 32) lies past the run (the walls');
    ///     <c>wardenheads4bit.cus</c> (137 x 61, Measured: BOARDS/stormhold-dawnstar/measure/measure_j2me-out.txt line
    ///     45) frame 2 of 3 (45 wide, columns 90 to 134) at (60, 10): canvas (60, 10) is the heads' (90, 0), opaque
    ///     (90 mod 7 = 6). Canvas (15, 32) is the body's (0, 0). Controls: a mirrored copy that starts at the frame's
    ///     first column (copying only canvas (35, 32), as the body's (0, 0)) or no mirror (canvas (35, 32) the body's
    ///     (0, 0)); a point without the picture's width (the mirrored half over the left half at (15, 32)). The two
    ///     ways of adding the width (the picture's or the frame's) agree here: the part is frame 0 of 1.
    /// </summary>
    [Fact]
    public void Stormhold_TheNearWarden_IsMirrored()
    {
        var grid = TravelsViewTestWorlds.Grid(35, TravelsCellBits.Open, NoCells);
        Func<int, int, TravelsCellBits> sample = (x, y) => grid[x, y];
        var walls = Walls(TravelsViewGame.Stormhold, sample, 2, 10, 10, 1);
        var pictures = new TravelsObjectPictures(
        [
            TravelsObjectTestPictures.Picture("wardenbody2f2half.cus", 20, 30, 55),
            TravelsObjectTestPictures.Picture("wardenheads4bit.cus", 137, 61, 56)
        ]);

        var plan = TravelsViewObjectPass.Plan(TravelsViewGame.Stormhold, Objects(2, [Monster(10, 9, 41)], []), sample,
            2, 10, 10, 1);
        var drawn = TravelsViewObjectPass.Draw(walls, plan, pictures).Rgba;

        Assert.Equal(Expected(0, 0, 55), Pixel(drawn, 15, 32));
        Assert.Equal(Expected(19, 0, 55), Pixel(drawn, 35, 32));
        Assert.Equal(Expected(0, 0, 55), Pixel(drawn, 54, 32));
        Assert.Equal(Pixel(walls.Rgba, 55, 32), Pixel(drawn, 55, 32));
        Assert.Equal(Expected(90, 0, 56), Pixel(drawn, 60, 10));
        Assert.Equal(
            "- slot 1 (L 0, F 1): monster type 41 (M41) at cell (10, 9): wardenbody2f2half.cus at (15, 32); " +
            "wardenbody2f2half.cus at (15 + its width, 32) mirrored; wardenheads4bit.cus frame 2 of 3 at (60, 10).",
            TravelsViewReport.Lines(walls, plan)[14]);
    }

    /// <summary>
    ///     A type-36 monster in Stormhold's slot 1, (10, 9) from (10, 10) facing north, every cell open
    ///     (S6-slots-stormhold 6.4, scene 4): <c>undeadbodyf3.cus</c> (test size 60 x 100) at (31, 32), canvas
    ///     (31, 32) its (0, 0); part B is flagged and has no picture, so nothing after it: part D
    ///     (<c>undeadrightarm2.cus</c>, test size 10 x 10, handed in) is not drawn at (6, 76), which stays the walls'
    ///     (the body covers x 31 to 90 only). The entry names the body and then the reason. Control
    ///     (S6-slots-stormhold M14, the missing picture skipped): part D's (0, 0) at (6, 76), and the entry without
    ///     "then not drawn".
    /// </summary>
    [Fact]
    public void Stormhold_ANearType36_StopsAtItsMissingPart()
    {
        var grid = TravelsViewTestWorlds.Grid(35, TravelsCellBits.Open, NoCells);
        Func<int, int, TravelsCellBits> sample = (x, y) => grid[x, y];
        var walls = Walls(TravelsViewGame.Stormhold, sample, 2, 10, 10, 1);
        var pictures = new TravelsObjectPictures(
        [
            TravelsObjectTestPictures.Picture("undeadbodyf3.cus", 60, 100, 57),
            TravelsObjectTestPictures.Picture("undeadrightarm2.cus", 10, 10, 58)
        ]);

        var plan = TravelsViewObjectPass.Plan(TravelsViewGame.Stormhold, Objects(2, [Monster(10, 9, 36)], []), sample,
            2, 10, 10, 1);
        var drawn = TravelsViewObjectPass.Draw(walls, plan, pictures).Rgba;

        Assert.Equal(UndeadBodyOnly, plan.PictureNames);
        Assert.Equal(Expected(0, 0, 57), Pixel(drawn, 31, 32));
        Assert.Equal(Pixel(walls.Rgba, 6, 76), Pixel(drawn, 6, 76));
        Assert.Equal(
            "- slot 1 (L 0, F 1): monster type 36 (M36) at cell (10, 9): undeadbodyf3.cus at (31, 32); then not " +
            "drawn: the game's picture table holds no picture for its next part, so the game ends its monster layer " +
            "there (S6-slots-stormhold 6.4; not compared with a capture).", TravelsViewReport.Lines(walls, plan)[14]);
    }

    /// <summary>
    ///     S6-slots-stormhold scene 7: the camp at (12, 4) facing north, the cell ahead (12, 3) Arantamo's (bit 32,
    ///     people row 0), drawn as type 1 with head frame 1 (S6-slots-stormhold 7.2): <c>trainer_male_bodyf1.cus</c> frame
    ///     0 of 1 at (31, 53) and <c>trainer_male_heads.cus</c> 140 x 49 (Measured: BOARDS/stormhold-dawnstar/measure/
    ///     measure_j2me-out.txt line 43) frame 1 of 4 (35 wide) at (71, 14): canvas (71, 14) is the heads' (35, 0),
    ///     opaque (35 mod 7 = 0); type 1 has no part. Control (S6-slots-stormhold M11, the override ignored): type 1's
    ///     own head frame 0 would give the heads' (0, 0) there.
    /// </summary>
    [Fact]
    public void Stormhold_ArantamoAhead()
    {
        var graph = TravelsWorldTestData.Graph();
        var interiors = TravelsWorldInteriors.Build(TravelsWorldGame.Stormhold, graph, Token);
        var objects = TravelsWorldObjects.Build(TravelsWorldGame.Stormhold, graph, interiors, null, Token).Map(1);
        var sampler = new TravelsCellSampler(BethesdaGame.Stormhold, graph,
            [.. interiors.Maps.Select(static map => map.Grid!)]);
        Func<int, int, TravelsCellBits> sample = (x, y) => sampler.Sample(1, x, y);
        var walls = Walls(TravelsViewGame.Stormhold, sample, 1, 12, 4, 1);
        var pictures = new TravelsObjectPictures(
        [
            TravelsObjectTestPictures.Picture("trainer_male_bodyf1.cus", 80, 100, 51),
            TravelsObjectTestPictures.Picture("trainer_male_heads.cus", 140, 49, 52)
        ]);

        var plan = TravelsViewObjectPass.Plan(TravelsViewGame.Stormhold, objects, sample, 1, 12, 4, 1);
        Assert.Equal(TravelsObjectDraw.AheadSlot, Assert.Single(plan.Draws).Slot);
        var drawn = TravelsViewObjectPass.Draw(walls, plan, pictures).Rgba;

        Assert.Equal(Expected(0, 0, 51), Pixel(drawn, 31, 53));
        Assert.Equal(Expected(35, 0, 52), Pixel(drawn, 71, 14));
        Assert.Equal(
            "- the person ahead (L 0, F 1): Arantamo at cell (12, 3), drawn as monster type 1 with head frame 1: " +
            "trainer_male_bodyf1.cus at (31, 53); trainer_male_heads.cus frame 1 of 4 at (71, 14).",
            TravelsViewReport.Lines(walls, plan)[14]);
    }

    /// <summary>
    ///     Stormhold draws every floor object before every monster (S6-slots-stormhold 4.1, 4.2 item 1): (10, 10) facing
    ///     north, every cell open; a chest at (10, 8) (slot 5: <c>chestmidclosed.cus</c>, test size 27 x 23, at (68, 97))
    ///     and a type-1 monster at (10, 7) (slot 10, guards 1 and 5 not blocking: <c>trainer_male_far.cus</c>, test size
    ///     20 x 60, at (79, 44), covering x 79 to 98, y 44 to 103). Canvas (80, 98) lies in both: the chest's (12, 1)
    ///     ((12 + 2) mod 7 = 0) and the monster's (1, 54) ((1 + 108) mod 7 = 4), both opaque; the monster, drawn later,
    ///     shows. Control (S6-slots-stormhold M4, monsters before floor objects): the chest's (12, 1) would show.
    /// </summary>
    [Fact]
    public void Stormhold_MonstersAfterFloorObjects()
    {
        var grid = TravelsViewTestWorlds.Grid(35, TravelsCellBits.Open, NoCells);
        Func<int, int, TravelsCellBits> sample = (x, y) => grid[x, y];
        var walls = Walls(TravelsViewGame.Stormhold, sample, 2, 10, 10, 1);
        var pictures = new TravelsObjectPictures(
        [
            TravelsObjectTestPictures.Picture("chestmidclosed.cus", 27, 23, 53),
            TravelsObjectTestPictures.Picture("trainer_male_far.cus", 20, 60, 54)
        ]);

        var plan = TravelsViewObjectPass.Plan(TravelsViewGame.Stormhold,
            Objects(2, [Monster(10, 7, 1)], [Chest(10, 8)]), sample, 2, 10, 10, 1);

        Assert.Equal(2, plan.Draws.Length);
        Assert.Equal(TravelsSlotKind.Chest, plan.Draws[0].Object.Kind);
        Assert.Equal(10, plan.Draws[1].Slot);
        Assert.Equal(Expected(1, 54, 54),
            Pixel(TravelsViewObjectPass.Draw(walls, plan, pictures).Rgba, 80, 98));
    }

    /// <summary>
    ///     A CONSISTENCY CHECK of <see cref="TravelsViewSlots.SlotOf" /> for cells outside the map: (17, 34) facing south
    ///     in map 2, where every slot's cell lies past the south edge (y 35 to 37), so none of the map's objects can land
    ///     in a slot (the plan is handed the viewer map's objects only). The objects are a PLACED map 2 (the synthetic
    ///     dungeon of <see cref="TravelsObjectTestData" /> with its scripted draws, under map id 2), so the report's
    ///     entry is the "none in view" line (a refused map would print its "not placed" line instead): 29 lines, and
    ///     the picture is the walls'.
    /// </summary>
    [Fact]
    public void OutOfMapSlots_DrawNothing()
    {
        var objects = TravelsObjectGenerator.Place(TravelsObjectRules.Dawnstar, TravelsObjectTestData.Interior(2),
            TravelsObjectTestData.Script(TravelsObjectTestData.DawnstarDraws),
            TravelsObjectTestData.Tables(TravelsObjectTestData.DungeonMonsterTypes), new TravelsObjectCounters(30, 10),
            TravelsObjectState.NewGame);
        Assert.True(objects.IsPlaced, objects.Provenance.Refusal);
        var sampler = TravelsViewTestWorlds.Sampler(BethesdaGame.Dawnstar,
            new Dictionary<int, TravelsInteriorGrid> { [2] = objects.Grid! }, NoLinks);
        Func<int, int, TravelsCellBits> sample = (x, y) => sampler.Sample(2, x, y);
        var walls = Walls(TravelsViewGame.Dawnstar, sample, 2, 17, 34, 3);

        var plan = TravelsViewObjectPass.Plan(TravelsViewGame.Dawnstar, objects, sample, 2, 17, 34, 3);

        Assert.Empty(plan.Draws);
        Assert.Equal(walls.Rgba.ToArray(), TravelsViewObjectPass.Draw(walls, plan, ChestPictures).Rgba.ToArray());
        var lines = TravelsViewReport.Lines(walls, plan);
        Assert.Equal(29, lines.Length);
        Assert.Equal("- none in view: nothing the game places stands where its object slots show it from here.",
            lines[14]);
    }

    /// <summary>The frame of the wall pass over the pattern view pictures.</summary>
    private static TravelsViewFrame Walls(TravelsViewGame game, Func<int, int, TravelsCellBits> sample, int mapId,
        int x, int y, int facing)
    {
        return TravelsViewCompositor.Compose(TravelsViewTestPictures.For(game), sample, mapId, x, y, facing);
    }

    /// <summary>A placed map's objects with the given monsters and chests and no people.</summary>
    private static TravelsMapObjects Objects(int mapId, IReadOnlyList<TravelsMonsterRecord> monsters,
        IReadOnlyList<TravelsChestRecord> chests)
    {
        return new TravelsMapObjects(mapId, TravelsObjectState.NewGame, [.. monsters], [.. chests], [], null,
            new TravelsObjectProvenance("test", 0, 0, null));
    }

    /// <summary>A monster of map 2 named "M" and its type.</summary>
    private static TravelsMonsterRecord Monster(int x, int y, int type)
    {
        return new TravelsMonsterRecord(2, 0, x, y, type, "M" + type.ToString(CultureInfo.InvariantCulture),
            (byte)(100 + type), 1);
    }

    /// <summary>A chest of map 2 at position 0.</summary>
    private static TravelsChestRecord Chest(int x, int y)
    {
        return new TravelsChestRecord(2, 0, 0, x, y, 0, 1, 0, "no item", 1, 1);
    }
}
