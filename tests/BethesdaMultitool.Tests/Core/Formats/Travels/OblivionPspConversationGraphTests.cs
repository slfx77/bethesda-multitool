using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Travels.OblivionPspConversationFixtures;

namespace BethesdaMultitool.Tests.Core.Formats.Travels;

/// <summary>
///     The stored edges of an Oblivion PSP conversation and the States they reach (<see cref="OblivionPspConversationGraph" />)
///     on synthetic resources written by <see cref="OblivionPspConversationFixtures" /> and read by the committed reader;
///     nothing reads game data. Every expected edge and index is a literal worked out from the fixture's own values
///     (<c>TestOutput/mobile-20261111/PSP-CONV/design/DESIGN-P5.md</c> section 5.1).
/// </summary>
public sealed class OblivionPspConversationGraphTests
{
    private const OblivionPspConversationEdgeKind LineTarget = OblivionPspConversationEdgeKind.LineTarget;
    private const OblivionPspConversationEdgeKind ChoiceTarget = OblivionPspConversationEdgeKind.ChoiceTarget;
    private const OblivionPspConversationEdgeKind AsNumber = OblivionPspConversationEdgeKind.ChoiceTargetAsNumber;
    private const OblivionPspConversationEdgeKind Next = OblivionPspConversationEdgeKind.Next;

    private static readonly OblivionPspConversationEdge[] LineTargetEdges =
    [
        new(0, LineTarget, 0, 1, 1),
        new(0, Next, -1, 255, -1),
        new(1, LineTarget, 0, 255, -1),
        new(1, Next, -1, 255, -1),
        new(2, LineTarget, 0, 255, -1),
        new(2, Next, -1, 255, -1)
    ];

    private static readonly OblivionPspConversationEdge[] IndexEdges =
    [
        new(0, ChoiceTarget, 0, 1, 1),
        new(0, AsNumber, 0, 1, -1),
        new(0, Next, -1, 255, -1),
        new(1, Next, -1, 255, -1),
        new(2, Next, -1, 255, -1)
    ];

    private static readonly OblivionPspConversationEdge[] DyingManEdges =
    [
        new(0, LineTarget, 0, 255, -1),
        new(0, ChoiceTarget, 0, 1, 1),
        new(0, ChoiceTarget, 1, 2, 2),
        new(0, Next, -1, 255, -1),
        new(1, LineTarget, 0, 255, -1),
        new(1, Next, -1, 1, 1),
        new(2, LineTarget, 0, 255, -1),
        new(2, ChoiceTarget, 0, 3, 3),
        new(2, ChoiceTarget, 1, 3, 3),
        new(2, Next, -1, 255, -1),
        new(3, LineTarget, 0, 255, -1),
        new(3, Next, -1, 3, 3)
    ];

    private static readonly int[] OneAndTwo = [1, 2];
    private static readonly int[] ZeroAndOne = [0, 1];
    private static readonly bool[] FirstTwoReached = [true, true, false];

    /// <summary>
    ///     G1, H24: a line target of 1 is the only edge into State 1, so State 2 alone is not reached; with that target 255,
    ///     States 1 and 2. Catches a graph without line edges.
    /// </summary>
    [Fact]
    public void H24_LineTarget_IsAnEdge()
    {
        var graph = GraphOf(H24, ThreeStates(1, 0xFF));
        var control = GraphOf(H24, ThreeStates(0xFF, 0xFF));

        Assert.Equal(LineTargetEdges, graph.Edges);
        Assert.Equal(0, graph.StartState);
        Assert.Equal(2, Assert.Single(graph.NotReached));
        Assert.Equal(0, graph.EdgesNamingNoState);
        Assert.Equal(OneAndTwo, control.NotReached);
    }

    /// <summary>G2, H1C: a next of 1 is the only edge into State 1; with next 255, States 1 and 2. Catches next left out.</summary>
    [Fact]
    public void H1C_Next_IsAnEdge()
    {
        var graph = GraphOf(H1C, ThreeStates(0xFF, 1));
        var control = GraphOf(H1C, ThreeStates(0xFF, 0xFF));

        Assert.Equal(6, graph.Edges.Count);
        Assert.Contains(new OblivionPspConversationEdge(0, Next, -1, 1, 1), graph.Edges);
        Assert.Equal(2, Assert.Single(graph.NotReached));
        Assert.Equal(OneAndTwo, control.NotReached);
    }

    /// <summary>
    ///     G3, States numbered 5, 6 and 7 with a choice of target 1 on the first, start 5: in H28 the target is the State at
    ///     index 1 (its number end names no State, and no line edge exists), so State 2 alone is not reached; in H24 the
    ///     target is the number 1, which no State holds, so States 1 and 2. Catches a number reading in H28 and an index
    ///     reading in H24.
    /// </summary>
    [Fact]
    public void H28_ChoiceTarget_IsAnIndex_H24_ANumber()
    {
        var h28 = GraphOf(H28, FiveSixSeven());
        var h24 = GraphOf(H24, FiveSixSeven());

        Assert.Equal(IndexEdges, h28.Edges);
        Assert.Equal(OblivionPspConversationFamily.H28, h28.Family);
        Assert.Equal(2, Assert.Single(h28.NotReached));
        Assert.Equal(0, h28.EdgesNamingNoState);

        var choice = Assert.Single(h24.Edges, static edge => edge.Kind == ChoiceTarget);
        Assert.Equal(new OblivionPspConversationEdge(0, ChoiceTarget, 0, 1, -1), choice);
        Assert.True(choice.NamesNoState);
        Assert.Equal(1, h24.EdgesNamingNoState);
        Assert.Equal(OneAndTwo, h24.NotReached);
    }

    /// <summary>
    ///     G4, H28, States numbered 0, 5 and 1, a choice of target 1 on the first: the index end is State index 1 and the
    ///     number end State index 2, so every State is reached. Catches an index-only graph (it would leave index 2 out).
    /// </summary>
    [Fact]
    public void H28_ChoiceTarget_AlsoLeavesItsNumberCurrent()
    {
        FixtureState[] states =
        [
            new(0, 0xFF, [new FixtureLine("Text_A")], [new FixtureChoice("Choice_A", 1)]),
            new(5, 0xFF, [new FixtureLine("Text_B")]),
            new(1, 0xFF, [new FixtureLine("Text_C")])
        ];
        var graph = GraphOf(H28, new FixtureConversation("Talk", 0, states));

        Assert.Contains(new OblivionPspConversationEdge(0, ChoiceTarget, 0, 1, 1), graph.Edges);
        Assert.Contains(new OblivionPspConversationEdge(0, AsNumber, 0, 1, 2), graph.Edges);
        Assert.Empty(graph.NotReached);
    }

    /// <summary>G5, H24: States 0 and 1 name each other; the walk ends and State 2 is not reached. Catches a walk that revisits.</summary>
    [Fact]
    public void Cycle_Terminates()
    {
        FixtureState[] states =
        [
            new(0, 0xFF, [new FixtureLine("Text_A")], [new FixtureChoice("Choice_A", 1)]),
            new(1, 0xFF, [new FixtureLine("Text_B")], [new FixtureChoice("Choice_B", 0)]),
            new(2, 0xFF, [new FixtureLine("Text_C")])
        ];
        var graph = GraphOf(H24, new FixtureConversation("Talk", 0, states));

        Assert.Equal(2, Assert.Single(graph.NotReached));
        Assert.Equal(FirstTwoReached, graph.Reached);
    }

    /// <summary>
    ///     G6, the DyingMan shape in H24 (nexts 255, 1, 255, 3; choice targets 1, 2, 3, 3): twelve edges in walking order,
    ///     two of them self edges, and every State reached. Catches a next ignored on its own State, an order other than
    ///     lines, choices, next.
    /// </summary>
    [Fact]
    public void SelfEdges_DyingMan()
    {
        FixtureState[] states =
        [
            new(0, 0xFF, [new FixtureLine("Text_A")], [new FixtureChoice("Choice_A1", 1), new FixtureChoice("Choice_A2", 2)], 1),
            new(1, 1, [new FixtureLine("Text_B")]),
            new(2, 0xFF, [new FixtureLine("Text_C")], [new FixtureChoice("Choice_C1", 3), new FixtureChoice("Choice_C2", 3)]),
            new(3, 3, [new FixtureLine("Text_D")])
        ];
        var graph = GraphOf(H24, new FixtureConversation("DyingMan", 0, states));

        Assert.Equal(DyingManEdges, graph.Edges);
        Assert.Empty(graph.NotReached);
    }

    /// <summary>
    ///     G7, H24: a choice of target 255 ends nothing and is not a target that names no State; State 1 is reached by the
    ///     next 1, and with next 255 it is not. Catches 255 taken as a State number or as a missing one.
    /// </summary>
    [Fact]
    public void ChoiceTarget255_HasNoEnd()
    {
        var graph = GraphOf(H24, ChoiceOf255(1));
        var control = GraphOf(H24, ChoiceOf255(0xFF));

        var choice = Assert.Single(graph.Edges, static edge => edge.Kind == ChoiceTarget);
        Assert.Equal(new OblivionPspConversationEdge(0, ChoiceTarget, 0, 255, -1), choice);
        Assert.False(choice.NamesNoState);
        Assert.Empty(graph.NotReached);
        Assert.Equal(1, Assert.Single(control.NotReached));
    }

    /// <summary>
    ///     G8, H24: a choice target, a line target or a next of 9, which no State holds, is the one edge that names no
    ///     State, and State 1 is not reached. Catches a missing number mapped to a State, or 255 counted as missing.
    /// </summary>
    /// <param name="kind">Which stored byte holds the 9.</param>
    [Theory]
    [InlineData("ChoiceTarget")]
    [InlineData("LineTarget")]
    [InlineData("Next")]
    public void TargetNamingNoState_IsFlagged(string kind)
    {
        ArgumentNullException.ThrowIfNull(kind);
        FixtureState first = kind switch
        {
            "ChoiceTarget" => new(0, 0xFF, [new FixtureLine("Text_A")], [new FixtureChoice("Choice_A", 9)]),
            "LineTarget" => new(0, 0xFF, [new FixtureLine("Text_A", 9)]),
            _ => new(0, 9, [new FixtureLine("Text_A")])
        };
        FixtureState[] states = [first, new(1, 0xFF, [new FixtureLine("Text_B")])];
        var graph = GraphOf(H24, new FixtureConversation("Talk", 0, states));

        Assert.Equal(1, graph.EdgesNamingNoState);
        var flagged = Assert.Single(graph.Edges, static edge => edge.NamesNoState);
        Assert.Equal(Enum.Parse<OblivionPspConversationEdgeKind>(kind), flagged.Kind);
        Assert.Equal((byte)9, flagged.Stored);
        Assert.Equal(1, Assert.Single(graph.NotReached));
    }

    /// <summary>
    ///     G9, H24: a start of 255 or of a number no State holds (12) reaches nothing. Catches the start taken as an index
    ///     (12 is past the State count, 255 would be too).
    /// </summary>
    /// <param name="start">The stored start.</param>
    [Theory]
    [InlineData(255)]
    [InlineData(12)]
    public void StartNamingNoState_ReachesNothing(int start)
    {
        FixtureState[] states =
        [
            new(0, 0xFF, [new FixtureLine("Text_A")], [new FixtureChoice("Choice_A", 1)]),
            new(1, 0xFF, [new FixtureLine("Text_B")])
        ];
        var graph = GraphOf(H24, new FixtureConversation("Talk", (byte)start, states));

        Assert.Equal(-1, graph.StartState);
        Assert.Equal(ZeroAndOne, graph.NotReached);
    }

    /// <summary>
    ///     G10, States numbered 0, 1 and 0 again, choices of target 1 on the first and 2 on the second, start 0: in H24 the
    ///     target 2 names no State and the second State numbered 0 is not reached; in H28 the target 2 is the State at
    ///     index 2, so every State is reached. Catches a repeated number's second State reached by number (H24) or missed by
    ///     index (H28).
    /// </summary>
    [Fact]
    public void SecondStateOfANumber()
    {
        FixtureState[] states =
        [
            new(0, 0xFF, [new FixtureLine("Text_A")], [new FixtureChoice("Choice_A", 1)]),
            new(1, 0xFF, [new FixtureLine("Text_B")], [new FixtureChoice("Choice_B", 2)]),
            new(0, 0xFF, [new FixtureLine("Text_C")])
        ];
        var h24 = GraphOf(H24, new FixtureConversation("Talk", 0, states));
        var h28 = GraphOf(H28, new FixtureConversation("Talk", 0, states));

        var h24Choice = Assert.Single(h24.Edges, static edge => edge.FromState == 1 && edge.Kind == ChoiceTarget);
        Assert.Equal(-1, h24Choice.ToState);
        Assert.True(h24Choice.NamesNoState);
        Assert.Equal(2, Assert.Single(h24.NotReached));
        var h28Choice = Assert.Single(h28.Edges, static edge => edge.FromState == 1 && edge.Kind == ChoiceTarget);
        Assert.Equal(2, h28Choice.ToState);
        Assert.Empty(h28.NotReached);
    }

    /// <summary>
    ///     G11, H28: 255 States numbered 0 to 254 with no line and no choice, State i next i + 1 and State 254 next 0, from
    ///     start 0 and from start 254: 255 next edges and every State reached. Catches a bound below the State count.
    /// </summary>
    /// <param name="start">The stored start.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(254)]
    public void TheBound_255States(int start)
    {
        var states = new FixtureState[255];
        for (var index = 0; index < states.Length; index++)
        {
            states[index] = new FixtureState((byte)index, (byte)(index == 254 ? 0 : index + 1), []);
        }

        var graph = GraphOf(H28, new FixtureConversation("Ring", (byte)start, states));

        Assert.Equal(255, graph.Edges.Count);
        Assert.All(graph.Edges, static edge => Assert.Equal(Next, edge.Kind));
        Assert.Equal(start, graph.StartState);
        Assert.Empty(graph.NotReached);
    }

    /// <summary>
    ///     G13, H24, States numbered 1 and 0, start 0: the start is the State at index 1, so index 0 alone is not reached.
    ///     Catches the stored start taken as an index, or a walk from index 0.
    /// </summary>
    [Fact]
    public void StartNamesALaterIndex()
    {
        FixtureState[] states =
        [
            new(1, 0xFF, [new FixtureLine("Text_A")]),
            new(0, 0xFF, [new FixtureLine("Text_B")])
        ];
        var graph = GraphOf(H24, new FixtureConversation("Talk", 0, states));

        Assert.Equal(1, graph.StartState);
        Assert.Equal(0, Assert.Single(graph.NotReached));
    }

    /// <summary>G12: a conversation of another resource is refused. Catches a graph built on another resource's family.</summary>
    [Fact]
    public void ForeignConversation_Throws()
    {
        var first = Read(Build(H24, [ThreeStates(0xFF, 0xFF)]));
        var second = Read(Build(H28, [FiveSixSeven()]));

        Assert.Throws<ArgumentException>(() =>
            OblivionPspConversationGraph.Of(first, Assert.Single(second.Conversations)));
    }

    // ----- fixtures and helpers -----

    /// <summary>States numbered 0, 1 and 2, start 0: State 0's line target and next as given, the others 255.</summary>
    private static FixtureConversation ThreeStates(byte lineTarget, byte next)
    {
        FixtureState[] states =
        [
            new(0, next, [new FixtureLine("Text_A", lineTarget)]),
            new(1, 0xFF, [new FixtureLine("Text_B")]),
            new(2, 0xFF, [new FixtureLine("Text_C")])
        ];
        return new FixtureConversation("Talk", 0, states);
    }

    /// <summary>States numbered 5, 6 and 7, start 5, a choice of target 1 on the first.</summary>
    private static FixtureConversation FiveSixSeven()
    {
        FixtureState[] states =
        [
            new(5, 0xFF, [new FixtureLine("Text_A")], [new FixtureChoice("Choice_A", 1)]),
            new(6, 0xFF, [new FixtureLine("Text_B")]),
            new(7, 0xFF, [new FixtureLine("Text_C")])
        ];
        return new FixtureConversation("Talk", 5, states);
    }

    /// <summary>Two States numbered 0 and 1, start 0: a choice of target 255 on the first, whose next is given.</summary>
    private static FixtureConversation ChoiceOf255(byte next)
    {
        FixtureState[] states =
        [
            new(0, next, [new FixtureLine("Text_A")], [new FixtureChoice("Choice_A", 0xFF)]),
            new(1, 0xFF, [new FixtureLine("Text_B")])
        ];
        return new FixtureConversation("Talk", 0, states);
    }

    private static OblivionPspConversationGraph GraphOf(Tables tables, FixtureConversation conversation)
    {
        var resource = Read(Build(tables, [conversation]));
        return OblivionPspConversationGraph.Of(resource, Assert.Single(resource.Conversations));
    }

    private static OblivionPspConversationResource Read(Built built)
    {
        var resource = OblivionPspConversationReader.TryRead(built.Payload, out var error);
        Assert.True(error is null, error);
        Assert.NotNull(resource);
        return resource;
    }
}
