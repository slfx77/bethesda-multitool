using BethesdaMultitool.Core.Formats.Fallout.Scripts;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Fallout.Scripts;

/// <summary>
///     The script reader's cost fixes (F12-COST-2, COST.md C3a to C3c), each output-identical: the flow reads an
///     <c>if</c>'s else target from the one branch read it already made; the decoder sizes its list from the code's
///     length and still decodes every instruction; the offset index is a binary search over the ascending offsets.
///     Each test names the near miss it fails on.
/// </summary>
public sealed class FalloutScriptReaderCostTests
{
    [Fact]
    public void AnElseTargetIsAConstantOfZeroOrMoreAndNothingElse()
    {
        // Three ifs: to a label (a constant), to 10 + 20 (computed), to -8 (a negative constant). Only the first has
        // an else target, the one ReadTarget gives for each. Near misses: taking the target's operand whatever its
        // kind gives the add's 0, and taking any integer gives -8.
        var file = Read(new FalloutScriptAssembler()
            .Procedure("start", body => body.Begin()
                .Target("end").Int(1).Word(0x802F)
                .Int(10).Int(20).Word(0x8039).Int(1).Word(0x802F)
                .Int(-8).Int(1).Word(0x802F)
                .Label("end").Return()));
        var flow = FalloutScriptFlow.Of(file, file.Procedures[1]);
        var ifs = file.Instructions.Select((instruction, index) => (instruction, index))
            .Where(pair => pair.instruction.Word == 0x802F).ToList();

        Assert.Equal(3, flow.Branches.Count);
        Assert.Equal(file.Instructions[ifs[2].index + 1].Offset, flow.Branches[0].ElseTarget);
        Assert.Null(flow.Branches[1].ElseTarget);
        Assert.Null(flow.Branches[2].ElseTarget);
        Assert.Equal(ifs.Select(pair => file.Reader.ReadTarget(pair.index)),
            flow.Branches.Select(branch => branch.ElseTarget));
        Assert.Equal(flow.Branches[0].ElseTarget, Assert.Single(flow.JumpTargets));
    }

    [Fact]
    public void EveryInstructionIsDecodedPastTheListsFirstCapacity()
    {
        // 300 two-byte words: more instructions than the code's length / 3 + 16 the list starts with. Near miss: a
        // decoder bounded by that first capacity stops short of the last word.
        var file = Read(new FalloutScriptAssembler()
            .Procedure("start", body =>
            {
                body.Begin();
                for (var i = 0; i < 300; i++)
                {
                    body.Word(0x801A);
                }

                body.Return();
            }));
        var code = file.Bytes.Length - file.CodeStart;

        Assert.True(file.Instructions.Count > code / 3 + 16);
        Assert.Equal(5 + 1 + 300 + 7, file.Instructions.Count);
        Assert.Equal(file.Bytes.Length - 2, file.Instructions[^1].Offset);
        Assert.DoesNotContain(file.Conditions, condition => condition.Kind == FalloutScriptConditionKind.OverBound);
    }

    [Fact]
    public void IndexOfFindsEveryInstructionAndNoOffsetInsideOne()
    {
        // Every instruction's offset gives its own index; an offset inside a push's operand, before the code or past
        // the file gives -1. Near miss: a search that answers with the nearest index (the insertion point) gives an
        // index for the operand's offset.
        var file = Read(new FalloutScriptAssembler()
            .Procedure("start", body => body.Begin().Int(7).Word(0x80B8).Int(1).Word(0x801A).Return())
            .Procedure("other", body => body.Begin().Return()));
        var push = file.Instructions.First(instruction => instruction.IsPush && instruction.Offset > file.InitEnd);

        for (var i = 0; i < file.Instructions.Count; i++)
        {
            Assert.Equal(i, file.IndexOf(file.Instructions[i].Offset));
        }

        Assert.Equal(-1, file.IndexOf(push.Offset + 2));
        Assert.Equal(-1, file.IndexOf(file.CodeStart - 2));
        Assert.Equal(-1, file.IndexOf(file.Bytes.Length));
        Assert.Equal(-1, file.IndexOf(-1));
    }

    private static FalloutScriptFile Read(FalloutScriptAssembler assembler)
    {
        Assert.True(FalloutScriptFile.TryParse(assembler.Build(), "C.INT", BethesdaGame.Fallout1, out var file,
            out var error, walkStacks: false), error);
        return file;
    }
}
