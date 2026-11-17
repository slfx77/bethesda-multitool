using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Travels.View;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Core.Formats.Travels.View;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     The pictures of Stormhold's and Dawnstar's actors (<see cref="TravelsActorPictures" />), the dispatch of the three
///     games (<see cref="ClassicActorPictureSource" />) and the people after the monsters
///     (<see cref="TravelsActorListBuilder" />), on synthetic pictures.
/// </summary>
/// <remarks>
///     <para>
///         <b>Expected values.</b> Worked out by hand from the tables of <c>TravelsObjectArt</c> (the points, frames and
///         part flags each test names), the copy rule (screen column <c>x + k</c> shows picture column
///         <c>start + k</c>, or <c>start - k</c> mirrored) and the pattern of
///         <see cref="TravelsObjectTestPictures.Opaque" />: pixel (u, v) of a picture is (u, v, tag, 255). A figure pixel
///         (fx, fy) is view pixel (Left + fx, Top + fy). None was computed by the code under test.
///     </para>
/// </remarks>
public sealed class TravelsActorPicturesTests
{
    private const byte WardenBodyTag = 60;
    private const byte WardenHeadTag = 61;

    private static readonly byte[] Transparent = [0, 0, 0, 0];

    private static readonly string[] FrameKeys = ["near", "mid", "far"];

    /// <summary>Type 5's frames bottom-aligned: the near figure 65 high, the middle 2, the far 1.</summary>
    private static readonly int[] BanditTopOffsets = [0, 63, 64];

    private static readonly string[] StormholdNames =
    [
        "Skelos", "Arantamo (person)", "Celegil (person)", "Favela Dralor (person)", "Vander (person)",
        "Beneca (person)", "Helga (person)"
    ];

    private static readonly string[] DawnstarNames =
    [
        "Imp", "Weapon Peddler (person)", "Heavy Armor Peddler (person)", "Light Armor Peddler (person)",
        "Jakar's (person)", "Eustacia (person)", "Alhavara (person)", "Beatrice (person)", "Chung (person)",
        "Delacroix (person)"
    ];

    private static readonly string[] DawnstarPersonKeys =
        ["person/0", "person/1", "person/2", "person/3", "person/4", "person/5", "person/6", "person/7", "person/8"];

    private static readonly Dictionary<string, string> NothingUnread = new(StringComparer.Ordinal);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>
    ///     Stormhold's type 41, the Warden (review finding 9): <c>wardenbody2f2half.cus</c> 24 x 30 frame 0 of 1 at
    ///     (15, 32); the same mirrored and offset by its width, so at 39 reading columns 23 down to 0 (x 39 to 62);
    ///     <c>wardenheads4bit.cus</c> 30 x 26, frame 2 of 3 (10 columns from 20) at (60, 10), its rows 0 and 1
    ///     transparent. Opaque: x 15 to 69, y 12 to 61: Left 15, Top 12, Width 55, Height 50. Figure (0, 20) is the body's
    ///     (0, 0); (24, 20) the mirrored half's column 23; (46, 21) is view (61, 33), the head's column 21 row 23, drawn
    ///     over the mirrored half; (0, 0) transparent. Controls: a crop by part rectangles, not alpha (Top 10, Height 52);
    ///     the mirror dropped ((24, 20) the body's (0, 0)); the head drawn first ((46, 21) the mirrored body's (1, 1));
    ///     head frame 0 ((46, 21) column 1). The middle and far pictures were not read ("absent"): their frames are
    ///     missing, the status says so, and the caption names map 37's boss.
    /// </summary>
    [Fact]
    public void StormholdWarden_IsComposedAloneAndCropped()
    {
        var unread = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["wardenmid.cus"] = "absent",
            ["wardenfar.cus"] = "absent"
        };
        var pictures = new TravelsObjectPictures(
        [
            TravelsObjectTestPictures.Opaque("wardenbody2f2half.cus", 24, 30, WardenBodyTag),
            WardenHeads()
        ]);

        var set = TravelsActorPictures.Draw(BethesdaGame.Stormhold, "monster/41", pictures, unread);

        Assert.Equal(FrameKeys, set.Frames.Select(static frame => frame.Key));
        var near = set.Frames[0];
        Assert.Equal("Near: the cell straight ahead", near.AccessibleName);
        Assert.NotNull(near.Rgba);
        Assert.Equal((55, 50), (near.Width, near.Height));
        Assert.Equal(11_000, near.Rgba.Length);
        Assert.Equal(TravelsObjectTestPictures.Expected(0, 0, WardenBodyTag), Pixel(near, 0, 20));
        Assert.Equal(TravelsObjectTestPictures.Expected(23, 0, WardenBodyTag), Pixel(near, 24, 20));
        Assert.Equal(TravelsObjectTestPictures.Expected(21, 23, WardenHeadTag), Pixel(near, 46, 21));
        Assert.Equal(Transparent, Pixel(near, 0, 0));
        Assert.All(set.Frames.Skip(1), static frame =>
        {
            Assert.Null(frame.Rgba);
            Assert.Equal("absent", frame.Missing);
        });
        Assert.Equal("partly drawn: absent", set.Status);
        Assert.Contains(TravelsActorPictures.WardenSentence, set.Caption, StringComparison.Ordinal);
        Assert.Contains(
            "wardenbody2f2half.cus at (15, 32), wardenbody2f2half.cus at (15 + its width, 32) mirrored, " +
            "wardenheads4bit.cus frame 2 of 3 at (60, 10).", set.Caption, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The Warden's head sheet does not divide by its three frames (the retail sheet is 137 columns wide). With a test
    ///     sheet 11 x 2, a frame is 11 / 3 = 3 columns by integer division, frame 2 is columns 6 to 8, drawn at x 60 to 62,
    ///     and columns 9 and 10 are never shown. The body 2 x 2 at (15, 32) and its mirror at 17 and 18. Opaque: x 15 to
    ///     62, y 10 to 33: Width 48, Height 24; figure (45, 0) is view (60, 10), the heads' (6, 0); (47, 1) the heads'
    ///     (8, 1). Controls: a frame rounded up (4 columns from 8: Width 49, (45, 0) the heads' (8, 0)); the remainder kept
    ///     (columns 6 to 10: Width 50); frame 1 ((45, 0) the heads' (3, 0)).
    /// </summary>
    [Fact]
    public void StormholdWarden_HeadFrameOfASheetThatDoesNotDivide()
    {
        var pictures = new TravelsObjectPictures(
        [
            TravelsObjectTestPictures.Opaque("wardenbody2f2half.cus", 2, 2, WardenBodyTag),
            TravelsObjectTestPictures.Opaque("wardenheads4bit.cus", 11, 2, WardenHeadTag)
        ]);

        var set = TravelsActorPictures.Draw(BethesdaGame.Stormhold, "monster/41", pictures, NothingUnread);

        var near = set.Frames[0];
        Assert.Equal((48, 24), (near.Width, near.Height));
        Assert.Equal(TravelsObjectTestPictures.Expected(6, 0, WardenHeadTag), Pixel(near, 45, 0));
        Assert.Equal(TravelsObjectTestPictures.Expected(8, 1, WardenHeadTag), Pixel(near, 47, 1));
    }

    /// <summary>
    ///     Dawnstar's type 5, the bandit row: body frame 0 of 2 (2 of 4 columns) at (43, 48), head frame 2 of 3 (column
    ///     2 of 3) at (66, 55), part flags 7: gloves at (43, 112), neck at (61, 75), mask at (67, 67). Opaque x 43 to 67,
    ///     y 48 to 112: Width 25, Height 65. Figure (1, 0) the body's (1, 0); (23, 7) is view (66, 55), the head's
    ///     (2, 0); (18, 27) the neck; (24, 19) the mask; (1, 64) the gloves' (1, 0). The middle (2 x 2) and far (1 x 1)
    ///     pictures are whole, bottom-aligned with the near figure: offsets 0, 63, 64. Controls: body frame 1 ((1, 0)
    ///     the body's (3, 0)); type 1's head frame 0 ((23, 7) the head's (0, 0)); no part C ((24, 19) transparent, Width
    ///     24).
    /// </summary>
    [Fact]
    public void DawnstarType5_DrawsBodyHeadAndThreeParts()
    {
        var pictures = new TravelsObjectPictures(
        [
            TravelsObjectTestPictures.Opaque("ban_male_body.png", 4, 3, 70),
            TravelsObjectTestPictures.Opaque("ban_male_heads.png", 3, 2, 71),
            TravelsObjectTestPictures.Opaque("ban_male_gloves.png", 2, 1, 72),
            TravelsObjectTestPictures.Opaque("ban_male_neck.png", 1, 1, 73),
            TravelsObjectTestPictures.Opaque("ban_male_mask.png", 1, 1, 74),
            TravelsObjectTestPictures.Opaque("ban_male_mid.png", 2, 2, 75),
            TravelsObjectTestPictures.Opaque("ban_male_far.png", 1, 1, 76)
        ]);

        var set = TravelsActorPictures.Draw(BethesdaGame.Dawnstar, "monster/5", pictures, NothingUnread);

        var near = set.Frames[0];
        Assert.Equal((25, 65), (near.Width, near.Height));
        Assert.Equal(TravelsObjectTestPictures.Expected(1, 0, 70), Pixel(near, 1, 0));
        Assert.Equal(TravelsObjectTestPictures.Expected(2, 0, 71), Pixel(near, 23, 7));
        Assert.Equal(TravelsObjectTestPictures.Expected(0, 0, 73), Pixel(near, 18, 27));
        Assert.Equal(TravelsObjectTestPictures.Expected(0, 0, 74), Pixel(near, 24, 19));
        Assert.Equal(TravelsObjectTestPictures.Expected(1, 0, 72), Pixel(near, 1, 64));
        Assert.Equal((2, 2), (set.Frames[1].Width, set.Frames[1].Height));
        Assert.Equal((1, 1), (set.Frames[2].Width, set.Frames[2].Height));
        Assert.Equal(TravelsObjectTestPictures.Expected(1, 1, 75), Pixel(set.Frames[1], 1, 1));
        Assert.Equal(BanditTopOffsets, set.Frames.Select(static frame => frame.TopOffset));
        Assert.Equal("drawn", set.Status);
        Assert.Contains(
            "ban_male_body.png frame 0 of 2 at (43, 48), ban_male_heads.png frame 2 of 3 at (66, 55), " +
            "ban_male_gloves.png at (43, 112), ban_male_neck.png at (61, 75), ban_male_mask.png at (67, 67). " +
            "Middle: ban_male_mid.png. Far: ban_male_far.png.", set.Caption, StringComparison.Ordinal);
        Assert.Contains(TravelsActorPictures.StatedComparison, set.Caption, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Dawnstar's type 12, a troll (row 3): <c>trollbody.png</c> frame 1 of 3 at (37, 50), no head, no part; drawn,
    ///     with the loader caveat as its status: "drawn; " and <see cref="TravelsObjectArt.CrosswiseBandsReason" />. The
    ///     test sheet is 6 x 2, so frame 1 is columns 2 and 3: Width 2, Height 2, figure (0, 0) the sheet's (2, 0).
    ///     Controls: type 11 (frame 0: the sheet's (0, 0)); the caveat dropped ("drawn"); the type not drawn at all.
    /// </summary>
    [Fact]
    public void DawnstarTroll_IsDrawnWithTheLoaderCaveat()
    {
        var pictures = new TravelsObjectPictures(
        [
            TravelsObjectTestPictures.Opaque("trollbody.png", 6, 2, 77),
            TravelsObjectTestPictures.Opaque("trollmid.png", 1, 1, 78),
            TravelsObjectTestPictures.Opaque("trollfar.png", 1, 1, 79)
        ]);

        var set = TravelsActorPictures.Draw(BethesdaGame.Dawnstar, "monster/12", pictures, NothingUnread);

        Assert.Equal((2, 2), (set.Frames[0].Width, set.Frames[0].Height));
        Assert.Equal(TravelsObjectTestPictures.Expected(2, 0, 77), Pixel(set.Frames[0], 0, 0));
        Assert.Equal("drawn; " + TravelsObjectArt.CrosswiseBandsReason, set.Status);
    }

    /// <summary>
    ///     Stormhold's type 36 (family 3, part flags B and D): part B has no picture in the game's table, so the near
    ///     figure is <c>undeadbodyf3.cus</c> alone at (31, 32) (2 x 2), and part D, handed in, is not drawn; the status
    ///     is "partly drawn: " and <see cref="TravelsObjectArt.MissingPartReason" />. Controls: the missing part skipped
    ///     (D at (6, 76): Width 27, Height 45); type 39 (no reason).
    /// </summary>
    [Fact]
    public void StormholdType36_EndsAfterTheBody()
    {
        var pictures = new TravelsObjectPictures(
        [
            TravelsObjectTestPictures.Opaque("undeadbodyf3.cus", 2, 2, 80),
            TravelsObjectTestPictures.Opaque("undeadrightarm2.cus", 1, 1, 81),
            TravelsObjectTestPictures.Opaque("undeadmid.cus", 1, 1, 82),
            TravelsObjectTestPictures.Opaque("undeadfar.cus", 1, 1, 83)
        ]);

        var set = TravelsActorPictures.Draw(BethesdaGame.Stormhold, "monster/36", pictures, NothingUnread);

        Assert.Equal((2, 2), (set.Frames[0].Width, set.Frames[0].Height));
        Assert.Equal(TravelsObjectTestPictures.Expected(0, 0, 80), Pixel(set.Frames[0], 0, 0));
        Assert.Equal("partly drawn: " + TravelsObjectArt.MissingPartReason, set.Status);
    }

    /// <summary>
    ///     Dawnstar's people-table row 4, Eustacia, drawn straight ahead as type 8 with head frame 1: body frame 0 of 2 at
    ///     (43, 49), head frame 1 of 3 at (61, 57), part flags 4: gloves at (43, 129). Opaque x 43 to 61, y 49 to 129:
    ///     Width 19, Height 81; figure (18, 8) is view (61, 57), the head's (1, 0); (0, 80) the gloves. Her middle and far
    ///     pictures are the female bandit's (she is offered by her name). Control: type 8's own head frame 2 ((18, 8)
    ///     the head's (2, 0)).
    /// </summary>
    [Fact]
    public void APersonUsesItsOwnHeadFrame()
    {
        var pictures = new TravelsObjectPictures(
        [
            TravelsObjectTestPictures.Opaque("ban_fem_body.png", 4, 3, 84),
            TravelsObjectTestPictures.Opaque("ban_fem_heads.png", 3, 2, 85),
            TravelsObjectTestPictures.Opaque("ban_fem_gloves.png", 1, 1, 86),
            TravelsObjectTestPictures.Opaque("ban_fem_mid.png", 1, 1, 87),
            TravelsObjectTestPictures.Opaque("ban_fem_far.png", 1, 1, 88)
        ]);

        var set = TravelsActorPictures.Draw(BethesdaGame.Dawnstar, "person/4", pictures, NothingUnread);

        Assert.Equal((19, 81), (set.Frames[0].Width, set.Frames[0].Height));
        Assert.Equal(TravelsObjectTestPictures.Expected(1, 0, 85), Pixel(set.Frames[0], 18, 8));
        Assert.Equal(TravelsObjectTestPictures.Expected(0, 0, 86), Pixel(set.Frames[0], 0, 80));
        Assert.Equal(TravelsObjectTestPictures.Expected(0, 0, 87), Pixel(set.Frames[1], 0, 0));
        Assert.Equal("drawn", set.Status);
        Assert.Contains("composed as monster type 8 with head frame 1", set.Caption, StringComparison.Ordinal);
        Assert.Contains(TravelsActorPictures.PeopleSentence, set.Caption, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Stormhold's camp row 0, Arantamo, drawn as type 1 with head frame 1: <c>trainer_male_bodyf1.cus</c> at (31, 53)
    ///     and <c>trainer_male_heads.cus</c> frame 1 of 4 at (71, 14). With a body 2 x 2 and heads 8 x 2 (frames 2 wide):
    ///     x 31 to 72, y 14 to 54: Width 42, Height 41; figure (40, 0) is the heads' (2, 0). One frame only: Stormhold
    ///     draws its people only straight ahead. Controls: a middle and a far frame; type 1's head frame 0 ((40, 0) the
    ///     heads' (0, 0)).
    /// </summary>
    [Fact]
    public void AStormholdPersonHasTheNearFigureOnly()
    {
        var pictures = new TravelsObjectPictures(
        [
            TravelsObjectTestPictures.Opaque("trainer_male_bodyf1.cus", 2, 2, 89),
            TravelsObjectTestPictures.Opaque("trainer_male_heads.cus", 8, 2, 90)
        ]);

        var set = TravelsActorPictures.Draw(BethesdaGame.Stormhold, "person/0", pictures, NothingUnread);

        var near = Assert.Single(set.Frames);
        Assert.Equal("near", near.Key);
        Assert.Equal((42, 41), (near.Width, near.Height));
        Assert.Equal(TravelsObjectTestPictures.Expected(2, 0, 90), Pixel(near, 40, 0));
        Assert.Equal("drawn", set.Status);
        Assert.Contains(TravelsActorPictures.StormholdPersonSentence, set.Caption, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Dawnstar's champion, row 5 (Alhavara): listed with no picture: three frames without pixels, each missing for
    ///     <see cref="TravelsObjectArt.ChampionReason" />, and the status "not drawn: " and that reason once. Needs no
    ///     picture. Control: a champion composed as a type.
    /// </summary>
    [Fact]
    public void ADawnstarChampion_HasNoPicture()
    {
        var set = TravelsActorPictures.Draw(BethesdaGame.Dawnstar, "person/5", new TravelsObjectPictures([]),
            NothingUnread);

        Assert.Equal(3, set.Frames.Count);
        Assert.All(set.Frames, static frame =>
        {
            Assert.Null(frame.Rgba);
            Assert.Equal(TravelsObjectArt.ChampionReason, frame.Missing);
        });
        Assert.Equal("not drawn: " + TravelsObjectArt.ChampionReason, set.Status);
        Assert.Empty(TravelsActorPictures.PictureNames(BethesdaGame.Dawnstar, "person/5"));
    }

    /// <summary>
    ///     Dawnstar's type 1 with its middle picture unread ("absent"): the near and far frames are drawn, the middle
    ///     frame is missing with that text, and the status is "partly drawn: absent". Control: a missing picture that
    ///     costs the whole set.
    /// </summary>
    [Fact]
    public void AMissingPictureCostsOnlyItsFrame()
    {
        var unread = new Dictionary<string, string>(StringComparer.Ordinal) { ["ban_male_mid.png"] = "absent" };
        var pictures = new TravelsObjectPictures(
        [
            TravelsObjectTestPictures.Opaque("ban_male_body.png", 4, 3, 91),
            TravelsObjectTestPictures.Opaque("ban_male_heads.png", 3, 2, 92),
            TravelsObjectTestPictures.Opaque("ban_male_far.png", 1, 1, 93)
        ]);

        var set = TravelsActorPictures.Draw(BethesdaGame.Dawnstar, "monster/1", pictures, unread);

        Assert.NotNull(set.Frames[0].Rgba);
        Assert.Null(set.Frames[1].Rgba);
        Assert.Equal("absent", set.Frames[1].Missing);
        Assert.NotNull(set.Frames[2].Rgba);
        Assert.Equal("partly drawn: absent", set.Status);
    }

    /// <summary>
    ///     A picture in neither the pictures read nor the unread names counts as not read; nothing throws
    ///     <see cref="KeyNotFoundException" /> (review finding 21). Control: the indexer's exception escaping.
    /// </summary>
    [Fact]
    public void APictureNeverReadCostsItsFrameAndNeverThrows()
    {
        var set = TravelsActorPictures.Draw(BethesdaGame.Stormhold, "monster/41", new TravelsObjectPictures([]),
            NothingUnread);

        Assert.Equal(3, set.Frames.Count);
        Assert.All(set.Frames, static frame => Assert.Null(frame.Rgba));
        Assert.Equal("wardenbody2f2half.cus was not read; wardenheads4bit.cus was not read", set.Frames[0].Missing);
        Assert.StartsWith("not drawn: ", set.Status, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Each game with an install that does not exist (review finding 6): no frame has pixels (Oblivion mobile keeps its
    ///     four facings, each without a picture), the caption starts "No picture:" and the status "not drawn: ". Control:
    ///     an implementation that lets the <see cref="FileNotFoundException" /> escape.
    /// </summary>
    /// <param name="game">The picture's game.</param>
    /// <param name="key">The picture's key.</param>
    [Theory]
    [InlineData("OblivionMobile", "/oh_a.cml")]
    [InlineData("Stormhold", "monster/1")]
    [InlineData("Dawnstar", "monster/1")]
    public void AMissingInstall_GivesNoPictureAndNeverThrows(string game, string key)
    {
        var missing = Path.Combine(Path.GetTempPath(), "bmt-no-install-" + Guid.NewGuid().ToString("N"));

        var set = ClassicActorPictureSource.Draw(missing, new ClassicActorPicture(game, key), Token);

        Assert.NotEmpty(set.Frames);
        Assert.All(set.Frames, static frame => Assert.Null(frame.Rgba));
        Assert.StartsWith("No picture:", set.Caption, StringComparison.Ordinal);
        Assert.StartsWith("not drawn: ", set.Status, StringComparison.Ordinal);
    }

    /// <summary>A picture of a game no drawing serves is refused. Control: an empty set for it.</summary>
    [Fact]
    public void AnotherGame_IsRefused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ClassicActorPictureSource.Draw(Path.GetTempPath(),
            new ClassicActorPicture("Arena", "monster/1"), Token));
    }

    /// <summary>
    ///     The list of a game: its monster records in record order, each with the picture <c>monster/</c> and its Id, then
    ///     the people of the game's code in row order (Stormhold's camp 0 to 5; Dawnstar's town 0 to 4 and champions 5 to
    ///     8), named "(person)", FormID 0, EditorID <c>PERSON_</c> and the row, kind Person, picture <c>person/</c> and the
    ///     row; a champion's cell is the map's special cell. Controls: people before the monsters; rows out of order; the
    ///     monster keyed by its FormID's row (<c>monster/0</c>).
    /// </summary>
    [Fact]
    public void TheListHoldsTheMonstersThenThePeople()
    {
        GenericEsmRecord[] records = [Monster("SMON", 1, "Skelos"), Monster("DMON", 2, "Imp")];

        var stormhold = TravelsActorListBuilder.Build(records, BethesdaGame.Stormhold);
        var dawnstar = TravelsActorListBuilder.Build(records, BethesdaGame.Dawnstar);

        Assert.Equal(StormholdNames, stormhold.Actors.Select(static actor => actor.Name));
        Assert.Equal(new ClassicActorPicture("Stormhold", "monster/1"), stormhold.Actors[0].Picture);
        Assert.Equal("Monster", stormhold.Actors[0].Kind);
        var arantamo = stormhold.Actors[1];
        Assert.Equal((0u, "PERSON_0", "Person"), (arantamo.FormId, arantamo.EditorId, arantamo.Kind));
        Assert.Equal(new ClassicActorPicture("Stormhold", "person/0"), arantamo.Picture);
        Assert.Contains(arantamo.Stats, static stat => stat.Name == "Source" && stat.Value == TravelsActorPictures.PeopleSource);

        Assert.Equal(DawnstarNames, dawnstar.Actors.Select(static actor => actor.Name));
        Assert.Equal(new ClassicActorPicture("Dawnstar", "monster/2"), dawnstar.Actors[0].Picture);
        Assert.Equal(DawnstarPersonKeys, dawnstar.Actors.Skip(1).Select(static actor => actor.Picture!.Key));
        Assert.Contains(dawnstar.Actors[6].Stats, static stat => stat.Name == "Cell" && stat.Value == "the map's special cell");
        Assert.Contains(dawnstar.Actors[6].Stats, static stat => stat.Name == "Map" && stat.Value == "3");
    }

    /// <summary>The four bytes of pixel (x, y) of a drawn frame.</summary>
    private static byte[] Pixel(ClassicActorFrame frame, int x, int y)
    {
        Assert.NotNull(frame.Rgba);
        var at = 4 * (y * frame.Width + x);
        return frame.Rgba[at..(at + 4)];
    }

    /// <summary>The Warden's heads, 30 x 26: pixel (u, v) = (u, v, 61), transparent in rows 0 and 1.</summary>
    private static TravelsPicture WardenHeads()
    {
        const int width = 30;
        const int height = 26;
        var rgba = new byte[width * height * 4];
        for (var v = 0; v < height; v++)
        {
            for (var u = 0; u < width; u++)
            {
                var at = 4 * (v * width + u);
                rgba[at] = (byte)u;
                rgba[at + 1] = (byte)v;
                rgba[at + 2] = WardenHeadTag;
                rgba[at + 3] = v < 2 ? (byte)0 : (byte)255;
            }
        }

        return new TravelsPicture("wardenheads4bit.cus", width, height, rgba);
    }

    /// <summary>A monster record with its Id, as the record synthesizer writes one.</summary>
    private static GenericEsmRecord Monster(string signature, int id, string name)
    {
        return new GenericEsmRecord
        {
            FormId = 0x40000000u | (uint)(id - 1),
            RecordType = signature,
            EditorId = "MONSTER_" + name,
            FullName = name,
            Fields = new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["Id"] = id
            }
        };
    }
}
