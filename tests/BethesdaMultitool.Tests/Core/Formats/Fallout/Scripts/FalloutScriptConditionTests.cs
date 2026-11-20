using BethesdaMultitool.Core.Formats.Fallout.Scripts;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Fallout.Scripts;

/// <summary>
///     Every tolerated condition (VERIFY.md V6 and V10) from a synthetic script that has it: each script is read and
///     listed, never refused, and the condition is reported where it is. The control is BASIC.INT's shape, which has
///     none: a reader that reported a condition on a sound script, or threw on a broken one, fails here.
/// </summary>
public sealed class FalloutScriptConditionTests
{
    [Fact]
    public void ASoundScriptHasNoCondition()
    {
        var file = FalloutScriptFile.Parse(FalloutScriptFileTests.Basic(), "BASIC.INT", BethesdaGame.Fallout1);

        Assert.Empty(file.Conditions);
        Assert.Equal(0, file.LeakedResults);
    }

    [Fact]
    public void ABodilessProcedureAndAnEmptyBodyAreListedByName()
    {
        // SURF.INT: 68 procedures with body offset 0; one procedure whose body starts at the file's end.
        var file = Read(new FalloutScriptAssembler()
            .Procedure("start", body => body.Begin().Return())
            .Bodiless("surf01")
            .AtEnd("surf07a"));

        Assert.Contains(file.Conditions, c => c.Kind == FalloutScriptConditionKind.BodyOffsetZero && c.Procedure == 2);
        Assert.Contains(file.Conditions, c => c.Kind == FalloutScriptConditionKind.BodyAtEndOfFile && c.Procedure == 3);
        Assert.False(file.Procedures[2].HasBody);
        Assert.False(file.Procedures[3].HasBody);
        var listing = FalloutScriptListing.Write(file, FalloutScriptListingContext.None);
        Assert.Contains("procedure 2 surf01", listing, StringComparison.Ordinal);
        Assert.Contains("no body (offset 0)", listing, StringComparison.Ordinal);
        Assert.Contains("an empty body at the end of the file", listing, StringComparison.Ordinal);
    }

    [Fact]
    public void AScriptOfProcedureZeroAloneThatJumpsIntoTheBootstrapIsListed()
    {
        // MIJERKY and MIJOSHLF: one procedure, and a jump to 0x12, the bootstrap's exit_prog.
        var file = Read(new FalloutScriptAssembler
        {
            OnlyProcedureZero = body => body.Begin().Int(0x12).Word(0x8004)
        });

        Assert.Single(file.Procedures);
        Assert.Contains(file.Conditions, c => c.Kind == FalloutScriptConditionKind.SingleProcedure);
        var jump = Assert.Single(file.Conditions, c => c.Kind == FalloutScriptConditionKind.JumpIntoBootstrap);
        Assert.Equal(file.Instructions[^1].Offset, jump.Offset);
        Assert.Contains("exit program", FalloutScriptListing.Write(file, FalloutScriptListingContext.None),
            StringComparison.Ordinal);
    }

    [Fact]
    public void AnOlderArgumentCountIsReportedAtItsCall()
    {
        // GATEDEMO and SAMMY: start_gdialog (0x80DE, pops 5) compiled with 4 values. Near miss: a table that gave
        // start_gdialog 4 pops reads the script as sound.
        var file = Read(new FalloutScriptAssembler()
            .Procedure("start", body => body.Begin().Word(0x80BC).Int(4).Int(1).Word(0x8046).Int(1).Word(0x8046)
                .Word(0x80DE).Return()));

        var condition = Assert.Single(file.Conditions, c => c.Kind == FalloutScriptConditionKind.ArgumentCountShort);
        Assert.Equal(file.Instructions.Single(i => i.Word == 0x80DE).Offset, condition.Offset);
        // Procedure 0 shares this body; the walk walks its OWNER, procedure 1 (fix pass M2: GLOW4W~1.INT read
        // "in .............." before).
        Assert.Equal(1, condition.Procedure);
        Assert.Contains("start_gdialog takes 5 values and finds 4", condition.Words, StringComparison.Ordinal);
        var listing = FalloutScriptListing.Write(file, FalloutScriptListingContext.None);
        Assert.Contains($"; condition: ArgumentCountShort at 0x{condition.Offset:X4} in start: ", listing,
            StringComparison.Ordinal);
        Assert.Contains("start_gdialog(?, self_obj, 4, -1, -1)", listing, StringComparison.Ordinal);
    }

    [Fact]
    public void ACallWithAnotherArgumentCountIsReported()
    {
        // SCCOP 0x1672: a call passes 0 arguments to a procedure that takes 1.
        var file = Read(new FalloutScriptAssembler()
            .Procedure("start", body => body.Begin().Call(2, 0).Return())
            .Procedure("getArmedPartyMember", body => body.Begin().Return(), arguments: 1));

        var condition = Assert.Single(file.Conditions);
        Assert.Equal(FalloutScriptConditionKind.CallArgumentCount, condition.Kind);
        Assert.Equal(file.Instructions.Single(i => i.Word == 0x8005).Offset, condition.Offset);
        Assert.Contains("getArmedPartyMember", condition.Words, StringComparison.Ordinal);
    }

    [Fact]
    public void AResultNothingPopsIsCountedNotFlagged()
    {
        // DCCRAPS: a local_var result left by an expression without an operator, on one side of an if only.
        var file = Read(new FalloutScriptAssembler()
            .Procedure("start", body => body.Begin().Target("end").Int(0).Word(0x80C1).Word(0x802F)
                .Int(1).Word(0x80C1).Label("end").Return()));

        Assert.Equal(1, file.LeakedResults);
        var condition = Assert.Single(file.Conditions);
        Assert.Equal(FalloutScriptConditionKind.LeakedResult, condition.Kind);
        Assert.Null(condition.Offset);
    }

    [Theory]
    [InlineData((ushort)0x807D, FalloutScriptConditionKind.UndefinedOpcode)]
    [InlineData((ushort)0x1234, FalloutScriptConditionKind.BadWord)]
    internal void ABadWordStopsItsBodyAndShowsTheWord(ushort word, FalloutScriptConditionKind kind)
    {
        // 0x807D is one of the two values no executable registers; 0x1234 has bit 15 clear. The body stops there, the
        // procedure after it is still decoded.
        var file = Read(new FalloutScriptAssembler()
            .Procedure("start", body => body.Begin().Word(word).Return())
            .Procedure("after", body => body.Begin().Return()));

        var condition = Assert.Single(file.Conditions, c => c.Kind == kind);
        Assert.Equal((int)file.Procedures[1].BodyOffset + 2, condition.Offset);
        Assert.Contains(file.Instructions, i => i.Offset == (int)file.Procedures[2].BodyOffset);

        // The stop is reported where it happens; the walk does not run on into the next body (fix pass S8).
        Assert.DoesNotContain(file.Conditions, c => c.Kind == FalloutScriptConditionKind.PathDoesNotReturn);
        Assert.Contains($"{condition.Offset:X4}  ! word {word:X4}",
            FalloutScriptListing.Write(file, FalloutScriptListingContext.None), StringComparison.Ordinal);
    }

    [Fact]
    public void APushCutByTheEndIsReported()
    {
        var file = Read(new FalloutScriptAssembler { Tail = [0xC0, 0x01, 0x00, 0x00] }
            .Procedure("start", body => body.Begin().Return()));

        Assert.Contains(file.Conditions, c => c.Kind == FalloutScriptConditionKind.OperandPastEnd);
    }

    [Fact]
    public void AStringValueStoredUnderANameIsAValue()
    {
        // 0x8015's top operand is a name (identifier table), the one below it a value that may be a string.
        var file = Read(new FalloutScriptAssembler()
            .Identifier("Killian_barter_var")
            .Procedure("start", body => body.Begin().String("a value").Name("Killian_barter_var").Word(0x8015)
                .Return()));

        Assert.Contains(file.Conditions, c => c.Kind == FalloutScriptConditionKind.StringValueAsName);
        Assert.DoesNotContain(file.Conditions, c => c.Kind == FalloutScriptConditionKind.OperandOutsideTable);
        var listing = FalloutScriptListing.Write(file, FalloutScriptListingContext.None);
        Assert.Contains("O_STORE_EXTERNAL(\"a value\", Killian_barter_var)", listing, StringComparison.Ordinal);
    }

    [Fact]
    public void AnOperandThatNamesNoEntryIsShownAsSuch()
    {
        var file = Read(new FalloutScriptAssembler()
            .Procedure("start", body => body.Begin().StringOperand(0x7777).Word(0x80B8).Return()));

        Assert.Contains(file.Conditions, c => c.Kind == FalloutScriptConditionKind.OperandOutsideTable);
        Assert.Contains("display_msg(string 0x7777 (no such entry))",
            FalloutScriptListing.Write(file, FalloutScriptListingContext.None), StringComparison.Ordinal);
    }

    [Fact]
    public void AnOpcodeWhoseEffectIsNotSettledIsMarkedAndStopsTheWalk()
    {
        // 0x802E: the two readers read its effect differently (0,0 against a count then that many values).
        var file = Read(new FalloutScriptAssembler()
            .Procedure("start", body => body.Begin().Word(0x802E).Return()));

        var condition = Assert.Single(file.Conditions);
        Assert.Equal(FalloutScriptConditionKind.EffectNotSettled, condition.Kind);
        Assert.True(file.OpcodeTable.Find(0x802E)!.IsEffectUnsettled);
    }

    [Fact]
    public void ABootstrapThatIsNotTheStandardOneIsReported()
    {
        var file = Read(new FalloutScriptAssembler { BootstrapFirstWord = 0x8003 }
            .Procedure("start", body => body.Begin().Return()));

        Assert.False(file.HasStandardBootstrap);
        Assert.Contains(file.Conditions, c => c.Kind == FalloutScriptConditionKind.NonStandardBootstrap);
    }

    [Fact]
    public void TwoProceduresSharingABodyBeyondProcedureZeroAreReported()
    {
        var file = Read(new FalloutScriptAssembler()
            .Procedure("start", body => body.Begin().Return())
            .Procedure("node1", body => body.Begin().Return())
            .Sharing("node2", 2));

        var condition = Assert.Single(file.Conditions);
        Assert.Equal(FalloutScriptConditionKind.SharedBody, condition.Kind);
        Assert.Equal(3, condition.Procedure);
        Assert.Equal(2, file.Procedures[3].SharesBodyWith);
    }

    [Fact]
    public void AMissingTerminatorIsReported()
    {
        var file = Read(new FalloutScriptAssembler { StringTerminator = 0 }
            .Procedure("start", body => body.Begin().String("x").Word(0x80B8).Return()));

        Assert.Contains(file.Conditions, c => c.Kind == FalloutScriptConditionKind.TableTerminatorMissing);
    }

    private static FalloutScriptFile Read(FalloutScriptAssembler assembler)
    {
        Assert.True(FalloutScriptFile.TryParse(assembler.Build(), "T.INT", BethesdaGame.Fallout1, out var file,
            out var error), error);
        return file;
    }
}
