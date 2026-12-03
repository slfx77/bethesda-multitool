using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.VanBuren;
using Xunit;
using F = BethesdaMultitool.Tests.Core.Formats.VanBuren.VanBurenScriptFixtures;

namespace BethesdaMultitool.Tests.Core.Formats.VanBuren;

/// <summary>
///     <see cref="VanBurenSmallScript" /> over images built in code (<see cref="SmallAssembler" />) shaped after the
///     Van Buren prototype's compiled scripts (VB-SCRIPTS; READ 1.1 to 1.5, VERIFY 7 to 42). Every expected value was
///     worked outside the code under test (the package's Python mirror of the assembler, tools/asm.py), and each test
///     names the wrong rule it catches.
/// </summary>
public sealed class VanBurenSmallScriptTests
{
    private static readonly string[] ConversationPublics =
        ["OnStartDialogue", "N1", "NU1_N1", "N2", "NU2_N2", "N3", "NU3_N3"];

    private static readonly string[] ConversationNatives =
    [
        "SetCurrentNodeName", "SetNodeTextFunction", "RegisterReply", "GetGlobal", "Myself", "FloatingSpeechText",
        "RegisterNodeText", "SetGlobal"
    ];

    private static readonly string[] FirstFunctions = ["OnStartDialogue", "N1", "NU1_N1", "RC1_N1", "RL1_N1"];

    private static readonly int?[] ReplyArguments = [2, 5, 356, 384];

    private static readonly int?[] BarkArguments = [null, 7, 5000];

    private static readonly int[] ShapeOpcodes = [46, 126, 125, 127, 121, 11, 129, 89, 48, 89, 48, 130];

    // F3.exe's relocation walk 0x5cc540, transcribed from READ 2.3 (the verify's v_reloc_compare matched it).
    private static readonly int[] NoOperand =
    [
        9, 23, 25, 27, 33, 34, 35, 36, 37, 42, 43, 46, 47, 48, 50, 65, 66, 67, 72, 73, 74, 75, 76, 77, 78, 79, 80, 81,
        82, 83, 84, 85, 86, 89, 90, 93, 94, 95, 96, 97, 98, 99, 100, 101, 102, 103, 104, 107, 108, 111, 112, 113, 116,
        122, 128, 131, 132, 134
    ];

    private static readonly int[] OneOperand =
    [
        1, 2, 3, 4, 5, 6, 7, 8, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 24, 26, 28, 29, 30, 31, 32, 38, 39,
        40, 41, 44, 45, 52, 68, 69, 70, 71, 87, 88, 91, 92, 105, 106, 109, 110, 114, 115, 117, 118, 119, 120, 121, 123,
        133
    ];

    private static readonly int[] Relocated = [49, 51, 53, 54, 55, 56, 57, 58, 59, 60, 61, 62, 63, 64, 129];

    /// <summary>
    ///     The conversation's header, tables, functions and files: size = the image (3,324), cod 652 (52 + 7 publics
    ///     and 8 natives of 40 bytes), dat 2,856, hea = size, stp = hea + 16,384, cip -1, version 6, flags 2; 25
    ///     functions named by their SYMBOL records; FILE 0 the source and FILE 1 the include; 26 targets, all on an
    ///     instruction. Near misses: 24-byte records (the publics would not land on a PROC), image-relative jump
    ///     targets (stray).
    /// </summary>
    [Fact]
    public void TheConversationWalks_ItsTablesFunctionsAndFilesRead()
    {
        var script = F.ParsedConversation();

        Assert.Equal(3_324, script.Size);
        Assert.Equal(652, script.CodeOffset);
        Assert.Equal(2_856, script.DataOffset);
        Assert.Equal(3_324, script.HeapOffset);
        Assert.Equal(19_708, script.StackTop);
        Assert.Equal(-1, script.MainEntry);
        Assert.Equal(6, script.FileVersion);
        Assert.Equal(6, script.AmxVersion);
        Assert.Equal(VanBurenSmallScript.DebugFlag, script.Flags);
        Assert.Equal(ConversationPublics, script.Publics.Select(static entry => entry.Name));
        Assert.Equal(108u, script.Publics[0].Address);
        Assert.Equal(ConversationNatives, script.Natives.Select(static entry => entry.Name));
        Assert.All(script.Natives, static entry => Assert.Equal(0u, entry.Address));
        Assert.Equal(0, script.LibraryCount);
        Assert.Equal(0, script.TagCount);
        Assert.Equal(25, script.Functions.Count);
        Assert.Equal(FirstFunctions, script.Functions.Take(5).Select(static function => function.Name));
        Assert.Equal(241, script.Instructions.Count);
        Assert.Equal(26, script.TargetCount);
        Assert.Equal(0, script.StrayTargetCount);
        Assert.Equal(F.SourcePath, script.SourcePath);
        Assert.Equal(new VanBurenSmallFile(1, F.IncludePath), script.Files[1]);
        Assert.All(script.Publics, entry => Assert.Contains(script.Functions,
            function => function.Offset == entry.Address && function.Name == entry.Name));
    }

    /// <summary>
    ///     The operand table is F3.exe's, opcode by opcode: no operand, one, one relocated, two (LINE, SRANGE), the
    ///     three variable records, and 0 and 135 up refused. ⚠ BOUNDS (121) takes one operand: a walk that reads it
    ///     with none stays in step on every retail script that holds one, so only this pin catches it. JREL (52) is one
    ///     operand, NOT relocated.
    /// </summary>
    [Fact]
    public void TheOperandTableIsF3Exes()
    {
        for (var opcode = -1; opcode <= 140; opcode++)
        {
            var expected = opcode switch
            {
                124 => VanBurenSmallOperandKind.File,
                126 => VanBurenSmallOperandKind.Symbol,
                125 or 127 => VanBurenSmallOperandKind.Two,
                130 => VanBurenSmallOperandKind.CaseTable,
                _ when Array.IndexOf(NoOperand, opcode) >= 0 => VanBurenSmallOperandKind.None,
                _ when Array.IndexOf(OneOperand, opcode) >= 0 => VanBurenSmallOperandKind.One,
                _ when Array.IndexOf(Relocated, opcode) >= 0 => VanBurenSmallOperandKind.Target,
                _ => VanBurenSmallOperandKind.Invalid
            };
            Assert.Equal(expected, VanBurenSmallOpcode.OperandKind(opcode));
        }

        Assert.Equal(134, NoOperand.Length + OneOperand.Length + Relocated.Length + 5);
        Assert.Equal(VanBurenSmallOperandKind.One, VanBurenSmallOpcode.OperandKind(121));
        Assert.Equal(VanBurenSmallOperandKind.One, VanBurenSmallOpcode.OperandKind(52));
    }

    /// <summary>
    ///     Every operand shape walks to dat: LINE and SRANGE (two cells), SYMBOL (its size), BOUNDS (one), SWITCH to a
    ///     CASETBL of two cases (12 + 8 n bytes); the switch, the default and both cases are 4 targets on instructions.
    ///     Near miss: a CASETBL whose count runs past the code block is refused, not walked into the data.
    /// </summary>
    [Fact]
    public void EveryOperandShapeWalks()
    {
        var shapes = Shapes();

        var script = VanBurenSmallScript.Parse(shapes, "shapes");

        Assert.Equal(ShapeOpcodes, script.Instructions.Select(static instruction => instruction.Opcode));
        Assert.Equal(4, script.TargetCount);
        Assert.Equal(0, script.StrayTargetCount);
        var table = script.Instructions[^1];
        Assert.Equal(2, table.Cases!.Count);
        Assert.Equal(new VanBurenSmallCase(2, script.Instructions[9].Offset), table.Cases![1]);

        BinaryPrimitives.WriteInt32LittleEndian(shapes.AsSpan(184), 1_000);
        Assert.False(VanBurenSmallScript.TryParse(shapes, "shapes", out _, out var error));
        Assert.Contains("case table", error, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A header F3.exe's amx_Init refuses is refused with the reason: the magic read big-endian, a size other than
    ///     the entry's, 24-byte records (Small's default, not this build's), file version 7, AMX version 5, AMX version
    ///     byte 0x80 (amx_Init reads it signed: -128; an unsigned read would load it), flags bit 0 (16-bit characters),
    ///     flags bit 2 (compact, which this reader does not expand), tables out of order.
    /// </summary>
    [Theory]
    [InlineData(4, 2, 0xE0F1, "magic")]
    [InlineData(0, 4, 3_328, "size")]
    [InlineData(10, 2, 24, "records of 24 bytes")]
    [InlineData(6, 1, 7, "file version 7")]
    [InlineData(7, 1, 5, "AMX version 5")]
    [InlineData(7, 1, 0x80, "needing AMX version")]
    [InlineData(8, 2, 3, "16-bit characters")]
    [InlineData(8, 2, 6, "compact encoding")]
    [InlineData(32, 4, 92, "do not tile")]
    public void ARefusedHeaderSaysWhy(int at, int width, int value, string reason)
    {
        var image = F.Conversation();
        switch (width)
        {
            case 1:
                image[at] = (byte)value;
                break;
            case 2:
                BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(at), (ushort)value);
                break;
            default:
                BinaryPrimitives.WriteInt32LittleEndian(image.AsSpan(at), value);
                break;
        }

        Assert.False(VanBurenSmallScript.TryParse(image, "Talk", out _, out var error));
        Assert.Contains(reason, error, StringComparison.Ordinal);
        Assert.Throws<InvalidDataException>(() => VanBurenSmallScript.Parse(image, "Talk"));
    }

    /// <summary>
    ///     The walk stops on an opcode F3.exe refuses (0, 135) and on an instruction cut by the data block: a LINE
    ///     whose second cell lies past dat (a one-cell LINE would have walked on and read the data as code).
    /// </summary>
    [Fact]
    public void TheWalkStopsWhereF3ExesWould()
    {
        var tiny = Tiny();
        Assert.True(VanBurenSmallScript.TryParse(tiny, "tiny", out var script, out _));
        Assert.Equal(5, script.Instructions.Count);

        var refused = Tiny();
        BinaryPrimitives.WriteInt32LittleEndian(refused.AsSpan(76), 135);
        Assert.False(VanBurenSmallScript.TryParse(refused, "tiny", out _, out var error));
        Assert.Contains("opcode 135", error, StringComparison.Ordinal);

        BinaryPrimitives.WriteInt32LittleEndian(refused.AsSpan(76), 0);
        Assert.False(VanBurenSmallScript.TryParse(refused, "tiny", out _, out error));
        Assert.Contains("opcode 0", error, StringComparison.Ordinal);

        var cut = Tiny();
        BinaryPrimitives.WriteInt32LittleEndian(cut.AsSpan(16), 92);
        Assert.False(VanBurenSmallScript.TryParse(cut, "tiny", out _, out error));
        Assert.Contains("runs past", error, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The pushes replay as the compiler writes them: RegisterReply(2, 5, "RA2_N2", "RL2_N2") in NU2_N2 with a byte
    ///     count of 16 (the first argument first); the bark's first argument is Myself()'s result, no constant; a CALL
    ///     pops its byte count of 0 and no STACK follows, so the next call reads its own pushes. Near misses: arguments
    ///     read last first ([384, 356, 5, 2]), a CALL leaving its count on the stack.
    /// </summary>
    [Fact]
    public void TheCallsReplayAsTheCompilerPushes()
    {
        var script = F.ParsedConversation();
        var calls = script.Calls;

        var reply = Assert.Single(calls, call => call is { Native: true, Name: "RegisterReply" } &&
                                                script.Functions[call.Function].Name == "NU2_N2" &&
                                                call.Argument(0) == 2);
        Assert.Equal(ReplyArguments, reply.Arguments);
        Assert.Equal(16, reply.ByteCount);
        Assert.Equal("RA2_N2", script.ReadString(reply.Argument(2)));

        var bark = Assert.Single(calls, static call => call.Name == "FloatingSpeechText");
        Assert.Equal(BarkArguments, bark.Arguments);
        Assert.Equal(3, bark.ArgumentCount);

        var start = calls[0];
        Assert.False(start.Native);
        Assert.Equal("RL1_N1", start.Name);
        Assert.Equal(0, start.ByteCount);
        Assert.Equal(35, calls.Count);
    }

    /// <summary>
    ///     F3.exe refuses a native call whose argument count is not the one it checks: the three-argument
    ///     FloatingSpeechText (it checks 6), not the entity's six-argument one, not RegisterReply's four, and not a
    ///     native whose check was never read (SetGlobal, SendMessage: no count, never guessed).
    /// </summary>
    [Fact]
    public void TheGameRefusesACallOfAnotherArgumentCount()
    {
        var conversation = F.ParsedConversation();
        var entity = VanBurenSmallScript.Parse(F.Entity(), "Talk");

        Assert.True(VanBurenSmallNatives.IsRefused(Assert.Single(conversation.Calls,
            static call => call.Name == "FloatingSpeechText")));
        Assert.False(VanBurenSmallNatives.IsRefused(Assert.Single(entity.Calls,
            static call => call.Name == "FloatingSpeechText")));
        Assert.Single(conversation.Calls, VanBurenSmallNatives.IsRefused);
        Assert.Equal(6, VanBurenSmallNatives.CheckedArgumentCount("FloatingSpeechText"));
        Assert.Null(VanBurenSmallNatives.CheckedArgumentCount("SetGlobal"));
        Assert.Null(VanBurenSmallNatives.CheckedArgumentCount("SendMessage"));
    }

    /// <summary>
    ///     Strings are UNPACKED, one character per cell: "Talked" at data offset 0. Near misses: an unaligned offset,
    ///     an offset past the data, and a packed cell ("Talk" in one cell, 0x6B6C6154) all read as no string.
    /// </summary>
    [Fact]
    public void StringsAreOneCharacterPerCell()
    {
        var conversation = F.ParsedConversation();
        Assert.Equal("Talked", conversation.ReadString(0));
        Assert.Null(conversation.ReadString(2));
        Assert.Null(conversation.ReadString(conversation.DataCells.Count * 4));
        Assert.Null(conversation.ReadString(null));

        var assembler = new SmallAssembler();
        var packed = assembler.Cell(0x6B6C6154);
        assembler.Cell(0);
        assembler.Proc("F").End();
        var script = VanBurenSmallScript.Parse(assembler.Build(), "packed");
        Assert.Null(script.ReadString(packed));
    }

    /// <summary>
    ///     Detection is the magic at +4: the first dword is the image size (3,324 here, the bytes FC 0C 00 00), so the
    ///     tag a .grp listing shows is noise. An INI payload longer than the header (54 bytes, so only its +4 bytes
    ///     refuse it) and a payload shorter than the header are no script.
    /// </summary>
    [Fact]
    public void DetectionIsTheMagicNeverTheTag()
    {
        var conversation = F.Conversation();
        Assert.True(VanBurenSmallScript.IsSmallScript(conversation));
        Assert.Equal(3_324, BinaryPrimitives.ReadInt32LittleEndian(conversation));
        var globals = F.Globals();
        Assert.Equal(54, globals.Length);
        Assert.False(VanBurenSmallScript.IsSmallScript(globals));
        Assert.False(VanBurenSmallScript.IsSmallScript(conversation.AsSpan(0, 51)));
    }

    /// <summary>
    ///     One public function F: LINE, SRANGE, BOUNDS, CONST.pri, SWITCH to a CASETBL (default a, 1 to a, 2 to b) at
    ///     the end of the code; 208 bytes, cod 92, the table's count cell at 184.
    /// </summary>
    private static byte[] Shapes()
    {
        var assembler = new SmallAssembler();
        assembler.Proc("F", true).Line(1).Op(127, 1, 3).Op(121, 2).Op(VanBurenSmallOpcode.ConstPri, 1)
            .Jump(VanBurenSmallOpcode.Switch, "table").Label("a").End().Label("b").End().Label("table")
            .CaseTable(2, "a").Case(1, "a").Case(2, "b");
        return assembler.Build();
    }

    /// <summary>PROC, SYMBOL, ZERO.pri (image offset 76), RETN, LINE (84 to 96); cod 52, dat 96.</summary>
    private static byte[] Tiny()
    {
        var assembler = new SmallAssembler();
        assembler.Proc("F").End().Line(9);
        return assembler.Build();
    }
}
