using System.Globalization;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     Projecting Oblivion mobile's <c>OMAC</c> template records into the classic actor list
///     (<see cref="OblivionMobileActorListBuilder" />) and the game dispatch the Actors tab uses
///     (<see cref="ClassicActorLists" />), on synthetic records. Like the monster list, the projection must not name
///     what the reader declined to name (keys 12 and 16), and it says the values the game shows where they differ from
///     the stored ones (TestOutput/mobile-20261111/OBL-ACTORS/review/REVIEW.md finding 12; OBL-BLOCKS/RESULT.md 55-56,
///     342, 351).
/// </summary>
public sealed class OblivionMobileActorListBuilderTests
{
    /// <summary>The names L1 expects, in FormID order.</summary>
    private static readonly string[] RowOrderNames = ["oh_a (template 3)", "oh_b (template 7)"];

    /// <summary>
    ///     L1: two records given as rows 7 then 3 list in FormID order, each named by its stem and its row, of kind
    ///     Template. Near miss: the input order kept.
    /// </summary>
    [Fact]
    public void Rows_AreTemplatesInRowOrderWithTheirStem()
    {
        var list = OblivionMobileActorListBuilder.Build([Template(7, "/oh_b.cml"), Template(3, "/oh_a.cml")],
            "OblivionMobile");

        Assert.Equal("OblivionMobile", list.GameName);
        Assert.Equal(RowOrderNames, list.Actors.Select(static actor => actor.Name));
        Assert.All(list.Actors, static actor => Assert.Equal("Template", actor.Kind));
        Assert.Equal(0x4E800003u, list.Actors[0].FormId);
        Assert.Equal("Template03", list.Actors[0].EditorId);
    }

    /// <summary>
    ///     L2: keys 12 and 16 are listed as "Key 12" and "Key 16" and marked unnamed; Team keeps its audited name. The Row
    ///     field is the title, not a stat. Near misses: Key 12 named; a "Row" stat.
    /// </summary>
    [Fact]
    public void UnreadKeys_AreMarkedUnnamed()
    {
        var actor = Assert.Single(OblivionMobileActorListBuilder.Build([Template(3, "/oh_a.cml")], "OblivionMobile").Actors);

        Assert.False(Stat(actor, "Key 12").IsNamed);
        Assert.False(Stat(actor, "Key 16").IsNamed);
        Assert.True(Stat(actor, "Team").IsNamed);
        Assert.Equal("Sprite set", actor.Stats[0].Name);
        Assert.DoesNotContain(actor.Stats, static stat => stat.Name == "Row");
    }

    /// <summary>
    ///     L3: a stored range of 0 means the game's default: Detection Range "0 (300 in the game)", Attack Range
    ///     "0 (200 in the game)"; a nonzero range shows as stored. Near miss: the bare 0.
    /// </summary>
    [Fact]
    public void ZeroRanges_SayTheGamesDefaults()
    {
        var actor = Assert.Single(OblivionMobileActorListBuilder.Build([Template(3, "/oh_a.cml")], "OblivionMobile").Actors);
        var ranged = Assert.Single(OblivionMobileActorListBuilder.Build(
            [Template(4, "/oh_b.cml", detectionRange: 250)], "OblivionMobile").Actors);

        Assert.Equal("0 (300 in the game)", Stat(actor, "Detection Range").Value);
        Assert.Equal("0 (200 in the game)", Stat(actor, "Attack Range").Value);
        Assert.Equal("250", Stat(ranged, "Detection Range").Value);
    }

    /// <summary>
    ///     L6 (review finding 12): Strength 30 shows "30 (90 in the game)"; Speed 30 shows "30" (the x 3 is on the six
    ///     attributes only). Near misses: no suffix on Strength; a suffix on Speed.
    /// </summary>
    [Fact]
    public void Attributes_SayTheValueTheGameShows()
    {
        var actor = Assert.Single(OblivionMobileActorListBuilder.Build([Template(3, "/oh_a.cml")], "OblivionMobile").Actors);

        Assert.Equal("30 (90 in the game)", Stat(actor, "Strength").Value);
        Assert.Equal("30", Stat(actor, "Speed").Value);
    }

    /// <summary>
    ///     L4: an atlas the install holds gives a picture of that sprite set; one it does not hold gives none. Near miss:
    ///     a picture for a missing atlas.
    /// </summary>
    [Fact]
    public void APictureIsOfferedOnlyWhenTheAtlasIsPresent()
    {
        var list = OblivionMobileActorListBuilder.Build(
            [Template(3, "/oh_a.cml"), Template(5, "/oh_npc.cml", present: false)], "OblivionMobile");

        Assert.NotNull(list.Actors[0].Picture);
        Assert.Equal("/oh_a.cml", list.Actors[0].Picture?.Key);
        Assert.Equal(OblivionMobileActorListBuilder.PictureGame, list.Actors[0].Picture?.Game);
        Assert.Null(list.Actors[1].Picture);
    }

    /// <summary>
    ///     L5: the dispatch the Actors tab used to hold: Stormhold's SMON and Dawnstar's DMON through the monster list,
    ///     Oblivion mobile's OMAC through the template list, null for a game with no actor table. Near miss: Oblivion
    ///     mobile null (the App's behavior before this package).
    /// </summary>
    [Fact]
    public void ClassicActorLists_DispatchesByGame()
    {
        GenericEsmRecord[] records =
        [
            Monster("SMON", 1, "Skelos"),
            Monster("DMON", 2, "Imp"),
            Template(3, "/oh_a.cml")
        ];

        var stormhold = ClassicActorLists.For(BethesdaGame.Stormhold, records);
        var dawnstar = ClassicActorLists.For(BethesdaGame.Dawnstar, records);
        var oblivion = ClassicActorLists.For(BethesdaGame.OblivionMobile, records);

        Assert.NotNull(stormhold);
        Assert.Equal(7, stormhold.Actors.Count);
        Assert.Equal("Skelos", stormhold.Actors[0].Name);
        Assert.Equal("Monster", stormhold.Actors[0].Kind);
        Assert.NotNull(dawnstar);
        Assert.Equal(10, dawnstar.Actors.Count);
        Assert.Equal("Imp", dawnstar.Actors[0].Name);
        Assert.NotNull(oblivion);
        Assert.Equal("oh_a (template 3)", Assert.Single(oblivion.Actors).Name);
        Assert.Equal("OblivionMobile", oblivion.GameName);
        Assert.Null(ClassicActorLists.For(BethesdaGame.Arena, records));
    }

    private static ClassicActorStat Stat(ClassicActor actor, string name)
    {
        return Assert.Single(actor.Stats, stat => stat.Name == name);
    }

    /// <summary>An <c>OMAC</c> record as the record source writes one (its field order and FormID).</summary>
    private static GenericEsmRecord Template(byte row, string spriteSet, int detectionRange = 0, bool present = true)
    {
        var stem = spriteSet.TrimStart('/').Replace(".cml", string.Empty, StringComparison.Ordinal);
        return new GenericEsmRecord
        {
            FormId = 0x4E800000u | row,
            RecordType = OblivionMobileRecordSource.ActorTemplateRecordType,
            EditorId = "Template" + row.ToString("D2", CultureInfo.InvariantCulture),
            FullName = stem,
            Fields = new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["Row"] = (int)row,
                ["SpriteSet"] = spriteSet,
                ["StringIndex"] = row - 1,
                ["SpriteSetFrom"] = "key 1",
                ["Atlas"] = present ? OblivionMobileRecordSource.AtlasPresent : OblivionMobileRecordSource.AtlasMissing,
                ["Level"] = 5,
                ["Strength"] = 30,
                ["Speed"] = 30,
                ["Key12"] = 0,
                ["Team"] = 1,
                ["DetectionRange"] = detectionRange,
                ["AttackRange"] = 0,
                ["Key16"] = 0
            }
        };
    }

    private static GenericEsmRecord Monster(string signature, uint id, string name)
    {
        return new GenericEsmRecord
        {
            FormId = 0x40000000u | id,
            RecordType = signature,
            EditorId = "MONSTER_" + name,
            FullName = name,
            Fields = new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["Id"] = (int)id
            }
        };
    }
}
