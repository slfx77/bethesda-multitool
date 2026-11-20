using BethesdaMultitool.Core.Formats.Fallout.Scripts;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Fallout.Scripts;

/// <summary>
///     The layout of a Fallout <c>.INT</c> (REPORT.md part 1; VERIFY.md V1, V2) read from bytes the tests assemble by
///     hand. Each test names the near miss it fails on: 20-byte procedure entries, name offsets taken 4 bytes late,
///     string operands taken from S + 8, a 2-byte push operand, procedure 0 sharing "start"'s body by name.
/// </summary>
public sealed class FalloutScriptFileTests
{
    /// <summary>BASIC.INT's shape (fo1-cd, 176 bytes): two procedures, no strings, the compiler's return.</summary>
    internal static byte[] Basic()
    {
        return new FalloutScriptAssembler()
            .Procedure("start", body => body.Begin().Return().Word(0x802A).Word(0x8029).Word(0x801C))
            .Build();
    }

    [Fact]
    public void Parse_ReadsBasicIntsLayout()
    {
        // The worked example of REPORT.md part 1: T = 0x5E (size 0x1A: a 16-byte dots entry, a 6-byte "start"),
        // S = 0x7C, the single word FFFFFFFF at 0x80, the init code at 0x84, start's body at 0x96, 176 bytes.
        // Near misses: 20-byte entries put T at 0x56 and read no name; a name offset 4 late misses both names.
        var bytes = Basic();
        var file = FalloutScriptFile.Parse(bytes, "BASIC.INT", BethesdaGame.Fallout1);

        Assert.Equal(176, bytes.Length);
        Assert.Equal(0x5E, file.Identifiers.Offset);
        Assert.Equal(0x1Au, file.Identifiers.Size);
        Assert.Equal(0x80, file.Strings.Offset);
        Assert.Null(file.Strings.Size);
        Assert.Equal(0x84, file.CodeStart);
        Assert.Equal(0x84u, file.InitOperand);
        Assert.Equal(0x96, file.InitEnd);
        Assert.True(file.HasStandardBootstrap);
        Assert.Equal(2, file.Procedures.Count);
        Assert.Equal("..............", file.Procedures[0].Name);
        Assert.Equal(6u, file.Procedures[0].NameOffset);
        Assert.Equal("start", file.Procedures[1].Name);
        Assert.Equal(0x18u, file.Procedures[1].NameOffset);
        Assert.Equal(0x96u, file.Procedures[1].BodyOffset);
        Assert.Equal(176, file.Procedures[1].BodyEnd);
        Assert.Equal(16, file.Instructions.Count); // init 5, body 8 + the dead 3-word epilogue
        Assert.Empty(file.Conditions);
    }

    [Fact]
    public void Parse_ProcedureZeroSharesProcedureOnesBodyNotStarts()
    {
        // VERIFY.md V1 corrected the report: procedure 0 shares PROCEDURE 1's body, whatever its name. Near miss:
        // sharing by the name "start" finds no owner here (procedure 1 is "talk_p_proc", "start" is procedure 2).
        var bytes = new FalloutScriptAssembler()
            .Procedure("talk_p_proc", body => body.Begin().Return())
            .Procedure("start", body => body.Begin().Return())
            .Build();
        var file = FalloutScriptFile.Parse(bytes, "T.INT", BethesdaGame.Fallout2);

        Assert.Equal(1, file.Procedures[0].SharesBodyWith);
        Assert.Equal(file.Procedures[1].BodyOffset, file.Procedures[0].BodyOffset);
        Assert.Null(file.Procedures[1].SharesBodyWith);
        Assert.Null(file.Procedures[2].SharesBodyWith);
        Assert.Equal((int)file.Procedures[2].BodyOffset, file.Procedures[1].BodyEnd);
        Assert.Empty(file.Conditions);
    }

    [Fact]
    public void Parse_ResolvesStringOperandsAgainstTheStringTablesSizeWord()
    {
        // A 9001 operand is relative to S + 4, the string table's size word. Near miss: relative to S + 8, the first
        // string's operand (6) lands on no entry and the second's on none either.
        var bytes = new FalloutScriptAssembler()
            .Procedure("start", body => body.Begin().String("Hi there").Word(0x80B8).String("Bye").Word(0x80B8)
                .Return())
            .Build();
        var file = FalloutScriptFile.Parse(bytes, "S.INT", BethesdaGame.Fallout1);
        var pushes = file.Instructions.Where(i => i.Word == 0x9001).ToList();

        Assert.Equal(2, pushes.Count);
        Assert.Equal(6u, pushes[0].Operand);
        Assert.Equal("Hi there", file.Strings.Find(pushes[0].Operand!.Value));
        Assert.Equal("Bye", file.Strings.Find(pushes[1].Operand!.Value));
        Assert.Null(file.Strings.Find(pushes[0].Operand!.Value - 4));
        Assert.Empty(file.Conditions);
    }

    [Fact]
    public void Parse_ReadsThePushFamilysThreeWordsWithFourByteOperands()
    {
        // Only dispatch index 1 carries inline data, a BIG-endian u32, and the word keeps its type bits. Near miss: a
        // 2-byte operand stops at the operand's low half (0x0000, bit 15 clear) and reports a bad word.
        var bytes = new FalloutScriptAssembler()
            .Procedure("start", body => body.Begin().Int(-5).Word(0x801A).Float(1.5f).Word(0x801A).String("x")
                .Word(0x801A).Return())
            .Build();
        var file = FalloutScriptFile.Parse(bytes, "P.INT", BethesdaGame.Fallout1);
        var body = file.Instructions.Where(i => i.Offset >= (int)file.Procedures[1].BodyOffset).ToList();

        Assert.Equal((ushort)0xC001, body[1].Word);
        Assert.Equal(unchecked((uint)-5), body[1].Operand);
        Assert.Equal((ushort)0xA001, body[3].Word);
        Assert.Equal(BitConverter.SingleToUInt32Bits(1.5f), body[3].Operand);
        Assert.Equal((ushort)0x9001, body[5].Word);
        Assert.All(new[] { body[1], body[3], body[5] }, i => Assert.Equal(0x8001, i.Value));
        Assert.All(new[] { body[1], body[3], body[5] }, i => Assert.Equal(6, i.Length));
        Assert.Equal(body[1].Offset + 6, body[2].Offset);
        Assert.DoesNotContain(file.Conditions, c => c.Kind == FalloutScriptConditionKind.BadWord);
        Assert.Empty(file.Conditions);
    }

    [Theory]
    [InlineData(0x2D)]
    [InlineData(0)]
    public void TryParse_FailsWhenTheHeaderIsCut(int length)
    {
        Assert.False(FalloutScriptFile.TryParse(Basic().AsMemory(0, length), "CUT.INT", BethesdaGame.Fallout1,
            out _, out var error));
        Assert.Contains("CUT.INT", error, StringComparison.Ordinal);
    }

    [Fact]
    public void TryParse_FailsWhenTheProcedureCountPutsTheTablesPastTheEnd()
    {
        var bytes = Basic();
        bytes[0x2A] = 0x10; // 0x10000002 procedures

        Assert.False(FalloutScriptFile.TryParse(bytes, "N.INT", BethesdaGame.Fallout1, out _, out _));
    }

    [Fact]
    public void TryParse_TakesTheGameAsAnArgumentAndRefusesAnyOther()
    {
        // The game is the install's, never guessed: a game without .INT scripts is refused before the bytes are read.
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            FalloutScriptFile.TryParse(Basic(), "B.INT", BethesdaGame.FalloutNewVegas, out _, out _));
        Assert.Equal(BethesdaGame.Fallout2,
            FalloutScriptFile.Parse(Basic(), "B.INT", BethesdaGame.Fallout2).Game);
    }
}
