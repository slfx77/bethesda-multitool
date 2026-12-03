using BethesdaMultitool.Core.Formats.VanBuren;
using Xunit;
using F = BethesdaMultitool.Tests.Core.Formats.VanBuren.VanBurenScriptFixtures;

namespace BethesdaMultitool.Tests.Core.Formats.VanBuren;

/// <summary>
///     <see cref="VanBurenDialogueScript" /> over the synthetic conversation of <see cref="VanBurenScriptFixtures" />,
///     written as the editor's generated code writes one (READ 1.6 with VERIFY 43 to 48). Every expected value was
///     worked by hand from the fixture's listing (and checked with the package's Python mirror, tools/asm.py); each
///     test names the wrong rule it catches.
/// </summary>
public sealed class VanBurenDialogueScriptTests
{
    private static readonly string[] StartCalls = ["RL1_N1"];

    private static readonly int[] NodeNumbers = [1, 2, 3];

    private static readonly int?[] NodeTwoLines = [2, 3];

    private static readonly string[] NodeTwoActions = ["NA2"];

    private static readonly int?[] NodeTwoReplyIds = [4, 5];

    private static readonly string[] BarkCalls = ["Myself", "FloatingSpeechText"];

    private static VanBurenDialogueScript Read() => VanBurenDialogueScript.Read(F.ParsedConversation());

    /// <summary>
    ///     ⚑ The conversation enters at the link OnStartDialogue CALLs, RL1_N1, and no code calls N1 (VERIFY 46). Near
    ///     miss: the read's first reading, OnStartDialogue calling N1, would make N1 the start and IsCalled(1) true.
    /// </summary>
    [Fact]
    public void TheConversationEntersAtItsStartLink_NeverAtN1()
    {
        var dialogue = Read();

        Assert.True(dialogue.HasStart);
        Assert.Equal(StartCalls, dialogue.StartCalls);
        Assert.Equal("RL1_N1", Assert.Single(dialogue.Start).Function);
        Assert.False(dialogue.IsCalled(1));
        Assert.True(dialogue.IsCalled(2));
        Assert.True(dialogue.IsCalled(3));
    }

    /// <summary>
    ///     RL1_N1's two ways on, in code order: N2 behind LC1_R1_N1 (it calls GetGlobal; LA1_R1_N1 only returns 0, so
    ///     it does nothing), then the end in the else part (Otherwise) behind LC2_R1_N1, which only returns 1, so it
    ///     always holds and is not shown. Near misses: the else part read as a second if (Otherwise false), a stub
    ///     shown as a condition.
    /// </summary>
    [Fact]
    public void ALinkGoesOnInCodeOrder_ItsElsePartOtherwise()
    {
        var ways = Read().Start[0].Alternatives;

        Assert.Equal(2, ways.Count);
        Assert.Equal(VanBurenDialogueEventKind.Node, ways[0].Kind);
        Assert.Equal(2, ways[0].Node);
        Assert.False(ways[0].Otherwise);
        Assert.Equal("LC1_R1_N1", Assert.Single(ways[0].ShownConditions).Name);
        Assert.Null(ways[0].Conditions[0].Constant);
        Assert.Empty(ways[0].ShownActions);
        Assert.True(Assert.Single(ways[0].Actions).DoesNothing);

        Assert.Equal(VanBurenDialogueEventKind.End, ways[1].Kind);
        Assert.True(ways[1].Otherwise);
        Assert.True(Assert.Single(ways[1].Conditions).AlwaysHolds);
        Assert.Empty(ways[1].ShownConditions);
        Assert.Equal("LA2_R1_N1", Assert.Single(ways[1].ShownActions).Name);
        Assert.False(ways[1].Unconditional);
        Assert.Null(Read().Start[0].DirectNode);
    }

    /// <summary>
    ///     N2 names itself ("Node 2") and its reply function (NU2_N2); NA2, called before, is its node action; its two
    ///     lines are ids 2 and 3, the first behind NTC1_N2, the second in the else part behind NTC2_N2 (always). N3 has
    ///     one line, id 6, behind nothing; N1 has none. Near misses: NA2 taken as the first line's action, the second
    ///     line not Otherwise.
    /// </summary>
    [Fact]
    public void ANodeNamesItselfItsReplyFunctionAndItsLines()
    {
        var dialogue = Read();

        Assert.Equal(NodeNumbers, dialogue.Nodes.Select(static node => node.Number));
        var two = dialogue.NodeNumbered(2)!;
        Assert.Equal("N2", two.Function);
        Assert.Equal("Node 2", two.Label);
        Assert.Equal("NU2_N2", two.ReplyFunction);
        Assert.Equal(NodeTwoActions, two.Actions.Select(static call => call.Name));
        Assert.Equal(NodeTwoLines, two.Lines.Select(static line => line.StringId));
        Assert.Equal("NTC1_N2", Assert.Single(two.Lines[0].ShownConditions).Name);
        Assert.False(two.Lines[0].Otherwise);
        Assert.True(two.Lines[1].Otherwise);
        Assert.Empty(two.Lines[1].ShownConditions);

        var three = dialogue.NodeNumbered(3)!;
        Assert.Equal(6, Assert.Single(three.Lines).StringId);
        Assert.True(three.Lines[0].Unconditional);
        Assert.Empty(three.Replies);
        Assert.Empty(dialogue.NodeNumbered(1)!.Lines);
        Assert.Null(dialogue.NodeNumbered(4));
    }

    /// <summary>
    ///     NU2_N2 registers reply 1 (id 4) behind RC1_N2, which always holds, its link RL1_N2 always opening N3 and its
    ///     action RA1_N2 doing nothing; and reply 2 (id 5) behind RC2_N2, which never holds (it returns 0), its action
    ///     RA2_N2 doing something, its link RL2_N2 always ending. N1's one reply names no action ("") and RL1_N1. Near
    ///     misses: a link behind an always-true condition read as conditional (no direct node), ids read zero-based.
    /// </summary>
    [Fact]
    public void AReplyIsRegisteredWithItsActionAndItsLink()
    {
        var dialogue = Read();
        var replies = dialogue.NodeNumbered(2)!.Replies;

        Assert.Equal(NodeTwoReplyIds, replies.Select(static reply => reply.Registration.StringId));
        Assert.Equal(1, replies[0].Registration.ReplyNumber);
        Assert.Empty(replies[0].Registration.ShownConditions);
        Assert.True(replies[0].Action!.DoesNothing);
        Assert.Equal("RL1_N2", replies[0].Link.Function);
        Assert.Equal(3, replies[0].Link.DirectNode);
        Assert.False(replies[0].Link.AlwaysEnds);

        Assert.True(Assert.Single(replies[1].Registration.ShownConditions).NeverHolds);
        Assert.False(replies[1].Action!.DoesNothing);
        Assert.Equal("RA2_N2", replies[1].Action!.Name);
        Assert.True(replies[1].Link.AlwaysEnds);
        Assert.Null(replies[1].Link.DirectNode);

        var start = Assert.Single(dialogue.NodeNumbered(1)!.Replies);
        Assert.Null(start.Action);
        Assert.Equal("RL1_N1", start.Link.Function);
        Assert.Equal(2, start.Link.Alternatives.Count);
        Assert.Equal(3, dialogue.LineCount);
        Assert.Equal(3, dialogue.ReplyCount);
    }

    /// <summary>The calls a function's body makes, in code order; none for a name the script does not hold.</summary>
    [Fact]
    public void AFunctionsCallsAreItsOwn()
    {
        var dialogue = Read();

        Assert.Equal(BarkCalls, dialogue.CallsIn("LA2_R1_N1").Select(static call => call.Name));
        Assert.Empty(dialogue.CallsIn("LA9_R1_N1"));
    }

    /// <summary>Only N and digits name a node function: NU1_N1, NA2, NC2, "N" and "n3" do not.</summary>
    [Theory]
    [InlineData("N1", 1)]
    [InlineData("N12", 12)]
    [InlineData("NU1_N1", null)]
    [InlineData("NA2", null)]
    [InlineData("NC2", null)]
    [InlineData("N", null)]
    [InlineData("n3", null)]
    public void OnlyANodeFunctionHasANodeNumber(string name, int? number)
    {
        Assert.Equal(number, VanBurenDialogueScript.NodeNumber(name));
    }
}
