using System.Globalization;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Travels;
using BethesdaMultitool.Core.Formats.Travels.View;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the Stormhold and Dawnstar actors' pictures on the two retail JARs: the
///     list (41 + 6 and 42 + 9 actors), every monster type's set and status as the game's tables give it, the people's,
///     the Dawnstar bandits' place where the running game showed a near figure, and two censuses of the records the
///     pictures sit beside.
/// </summary>
/// <remarks>
///     <para>
///         <b>Independent values.</b> The counts: 41 and 42 monster rows (Measured, TravelsTableRetailTests), 6 and 9
///         people (TravelsObjectRules). The statuses: Stormhold's near types 36, 37 and 40 meet a picture the game's table
///         lacks; Dawnstar's types 11 to 40 carry the loader caveat; every other type's pictures ship (TravelsObjectArt's
///         tables; TestOutput/mobile-20261111/TRV-ACTORS/spec/COLUMNS.md Q4 (b)). The bandits' place: a capture of the
///         running Dawnstar showed a near figure's top-left at (43, 48) and its last row at 155 (Measured,
///         TestOutput/mobile-20261111/TRAVELS-3D/emulator/COMPARE-MAP.md, as docs/formats/reference/travels-mobile.md
///         section "Stormhold and Dawnstar: objects" restates), which <c>ban_male_body.png</c>, 144 x 108 at (43, 48),
///         reaches (48 + 108 - 1 = 155); the female rows' body, 102 x 108 at (43, 49), reaches row 156, past the view
///         area (TravelsScreenCommandTests' measured sizes). No width is asserted: whether a sheet's edge columns are
///         opaque is not known.
///     </para>
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class TravelsActorPicturesRetailTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>
    ///     The list: the monster rows in row order, each keyed <c>monster/</c> and 1, 2, ... (the record's Id, the row plus
    ///     1 on every retail row), then the people. Near misses: a monster keyed by its row (<c>monster/0</c>); people
    ///     missing or before the monsters.
    /// </summary>
    /// <param name="game">The game.</param>
    /// <param name="monsters">Its monster rows.</param>
    /// <param name="people">Its people.</param>
    [Theory]
    [InlineData(BethesdaGame.Stormhold, 41, 6)]
    [InlineData(BethesdaGame.Dawnstar, 42, 9)]
    public async Task TheListHoldsEveryMonsterThenThePeople(BethesdaGame game, int monsters, int people)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var records = await LoadAsync(game);

        var list = TravelsActorListBuilder.Build(records, game);

        Assert.Equal(monsters + people, list.Actors.Count);
        Assert.Equal(
            Enumerable.Range(1, monsters).Select(static type => TravelsActorPictures.MonsterKey(type)),
            list.Actors.Take(monsters).Select(static actor => actor.Picture!.Key));
        Assert.All(list.Actors.Skip(monsters), static actor => Assert.Equal("Person", actor.Kind));
    }

    /// <summary>
    ///     Every monster type draws three frames, a near figure inside the view area, with exactly the status its tables
    ///     give: Stormhold 36, 37 and 40 "partly drawn: " and the missing part's reason, Dawnstar 11 to 40 "drawn; " and
    ///     the loader caveat, every other type "drawn" (so no picture is missing or unread). A failure lists each type and
    ///     its status. Near misses: an unread picture ("partly drawn: ... does not hold ..."); a caveat dropped or put on
    ///     the bandits.
    /// </summary>
    /// <param name="game">The game.</param>
    /// <param name="monsters">Its monster rows.</param>
    [Theory]
    [InlineData(BethesdaGame.Stormhold, 41)]
    [InlineData(BethesdaGame.Dawnstar, 42)]
    public async Task EveryMonsterType_DrawsAsItsTablesSay(BethesdaGame game, int monsters)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var jar = Jar(game);
        var list = TravelsActorListBuilder.Build(await LoadAsync(game), game);

        var wrong = new List<string>();
        for (var type = 1; type <= monsters; type++)
        {
            var set = ClassicActorPictureSource.Draw(jar, list.Actors[type - 1].Picture!, Token);
            var near = set.Frames[0];
            TestContext.Current.TestOutputHelper?.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{game} type {type}: near {near.Width} x {near.Height}; {set.Status}"));
            if (set.Frames.Count != 3 || near.Rgba is null || near.Width > TravelsViewTable.Width ||
                near.Height > TravelsViewTable.Height || set.Status != ExpectedStatus(game, type))
            {
                wrong.Add(string.Create(CultureInfo.InvariantCulture, $"type {type}: {set.Status}"));
            }
        }

        // A failure lists each type whose set is not as its tables say.
        Assert.Empty(wrong);
    }

    /// <summary>
    ///     The people: Stormhold's six drawn, the near figure only; Dawnstar's town people drawn with three frames, its
    ///     champions (rows 5 to 8) "not drawn: " and the champions' reason. Near misses: a Stormhold person given middle
    ///     and far frames; a champion drawn.
    /// </summary>
    /// <param name="game">The game.</param>
    /// <param name="monsters">Its monster rows.</param>
    [Theory]
    [InlineData(BethesdaGame.Stormhold, 41)]
    [InlineData(BethesdaGame.Dawnstar, 42)]
    public async Task EveryPerson_DrawsAsTheTablesSay(BethesdaGame game, int monsters)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var jar = Jar(game);
        var list = TravelsActorListBuilder.Build(await LoadAsync(game), game);

        var row = 0;
        foreach (var person in list.Actors.Skip(monsters))
        {
            var set = ClassicActorPictureSource.Draw(jar, person.Picture!, Token);
            if (game == BethesdaGame.Dawnstar && row >= 5)
            {
                Assert.Equal("not drawn: " + TravelsObjectArt.ChampionReason, set.Status);
            }
            else
            {
                Assert.Equal("drawn", set.Status);
                Assert.Equal(game == BethesdaGame.Stormhold ? 1 : 3, set.Frames.Count);
            }

            row++;
        }
    }

    /// <summary>
    ///     Dawnstar's types 1 to 5 (the male bandit row): the near figure's top-left is (43, 48) and its last row 155,
    ///     where the running game showed a near figure, and no part leaves the view area. Near misses: a figure placed at
    ///     the picture's frame start rather than the body's point; a crop that keeps transparent rows.
    /// </summary>
    /// <param name="type">The type.</param>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void DawnstarBandits_StandWhereTheCaptureShowedTheNearFigure(int type)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var figure = Figure(type);

        Assert.Equal(43, figure.Left);
        Assert.Equal(48, figure.Top);
        Assert.Equal(155, figure.Top + figure.Height - 1);
        Assert.False(figure.ReachesPastView);
    }

    /// <summary>
    ///     Dawnstar's types 6 to 10 (the female bandit row): the body, 108 high at row 49, reaches row 156, one row past
    ///     the view area, so the figure is cut there: its last row is 155 and it reaches past the view (review finding
    ///     13). Near miss: a canvas without the view area's bound (last row 156).
    /// </summary>
    /// <param name="type">The type.</param>
    [Theory]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    [InlineData(9)]
    [InlineData(10)]
    public void DawnstarThieves_AreCutAtTheViewArea(int type)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var figure = Figure(type);

        Assert.True(figure.ReachesPastView);
        Assert.True(figure.Top + figure.Height - 1 <= 155,
            string.Create(CultureInfo.InvariantCulture, $"Last row {figure.Top + figure.Height - 1}."));
    }

    /// <summary>
    ///     Over every monster record: <c>Affliction</c> is 0 to 8 (Measured there: COLUMNS.md column 11) and
    ///     <c>AfflictionName</c> is present exactly when it is 1 to 8, with the game's own name. Near misses: a name for 0;
    ///     an ailment table of the other game.
    /// </summary>
    /// <param name="game">The game.</param>
    [Theory]
    [InlineData(BethesdaGame.Stormhold)]
    [InlineData(BethesdaGame.Dawnstar)]
    public async Task Afflictions_AreZeroToEightAndNamedFromOneToEight(BethesdaGame game)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var signature = game == BethesdaGame.Stormhold
            ? StormholdRecordSource.MonsterRecordType
            : DawnstarRecordSource.MonsterRecordType;

        var monsters = (await LoadAsync(game)).Where(record => record.RecordType == signature).ToList();

        Assert.NotEmpty(monsters);
        Assert.All(monsters, record =>
        {
            var value = Assert.IsType<int>(record.Fields[TravelsColumnNames.AfflictionField]);
            Assert.InRange(value, 0, 8);
            var named = record.Fields.TryGetValue(TravelsColumnNames.AfflictionNameField, out var name);
            Assert.Equal(value is >= 1 and <= 8, named);
            if (named)
            {
                Assert.Equal(TravelsColumnNames.AfflictionName(game, value), name);
            }
        });
    }

    /// <summary>
    ///     Over every item record of types 1 to 10: its <c>WeaponValue</c> or <c>ArmorValue</c> is a signed byte, -128 to
    ///     127, as the games read it. How many are negative is written to the test output and not asserted: whether a
    ///     retail weapon or armor stores a byte above 127 is Open (review finding 7); the number reports it.
    /// </summary>
    /// <param name="game">The game.</param>
    [Theory]
    [InlineData(BethesdaGame.Stormhold)]
    [InlineData(BethesdaGame.Dawnstar)]
    public async Task WeaponAndArmorValues_AreSignedBytes(BethesdaGame game)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var signature = game == BethesdaGame.Stormhold
            ? StormholdRecordSource.ItemRecordType
            : DawnstarRecordSource.ItemRecordType;

        var items = (await LoadAsync(game))
            .Where(record => record.RecordType == signature && record.Fields["TypeIndex"] is int typeIndex &&
                             typeIndex is >= 1 and <= 10)
            .ToList();

        Assert.NotEmpty(items);
        var negative = 0;
        foreach (var item in items)
        {
            var field = TravelsColumnNames.PowerField((int)item.Fields["TypeIndex"]!);
            var value = Assert.IsType<int>(item.Fields[field]);
            Assert.InRange(value, -128, 127);
            if (value < 0)
            {
                negative++;
            }
        }

        TestContext.Current.TestOutputHelper?.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"{game}: {items.Count} weapons and armor pieces, {negative} with a negative power value."));
    }

    private static string Require(string? path, string what)
    {
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage(what));
        return path;
    }

    private static string Jar(BethesdaGame game)
    {
        return game == BethesdaGame.Stormhold
            ? Require(RealAssetPaths.Travels.StormholdJar(), "Stormhold JAR")
            : Require(RealAssetPaths.Travels.DawnstarJar(), "Dawnstar JAR");
    }

    private static async Task<List<GenericEsmRecord>> LoadAsync(BethesdaGame game)
    {
        using var result = await ClassicGameAnalyzer.LoadAsync(Jar(game), Token);
        Assert.Equal(game, result.Records.Game);
        return result.Records.GenericRecords;
    }

    /// <summary>A Dawnstar type's near figure, drawn alone from the JAR's own pictures.</summary>
    private static TravelsFigure Figure(int type)
    {
        var parts = TravelsObjectArt.Dawnstar.NearMonster(type, -1);
        var pictures = TravelsObjectPictures.Read(TravelsViewGame.Dawnstar, Jar(BethesdaGame.Dawnstar),
            parts.Select(static part => part.Picture));
        var figure = TravelsFigures.Compose(parts, pictures);
        Assert.NotNull(figure);
        return figure;
    }

    /// <summary>The status a type's set has by its game's tables (see the type remarks).</summary>
    private static string ExpectedStatus(BethesdaGame game, int type)
    {
        if (game == BethesdaGame.Stormhold)
        {
            return type is 36 or 37 or 40 ? "partly drawn: " + TravelsObjectArt.MissingPartReason : "drawn";
        }

        return type is >= 11 and <= 40 ? "drawn; " + TravelsObjectArt.CrosswiseBandsReason : "drawn";
    }
}
