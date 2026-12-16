using System.Collections.Immutable;
using BethesdaMultitool.Core.Formats.Havok;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Havok;

/// <summary>A graph of two state machines, one inside the other, as the spriggans' effects have it.</summary>
public sealed class Havok2010StartSequenceTests
{
    [Theory]
    [InlineData(1, 7, "Landed")]
    [InlineData(1, 8, "OnHand")]
    [InlineData(2, 7, "Away")]
    public void The_start_states_lead_to_the_sequence(int outer, int inner, string expected) =>
        Assert.Equal(expected, Havok2010StartSequence.Find(Graph(outer, inner)));

    [Fact]
    public void A_start_state_that_is_missing_gives_no_sequence() =>
        Assert.Null(Havok2010StartSequence.Find(Graph(3, 7)));

    private static Havok2010Packfile Graph(int outer, int inner) => new([], [], [],
        [new Havok2010Object(At(1), "hkbBehaviorGraph", 0)], At(1),
        [new Havok2010NamedVariant("hkbBehaviorGraph", "hkbBehaviorGraph", At(1))], [], [], [], [])
    {
        BehaviorGraphs = [new Havok2010BehaviorGraph(At(1), null, "Graph", 0, At(2), null)],
        StateMachines = [Machine(2, outer, 10, 11), Machine(3, inner, 12, 13)],
        StateMachineStates = [State(10, 1, 3), State(11, 2, 20), State(12, 7, 21), State(13, 8, 22)],
        GamebryoSequences =
        [
            new Havok2010GamebryoSequenceGenerator(At(20), "Out", "Away"),
            new Havok2010GamebryoSequenceGenerator(At(21), "In", "Landed"),
            new Havok2010GamebryoSequenceGenerator(At(22), "Hand", "OnHand")
        ]
    };

    private static Havok2010StateMachine Machine(int at, int start, params int[] states) =>
        new(At(at), null, "Machine", null, start, -1, 0, [.. states.Select(static state => (Havok2010Address?)At(state))], null);

    private static Havok2010StateMachineStateInfo State(int at, int id, int generator) =>
        new(At(at), null, ImmutableArray<Havok2010Address?>.Empty, null, null, null, At(generator), "State", id, 1f, true);

    private static Havok2010Address At(int offset) => new(2, offset * 16);
}
