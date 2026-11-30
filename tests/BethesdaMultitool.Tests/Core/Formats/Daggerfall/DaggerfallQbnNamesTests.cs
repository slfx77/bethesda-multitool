using BethesdaMultitool.Core.Formats.Daggerfall;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Daggerfall.DaggerfallQbnFixture;

namespace BethesdaMultitool.Tests.Core.Formats.Daggerfall;

/// <summary>
///     The record names the listing and the name census share: the symbol table first, then QRC macros by hash, then
///     what the install's data names a record as, then the synthetic label.
/// </summary>
public class DaggerfallQbnNamesTests
{
    private static DaggerfallQuestFile Quest(bool withText)
    {
        var sections = new Dictionary<DaggerfallQbnSection, IReadOnlyList<byte[]>>
        {
            [DaggerfallQbnSection.Item] = [Item(0, 0, 4, -1, Hash("prize"))],
            [DaggerfallQbnSection.Npc] =
                [Npc(0, 0x0001, -8, 393, Hash("lord")), Npc(1, 0x0001, -8, 1, Hash("vile"))],
            [DaggerfallQbnSection.Place] =
                [Place(0, 0, 50026, 1, 0, Hash("castfort")), Place(1, 0, 50026, 1, 0, Hash("again"))],
            [DaggerfallQbnSection.Clock] = [Clock(0, 0, 1, Hash("timer"), minutes: (60, 0))],
            [DaggerfallQbnSection.State] = [State(0, false, 0, Hash("timer")), State(1, false, 0, Hash("s1"))],
            [DaggerfallQbnSection.Action] = [ActionRecord(51, 1, -1, Reference(9, 0))]
        };
        var text = withText
            ? DaggerfallTextFixture.TextRsc(
                (1000, DaggerfallTextFixture.Bytes("Bring _prize_ to _castfort_ before _timer_ ends. _vile_ waits.")))
            : null;
        return DaggerfallQuestFile.Create("test0003", text, Build(sections, [Symbol("goldprize", 0, 0)]));
    }

    private static IReadOnlyList<DaggerfallQuestReference> References(DaggerfallQuestFile quest)
    {
        var index = DaggerfallQuestReferenceIndex.Create(
            DaggerfallQuestReferenceIndexTests.Maps(new Dictionary<int, DaggerfallMapsFixture.Location[]>
            {
                [17] = [DaggerfallQuestReferenceIndexTests.DaggerfallCity()]
            }),
            DaggerfallQuestReferenceIndexTests.Factions());
        return index.Resolve(quest.Program!);
    }

    [Fact]
    public void Resolve_TakesTheFirstSourceThatNamesEachRecord()
    {
        var quest = Quest(true);

        var names = DaggerfallQbnNames.Resolve(quest, References(quest));

        // The symbol table beats the QRC macro that also names item 0.
        Assert.Equal("I0:goldprize", names.Of(DaggerfallQbnSection.Item, 0).Display);
        Assert.Equal(DaggerfallQbnNameSource.SymbolTable, names.Of(DaggerfallQbnSection.Item, 0).Source);

        // A macro beats the game data: L0 is "castfort" although MAPS.BSA names its location; P1 is "vile" although
        // FACTION.TXT names individual 1. The clock's macro name reaches the state that shares its hash.
        Assert.Equal("L0:castfort", names.Of(DaggerfallQbnSection.Place, 0).Display);
        Assert.Equal("P1:vile", names.Of(DaggerfallQbnSection.Npc, 1).Display);
        Assert.Equal("C0:timer", names.Of(DaggerfallQbnSection.Clock, 0).Display);
        Assert.Equal("S0:timer", names.Of(DaggerfallQbnSection.State, 0).Display);

        // Game data names what no source names, quoted after '=' because it is not the record's own name.
        Assert.Equal("L1=\"Daggerfall\"", names.Of(DaggerfallQbnSection.Place, 1).Display);
        Assert.Equal("P0=\"Lord Kilbar\"", names.Of(DaggerfallQbnSection.Npc, 0).Display);
        Assert.Equal(DaggerfallQbnNameSource.GameData, names.Of(DaggerfallQbnSection.Npc, 0).Source);
        Assert.Equal("S1", names.Of(DaggerfallQbnSection.State, 1).Display);

        Assert.Equal(
            (1, 4, 2, 1),
            (names.Count(DaggerfallQbnNameSource.SymbolTable), names.Count(DaggerfallQbnNameSource.QrcMacro),
                names.Count(DaggerfallQbnNameSource.GameData), names.Count(DaggerfallQbnNameSource.Synthetic)));
        Assert.Equal(8, names.Records.Count);

        // A record the program does not have keeps its synthetic label.
        Assert.Equal("L9", names.Of(DaggerfallQbnSection.Place, 9).Display);
    }

    [Fact]
    public void Resolve_WithoutTextOrReferences_FallsBackSourceBySource()
    {
        var quest = Quest(false);

        // No QRC: only the symbol table names anything without an index; with one, game data takes the places and the
        // individuals the macros named before.
        var bare = DaggerfallQbnNames.Resolve(quest);
        Assert.Equal((1, 0, 0, 7),
            (bare.Count(DaggerfallQbnNameSource.SymbolTable), bare.Count(DaggerfallQbnNameSource.QrcMacro),
                bare.Count(DaggerfallQbnNameSource.GameData), bare.Count(DaggerfallQbnNameSource.Synthetic)));

        var named = DaggerfallQbnNames.Resolve(quest, References(quest));
        Assert.Equal("L0=\"Daggerfall\"", named.Of(DaggerfallQbnSection.Place, 0).Display);
        Assert.Equal("P1=\"Clavicus Vile\"", named.Of(DaggerfallQbnSection.Npc, 1).Display);
        Assert.Equal(4, named.Count(DaggerfallQbnNameSource.GameData));

        // An undecodable program has no records to name.
        Assert.Empty(DaggerfallQbnNames.Resolve(DaggerfallQuestFile.Create("bad", null, new byte[64])).Records);
    }

    /// <summary>
    ///     A faction person (kind -1) takes its faction's FACTION.TXT name, every name the id declares, quoted after
    ///     '=' as every game-data name is: the owner's answer of 2026-11-23 (ask-df-quest-display-20261123, "show the
    ///     faction as the person's name"). Before it the faction named the value only and the record kept "P0". Near
    ///     misses: a faction type (kind -2) whose value FACTION.TXT also declares as an id (a rule keyed on the value
    ///     alone would call P2 "Clavicus Vile"), a faction id FACTION.TXT lacks (nothing to name P1 with), and a
    ///     faction person the quest's text names by macro (the macro still comes first).
    /// </summary>
    [Fact]
    public void Resolve_AFactionPerson_TakesItsFactionsName_AfterTheTextsOwnName()
    {
        var qrc = DaggerfallTextFixture.TextRsc((1000, DaggerfallTextFixture.Bytes("Ask _contact_ for work.")));
        var quest = DaggerfallQuestFile.Create("test0004", qrc, Build(
            new Dictionary<DaggerfallQbnSection, IReadOnlyList<byte[]>>
            {
                [DaggerfallQbnSection.Npc] =
                [
                    Npc(0, 0x0001, -1, 77, Hash("member")), Npc(1, 0x0001, -1, 5, Hash("stranger")),
                    Npc(2, 0x0001, -2, 1, Hash("kind")), Npc(3, 0x0001, -1, 1, Hash("contact"))
                ],
                [DaggerfallQbnSection.State] = [State(0, false, 0, Hash("s0"))],
                [DaggerfallQbnSection.Action] = [ActionRecord(51, 1, 1000, Reference(9, 0))]
            }));
        var index = DaggerfallQuestReferenceIndex.Create(factions: DaggerfallQuestReferenceIndexTests.Factions());

        var names = DaggerfallQbnNames.Resolve(quest, index.Resolve(quest.Program!));

        var member = names.Of(DaggerfallQbnSection.Npc, 0);
        Assert.Equal("P0=\"The Guildmaster / The Master of Initiates\"", member.Display);
        Assert.Equal(DaggerfallQbnNameSource.GameData, member.Source);
        Assert.Equal("P1", names.Of(DaggerfallQbnSection.Npc, 1).Display);
        Assert.Equal("P2", names.Of(DaggerfallQbnSection.Npc, 2).Display);
        Assert.Equal("P3:contact", names.Of(DaggerfallQbnSection.Npc, 3).Display);
        Assert.Equal(
            (0, 1, 1, 3),
            (names.Count(DaggerfallQbnNameSource.SymbolTable), names.Count(DaggerfallQbnNameSource.QrcMacro),
                names.Count(DaggerfallQbnNameSource.GameData), names.Count(DaggerfallQbnNameSource.Synthetic)));

        // Without the index the faction names nothing.
        Assert.Equal("P0", DaggerfallQbnNames.Resolve(quest).Of(DaggerfallQbnSection.Npc, 0).Display);
    }
}
