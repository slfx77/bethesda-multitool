using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Ui;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Ui;

/// <summary>
///     The game whose words a loaded collection's records take in the record panel's kind line (RecordNamesGame). A
///     Morrowind plugin is built here with IsTes3 set and the game left Unknown: the state the loader built before
///     MW-GAME-IDENTITY (EsmFileAnalyzer read the game from a TES4 header only; Tes3RecordParser copied Unknown into
///     the collection). The loader now sets Morrowind; the hand-built state keeps the framing branch tested.
/// </summary>
public sealed class RecordNamesGameTests
{
    // TES3 framing with no game: the loader's state before MW-GAME-IDENTITY, kept to test the IsTes3 branch.
    private static readonly RecordCollection Tes3Load = new() { IsTes3 = true };

    /// <summary>
    ///     A TES3 load's potion and magic effect are a "Potion" and a "Magic Effect". Near miss: the package's first
    ///     route, RecordKindNames.For(signature, records.Game), which on this hand-built collection (Game Unknown)
    ///     reads "Consumable" and "Base Effect" (asserted below, so the test shows the difference it guards).
    /// </summary>
    [Fact]
    public void A_tes3_load_takes_morrowind_names()
    {
        Assert.Equal(BethesdaGame.Morrowind, RecordNamesGame.Of(Tes3Load));
        Assert.Equal("Potion", RecordNamesGame.KindOf("ALCH", Tes3Load));
        Assert.Equal("Magic Effect", RecordNamesGame.KindOf("MGEF", Tes3Load));
        Assert.Equal("Consumable", RecordKindNames.For("ALCH", Tes3Load.Game));
    }

    /// <summary>
    ///     A plugin game's collection keeps its own names ("Consumable", "Base Effect"); no collection is Unknown; a
    ///     TES3 load whose game is set (the loader's state since MW-GAME-IDENTITY) still answers Morrowind. Near miss:
    ///     answering Morrowind for every collection without a game (a Fallout plugin read before its header is known).
    /// </summary>
    [Fact]
    public void Other_collections_keep_their_game()
    {
        var newVegas = new RecordCollection { Game = BethesdaGame.FalloutNewVegas };
        Assert.Equal("Consumable", RecordNamesGame.KindOf("ALCH", newVegas));
        Assert.Equal("Base Effect", RecordNamesGame.KindOf("MGEF", newVegas));
        Assert.Equal(BethesdaGame.Unknown, RecordNamesGame.Of(null));
        Assert.Equal(BethesdaGame.Unknown, RecordNamesGame.Of(new RecordCollection()));
        Assert.Equal(BethesdaGame.Morrowind,
            RecordNamesGame.Of(new RecordCollection { IsTes3 = true, Game = BethesdaGame.Morrowind }));
        Assert.Null(RecordNamesGame.KindOf(null, Tes3Load));
    }
}
