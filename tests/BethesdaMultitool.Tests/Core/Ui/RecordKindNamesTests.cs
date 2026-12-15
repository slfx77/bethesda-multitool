using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Ui;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Ui;

/// <summary>
///     The kind words of the record panel's kind line (design P3 section 3.4): one singular per signature, the record
///     tree's own labels made singular, Morrowind's table included, the game's word for ALCH and MGEF, and the
///     signature itself when the table has none.
/// </summary>
public sealed class RecordKindNamesTests
{
    private static readonly (string Signature, string Kind)[] BuilderPairs =
    [
        ("NPC_", "NPC"),
        ("CREA", "Creature"),
        ("BSGN", "Birthsign"),
        ("SKIL", "Skill"),
        ("BODY", "Body Part"),
        ("QUST", "Quest"),
        ("SCPT", "Script"),
        ("CLOT", "Clothing"),
        ("REPA", "Repair Item"),
        ("LOCK", "Lockpick"),
        ("PROB", "Probe"),
        ("MISC", "Misc Item"),
        ("LEVC", "Leveled Creature"),
        ("LEVI", "Leveled Item"),
        ("LTEX", "Land Texture"),
        ("GMST", "Game Setting"),
        ("PROJ", "Projectile"),
        ("SNDG", "Sound Generator"),
        ("LSCR", "Load Screen")
    ];

    /// <summary>
    ///     Each of Morrowind's six rows has the singular of its tree label: "Topics" gives "Topic", "Landscape" stays.
    ///     Near miss: a plural ("Topics") or the signature ("DIAL") on the kind line.
    /// </summary>
    [Fact]
    public void MorrowindTable_EveryRowHasTheSingularOfItsLabel()
    {
        foreach (var row in Tes3RecordCategories.Rows)
        {
            var kind = RecordKindNames.For(row.RecordType, BethesdaGame.Morrowind);
            var singular = row.TypeName.EndsWith('s') ? row.TypeName[..^1] : row.TypeName;
            Assert.Equal(singular, kind);
        }
    }

    /// <summary>A sample of the builder's pairs, Morrowind's and the plugin games' alike.</summary>
    [Fact]
    public void BuilderLabels_AreSingular()
    {
        foreach (var (signature, kind) in BuilderPairs)
        {
            Assert.Equal(kind, RecordKindNames.For(signature, BethesdaGame.Morrowind));
        }
    }

    /// <summary>
    ///     ALCH and MGEF take the word the tree shows for the game: every plugin game's typed "Consumables" and "Base
    ///     Effects", Morrowind's generic "Potions" and "Magic Effects". Near misses: one word for every game, or a
    ///     gate by game family (Oblivion and Skyrim are plugin games whose typed lists the tree labels the same way).
    /// </summary>
    [Theory]
    [InlineData(BethesdaGame.Morrowind, "Potion", "Magic Effect")]
    [InlineData(BethesdaGame.Oblivion, "Consumable", "Base Effect")]
    [InlineData(BethesdaGame.Skyrim, "Consumable", "Base Effect")]
    [InlineData(BethesdaGame.Starfield, "Consumable", "Base Effect")]
    [InlineData(BethesdaGame.Fallout3, "Consumable", "Base Effect")]
    [InlineData(BethesdaGame.FalloutNewVegas, "Consumable", "Base Effect")]
    [InlineData(BethesdaGame.Fallout4, "Consumable", "Base Effect")]
    [InlineData(BethesdaGame.Fallout76, "Consumable", "Base Effect")]
    public void AlchemyAndEffects_TakeTheGamesWord(BethesdaGame game, string alch, string mgef)
    {
        Assert.Equal(alch, RecordKindNames.For("ALCH", game));
        Assert.Equal(mgef, RecordKindNames.For("MGEF", game));
    }

    /// <summary>
    ///     Arena's and Daggerfall's synthesized records take the kind their record view names (ClassicRecordViews,
    ///     CLASSIC-RECORD-VIEWS), by game: an Arena ALOC is a "Location", while a New Vegas ALOC (another record) takes
    ///     the plugin games' word and a signature of the other classic game keeps the signature. Near misses: the kind
    ///     keyed by signature alone, the signature on the kind line.
    /// </summary>
    [Theory]
    [InlineData(BethesdaGame.Arena, "ALOC", "Location")]
    [InlineData(BethesdaGame.Arena, "APRV", "Province")]
    [InlineData(BethesdaGame.Arena, "AINF", "Level")]
    [InlineData(BethesdaGame.Arena, "ATPL", "TEMPLATE.DAT entry")]
    [InlineData(BethesdaGame.Daggerfall, "DREG", "Region")]
    [InlineData(BethesdaGame.Daggerfall, "DLOC", "Location")]
    [InlineData(BethesdaGame.Daggerfall, "DMUS", "Song")]
    [InlineData(BethesdaGame.Daggerfall, "DVID", "Movie")]
    [InlineData(BethesdaGame.FalloutNewVegas, "ALOC", "Audio Location Controller")]
    [InlineData(BethesdaGame.Daggerfall, "APRV", "APRV")]
    [InlineData(BethesdaGame.Arena, "DLOC", "DLOC")]
    public void ClassicRecords_TakeTheKindTheirViewNames(BethesdaGame game, string signature, string kind)
    {
        Assert.Equal(kind, RecordKindNames.For(signature, game));
    }

    /// <summary>An unknown signature is shown as it is, never an empty kind; the match is case-sensitive.</summary>
    [Fact]
    public void UnknownSignature_IsReturnedAsItIs()
    {
        Assert.Equal("ZZZZ", RecordKindNames.For("ZZZZ", BethesdaGame.Skyrim));
        Assert.Equal("dial", RecordKindNames.For("dial", BethesdaGame.Morrowind));
    }
}
