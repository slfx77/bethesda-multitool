using BethesdaMultitool.Core.Formats.Fallout.Scripts;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Fallout.Scripts;

/// <summary>
///     <c>if</c> and <c>while</c> as VERIFY.md V2 reads them, and the expressions the straight-run rule builds. Near
///     misses named per test: an <c>if</c> that pops its target first, a <c>while</c> that always pops its target, a
///     reader that takes a negated literal for its literal, a call read without its return-address prefix.
/// </summary>
public sealed class FalloutScriptFlowTests
{
    [Fact]
    public void AnIfPopsTheConditionThenTheTargetAndGuardsBothSides()
    {
        // if (local_var(4) == 0) display_msg(...) else display_msg(...). Near miss: an if that pops its target first
        // takes the comparison's value for the else target, which is no constant, and loses the else side.
        var file = Read(new FalloutScriptAssembler()
            .Procedure("start", body => body.Begin()
                .Target("else").Int(4).Word(0x80C1).Int(0).Word(0x8033).Word(0x802F)
                .Label("then").String("yes").Word(0x80B8)
                .Target("end").Word(0x8004)
                .Label("else").String("no").Word(0x80B8)
                .Label("end").Return()));
        var flow = FalloutScriptFlow.Of(file, file.Procedures[1]);
        var branch = Assert.Single(flow.Branches);
        var displays = file.Instructions.Where(i => i.Word == 0x80B8).ToList();

        Assert.Empty(file.Conditions);
        Assert.False(branch.IsWhile);
        Assert.Equal(displays[1].Offset - 6, branch.ElseTarget);
        Assert.Equal("(local_var(4) == 0)", branch.Condition!.Describe(file));
        var then = Assert.Single(flow.GuardsOf(displays[0].Offset));
        Assert.Equal(FalloutScriptGuardSide.Then, then.Side);
        Assert.Equal(branch.Offset, then.IfOffset);
        Assert.False(then.Negated);
        var otherwise = Assert.Single(flow.GuardsOf(displays[1].Offset));
        Assert.Equal(FalloutScriptGuardSide.Else, otherwise.Side);
        Assert.Equal(branch.Offset, otherwise.IfOffset);
        Assert.True(otherwise.Negated);
        Assert.Empty(flow.GuardsOf(file.Instructions[^1].Offset));
        Assert.Single(flow.Ifs);
        Assert.Empty(flow.Whiles);
        Assert.Equal(2, flow.JumpTargets.Count);
    }

    [Fact]
    public void AWhileKeepsItsTargetOnTheStackWhileTrue()
    {
        // The exit target is pushed once before the loop and stays on the stack while the condition holds; the loop
        // jumps back to its condition. Near miss: a while that always pops its target finds the stack one short on
        // the second pass (the walk reports it); here the walk finds nothing.
        var file = Read(new FalloutScriptAssembler()
            .Procedure("start", body => body.Begin()
                .Target("exit")
                .Label("top").Int(3).Word(0x80C1).Word(0x8030)
                .String("again").Word(0x80B8)
                .Target("top").Word(0x8004)
                .Label("exit").Return()));
        var flow = FalloutScriptFlow.Of(file, file.Procedures[1]);
        var loop = Assert.Single(flow.Branches);

        var display = file.Instructions.Single(i => i.Word == 0x80B8).Offset;

        Assert.Empty(file.Conditions);
        Assert.True(loop.IsWhile);
        Assert.Equal(FalloutScriptControlKind.While, loop.Kind);
        Assert.Single(flow.Whiles);
        Assert.Empty(flow.Ifs);

        // The init code ends with a jump too: the loop's back-jump is the LAST 8004 of the file.
        Assert.Equal(file.Instructions.Last(i => i.Word == 0x8004).End, loop.ElseTarget);
        Assert.Empty(flow.GuardsOf(display)); // a while is a kind of its own, never a guard
        Assert.Equal(loop, Assert.Single(flow.LoopsOf(display)));
    }

    [Fact]
    public void TheStaticCallListNamesCallerCalleeAndGuard()
    {
        // The script-wide static call list: start calls Node001 on the then side of one if; procedure 0, which
        // shares start's body, is not read twice.
        var file = Read(new FalloutScriptAssembler()
            .Procedure("start", body => body.Begin()
                .Target("after").Int(1).Word(0x80C1).Word(0x802F)
                .Call(2, 0)
                .Label("after").Return())
            .Procedure("Node001", body => body.Begin().Return()));
        var calls = FalloutScriptFlow.StaticCallsOf(file);
        var branch = Assert.Single(FalloutScriptFlow.Of(file, file.Procedures[1]).Branches);

        var call = Assert.Single(calls);
        Assert.Equal(1, call.Caller);
        Assert.Equal(2, call.Procedure);
        Assert.False(call.IsDynamic);
        var guard = Assert.Single(call.Guards);
        Assert.Equal(branch.Offset, guard.IfOffset);
        Assert.Equal(FalloutScriptGuardSide.Then, guard.Side);
        Assert.Empty(file.Conditions);
    }

    [Fact]
    public void AProcedureStoredByNameIsACandidate()
    {
        // NCJIMMYJ.Node007's shape: store_global("Node007", 34), the name of a procedure stored into variable 34.
        var file = Read(new FalloutScriptAssembler()
            .Procedure("start", body => body.Begin().String("node001").Int(34).Word(0x8013).Return())
            .Procedure("Node001", body => body.Begin().Return()));

        var stored = Assert.Single(FalloutScriptFlow.StoredNamesOf(file));
        Assert.Equal(34, stored.Variable);
        Assert.Equal("node001", stored.Name);
        Assert.Equal(2, stored.Procedure); // names compare ignoring case
        Assert.Equal(1, stored.Caller);
    }

    [Fact]
    public void ANegatedLiteralIsAConstant()
    {
        // The compiler writes -1 as push 1, negate (start_gdialog's head and background). Near miss: 1.
        var file = Read(new FalloutScriptAssembler()
            .Procedure("start", body => body.Begin().Int(3).Int(1).Word(0x8046).Word(0x80C2).Return()));
        var store = IndexOf(file, 0x80C2);
        var arguments = file.Reader.ReadArgumentsOf(store)!;

        Assert.Equal(2, arguments.Count);
        Assert.True(arguments[0].TryGetInteger(out var index));
        Assert.Equal(3, index);
        Assert.True(arguments[1].TryGetInteger(out var value));
        Assert.Equal(-1, value);
    }

    [Fact]
    public void AMessageOfTwoConstantsIsReadWhole()
    {
        // display_msg(message_str(47, 113)): the text is a message of list 47, number 113.
        var file = Read(new FalloutScriptAssembler()
            .Procedure("start", body => body.Begin().Int(47).Int(113).Word(0x8105).Word(0x80B8).Return()));
        var argument = Assert.Single(file.Reader.ReadArgumentsOf(IndexOf(file, 0x80B8))!);

        Assert.Equal(FalloutScriptExpressionKind.Opcode, argument.Kind);
        Assert.Equal(0x8105, argument.Value);
        Assert.True(argument.Arguments[0].TryGetInteger(out var list));
        Assert.True(argument.Arguments[1].TryGetInteger(out var message));
        Assert.Equal((47, 113), (list, message));
        Assert.Equal("message_str(47, 113)", argument.Describe(file));
    }

    [Fact]
    public void ACallIsReadWithItsReturnAddressPrefix()
    {
        // push return; 800D; the arguments; push count; push index; 8005. Near miss: without the prefix the call's
        // first value would be the return address, read as an argument.
        var file = Read(new FalloutScriptAssembler()
            .Procedure("start", body => body.Begin().Call(2, 1, b => b.Int(7)).Return())
            .Procedure("Node001", body => body.Begin().Return(), arguments: 1));
        var index = IndexOf(file, 0x8005);
        var call = file.Reader.ReadCall(index)!;
        var flow = FalloutScriptFlow.Of(file, file.Procedures[1]);

        Assert.Equal(FalloutScriptExpressionKind.ProcedureCall, call.Kind);
        Assert.True(call.Callee!.TryGetInteger(out var procedure));
        Assert.Equal(2, procedure);
        var argument = Assert.Single(call.Arguments);
        Assert.True(argument.TryGetInteger(out var seven));
        Assert.Equal(7, seven);
        Assert.Equal(0x800D, file.Instructions[call.FirstIndex + 1].Value);
        Assert.Equal("Node001(7)", call.Describe(file));
        var staticCall = Assert.Single(flow.Calls);
        Assert.False(staticCall.IsDynamic);
        Assert.Equal(2, staticCall.Procedure);
        Assert.Empty(file.Conditions);
    }

    [Fact]
    public void ACallWithoutItsPrefixIsNotAStraightRun()
    {
        var file = Read(new FalloutScriptAssembler()
            .Procedure("start", body => body.Begin().Int(0).Int(2).Word(0x8005).Word(0x801A).Return())
            .Procedure("Node001", body => body.Begin().Return()));

        Assert.Null(file.Reader.ReadCall(IndexOf(file, 0x8005)));
    }

    private static int IndexOf(FalloutScriptFile file, int word)
    {
        for (var i = 0; i < file.Instructions.Count; i++)
        {
            if (file.Instructions[i].Word == word)
            {
                return i;
            }
        }

        return -1;
    }

    private static FalloutScriptFile Read(FalloutScriptAssembler assembler)
    {
        Assert.True(FalloutScriptFile.TryParse(assembler.Build(), "F.INT", BethesdaGame.Fallout1, out var file,
            out var error), error);
        return file;
    }
}
