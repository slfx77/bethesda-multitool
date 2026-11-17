using System.Text;
using BethesdaMultitool.Core.Formats.Travels.OblivionMobile;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels;

/// <summary>
///     Synthetic vectors for <see cref="OblivionMobileScript" /> and
///     <see cref="OblivionMobileLang" />, shaped after the 32 retail <c>.scr</c> and 13
///     <c>lang_N.txt</c> files surveyed 2026-09-05.
///     <para>
///         Three things carry the weight here and none of them shows up in a "does it parse" check.
///         (1) A text reference is TWO bytes wide in code and ONE byte wide inside a definition
///         block — both branches of both are exercised below, because reading the code form as one
///         byte still decodes the first few instructions before it desyncs. (2) Opcode 34's width
///         depends on its sub-command byte, so one fixture puts all three width classes in a single
///         chunk, where a wrong width shows up as a chunk that does not tile. (3) A chunk may carry
///         decodable bytes AFTER its RET — retail does, once — and those are counted, not thrown on.
///     </para>
/// </summary>
public sealed class OblivionMobileScriptTests
{
    /// <summary>The ids of the stored-id table fixture, in file order (looked up and stored alike).</summary>
    private static readonly int[] StoredIdTableIds = [43, 7];

    /// <summary>The first text byte of each record of the stored-id table fixture.</summary>
    private static readonly int[] StoredIdTableOffsets = [6, 12];

    /// <summary>The lookup ids of the position-keyed <c>lang.dat</c> fixture: the 1-based record positions.</summary>
    private static readonly int[] PositionTableIds = [1, 2];

    /// <summary>The ids the position-keyed <c>lang.dat</c> fixture stores, which its engine never reads.</summary>
    private static readonly int[] PositionTableStoredIds = [0, 9];

    /// <summary>The four UTF-16 units of the modified UTF-8 fixture: U+0000 and a surrogate pair, then 'A'.</summary>
    private static readonly int[] ModifiedUtf8Units = [0x0000, 0xD83D, 0xDE00, 0x0041];

    /// <summary>A class block's skill byte 0x80 and spell byte 0xFE read sign-extended: 0x80 - 256, 0xFE - 256.</summary>
    private static readonly int[] ClassListValues = [-128, -2];

    /// <summary>A shop stock pair 00 FF read sign-extended: 0, then 0xFF - 256.</summary>
    private static readonly int[] ShopStockPairValues = [0, -1];

    /// <summary>
    ///     The audited mnemonic of every opcode 0 to 79, in code order (the 2026-11-12 reading of all
    ///     80 interpreter cases; 60 renamed, 20 kept).
    /// </summary>
    private static readonly string[] AuditedMnemonics =
    [
        "ERR0", "ERR1", "RET", "SAY", "SCREENSIZE",
        "NOP5", "NOP6", "SETCOLLIDE", "LOADMAP", "NOP9",
        "SPLASH", "WAIT", "STATE0", "NOP13", "BINDKEY",
        "SPAWN", "TRIGCELL", "MOVETO", "SETTILE", "PLAYERINPUT",
        "DESPAWN", "WAITSPR", "SETBLOCK", "CALL", "SPRANIM",
        "CAMCENTER", "CAMFOLLOW", "TRIGCELLCLR", "UNBINDKEY", "LOADSCR",
        "NOP30", "NOP31", "ONDEATH", "CLRONDEATH", "SETATTR",
        "NOP35", "TELEPORT", "GIVE", "TAKE", "MSG",
        "MSGCLR", "MOVEX", "MOVEY", "LOADUI", "MAINMENU",
        "SHOPSAVEMENU", "HEADICON", "GENLEVEL", "OP48", "PLACELOOT",
        "TRIGRECT", "TRIGRECTCLR", "WALKTO", "SAYAT", "NOP54",
        "NOP55", "LOADLANG", "NOP57", "SETLEVEL", "SETLOOTDROP",
        "WAITKEY", "ENDING", "NOP62", "NOP63", "SETCOLOR",
        "LEVELUP", "SCROLLTEXT", "RESETTMPL", "EFFECT", "EFFECTLOOP",
        "EFFECTCLR", "SETRESPAWN", "FREEIMG", "PLEASEWAIT", "UNLOCKSTATE",
        "TOGGLEINVULN", "SETHUD", "CREDITS", "COMBATAI", "SETWINGS"
    ];

    private static (byte Id, byte[] Code) Chunk(byte id, params byte[] code)
    {
        return (id, code);
    }

    /// <summary>
    ///     Assembles a script exactly as the format tiles it: the u8 label count, the label table in
    ///     DESCENDING id order with absolute offsets, the definition bytes, then each chunk behind
    ///     its <c>00 &lt;id&gt; 01</c> marker. Chunks are given in ascending id order, which is the
    ///     order their code appears in.
    /// </summary>
    private static byte[] BuildScript((byte Id, byte[] Code)[] chunks, params byte[] definitions)
    {
        var headerLength = 1 + OblivionMobileScript.LabelEntryLength * chunks.Length;
        var offsets = new int[chunks.Length];
        var cursor = headerLength + definitions.Length;
        for (var i = 0; i < chunks.Length; i++)
        {
            cursor += OblivionMobileScript.MarkerLength;
            offsets[i] = cursor;
            cursor += chunks[i].Code.Length;
        }

        var bytes = new List<byte>(cursor) { (byte)chunks.Length };
        for (var i = chunks.Length - 1; i >= 0; i--)
        {
            bytes.Add(chunks[i].Id);
            bytes.Add((byte)(offsets[i] >> 8));
            bytes.Add((byte)offsets[i]);
        }

        bytes.AddRange(definitions);
        for (var i = 0; i < chunks.Length; i++)
        {
            bytes.Add(OblivionMobileScript.MarkerLead);
            bytes.Add(chunks[i].Id);
            bytes.Add(OblivionMobileScript.MarkerTail);
            bytes.AddRange(chunks[i].Code);
        }

        return bytes.ToArray();
    }

    /// <summary>A one-label script: a pickup block, a WAIT, a SETCOLOR and the RET.</summary>
    private static byte[] BuildMinimalScript()
    {
        return BuildScript(
            new[] { Chunk(1, 0x0B, 0x00, 0xC8, 0x40, 0x12, 0x34, 0x56, 0x02) },
            0x1E, 0x06, 0x00, 0x01, 0x02, 0x00, 0x20, 0x1F);
    }

    /// <summary>A shop stock block of <paramref name="pairs" /> pairs <c>01 01</c>: 1E 07, the pairs, 1F.</summary>
    private static byte[] ShopStockBlock(int pairs)
    {
        return [0x1E, 0x07, .. Enumerable.Repeat((byte)0x01, pairs * 2), 0x1F];
    }

    /// <summary>
    ///     The happy path: one label, one block, three instructions, and every byte of the file
    ///     accounted for by header + table + block + marker + code.
    /// </summary>
    [Fact]
    public void MinimalScript_DecodesItsLabelBlockAndInstructions()
    {
        var bytes = BuildMinimalScript();

        var script = OblivionMobileScript.Parse(bytes, "minimal.scr");

        Assert.Equal(bytes.Length, script.Size);
        var label = Assert.Single(script.Labels);
        Assert.Equal(1, label.Id);
        Assert.Equal(script.CodeStart, label.Offset);

        var block = Assert.Single(script.Blocks);
        Assert.Equal(OblivionMobileBlockKind.Pickup, block.Kind);
        Assert.Equal(1, block.Slot);
        Assert.Equal(8, block.Length);
        Assert.Equal(2, block.Fields.Count);
        Assert.Equal(OblivionMobileValueKind.Unsigned, block.Fields[0].ValueKind);
        Assert.Equal(OblivionMobileValueKind.UInt16, block.Fields[1].ValueKind);
        Assert.Equal(0x20, block.Fields[1].Value);

        var chunk = Assert.Single(script.Chunks);
        Assert.Equal(0, chunk.DeadByteCount);
        Assert.Equal(3, chunk.Instructions.Count);
        Assert.Equal("WAIT", chunk.Instructions[0].Mnemonic);
        Assert.Equal(200, chunk.Instructions[0].Operands[0].Value);
        Assert.Equal("SETCOLOR", chunk.Instructions[1].Mnemonic);
        Assert.Equal(0x123456, chunk.Instructions[1].Operands[0].Value);
        Assert.Equal(OblivionMobileScriptOpcodes.Return, chunk.Instructions[2].Opcode);

        // Marker plus code plus everything before it is the whole file: the format tiles exactly.
        Assert.Equal(bytes.Length, chunk.Offset + chunk.Length);
    }

    /// <summary>
    ///     The table is written id N first and label 1 last, while the chunks run the other way. A
    ///     parser that trusted table order for code order would mis-slice every multi-label file.
    /// </summary>
    [Fact]
    public void LabelTable_IsDescendingWhileChunksAscend()
    {
        var bytes = BuildScript(new[] { Chunk(1, 0x28, 0x02), Chunk(2, 0x02) });

        var script = OblivionMobileScript.Parse(bytes, "two.scr");

        Assert.Equal(new[] { 2, 1 }, script.Labels.Select(l => (int)l.Id));
        Assert.Equal(new[] { 1, 2 }, script.Chunks.Select(c => (int)c.Label));
        Assert.True(script.Chunks[0].Offset < script.Chunks[1].Offset);
        Assert.Equal(script.Chunks[0].Offset, script.CodeStart);
        Assert.Equal(2, script.FindChunk(2)!.Label);
        Assert.Null(script.FindChunk(3));
    }

    /// <summary>
    ///     A code text reference is a big-endian u16: <c>0xFxxx</c> is a lang id, any other value is
    ///     an inline LENGTH. Both MSGs here are the same opcode, and the second's four text bytes
    ///     only land right if the length was read as a word.
    /// </summary>
    [Fact]
    public void CodeTextRef_ReadsBothTheLangIdAndTheInlineString()
    {
        var bytes = BuildScript(new[]
        {
            Chunk(
                1,
                0x27, 0xF1, 0x9E, 0x3C, 0x02, 0x00,
                0x27, 0x00, 0x04, (byte)'J', (byte)'u', (byte)'m', (byte)'p', 0x3C, 0x02, 0x00,
                0x02)
        });

        var script = OblivionMobileScript.Parse(bytes, "msg.scr");
        var instructions = script.Chunks[0].Instructions;

        Assert.Equal(3, instructions.Count);
        Assert.Equal(OblivionMobileOperandKind.LangId, instructions[0].Operands[0].Kind);
        Assert.Equal(414, instructions[0].Operands[0].Value);
        Assert.Equal(OblivionMobileOperandKind.InlineText, instructions[1].Operands[0].Kind);
        Assert.Equal("Jump", instructions[1].Operands[0].Text);
        Assert.Equal(414, Assert.Single(script.LangIds));
    }

    /// <summary>
    ///     A zero word in SPAWN's optional name slot means "no text and no bytes": 157 of the 233
    ///     retail SPAWNs take that branch (an unnamed actor), so it is the common case rather than an edge one.
    /// </summary>
    [Fact]
    public void OptionalCodeTextRef_ZeroWordCarriesNoText()
    {
        var bytes = BuildScript(new[] { Chunk(1, 0x0F, 0x00, 0x00, 0x01, 0x0A, 0x03, 0x71, 0x03, 0x90, 0x02) });

        var script = OblivionMobileScript.Parse(bytes, "spawn.scr");
        var spawn = script.Chunks[0].Instructions[0];

        Assert.Equal("SPAWN", spawn.Mnemonic);
        Assert.Equal(OblivionMobileOperandKind.NoText, spawn.Operands[0].Kind);
        Assert.Equal(5, spawn.Operands.Count);
        Assert.Equal(0x0371, spawn.Operands[3].Value);
        Assert.Equal(0x0390, spawn.Operands[4].Value);
        Assert.Empty(script.LangIds);
    }

    /// <summary>
    ///     Inside a definition block the same idea is ONE byte wide: a leading <c>0xF</c> nibble
    ///     opens a two-byte lang reference, anything else is a u8 length. Retail only ever takes the
    ///     lang branch, so both are pinned here.
    /// </summary>
    [Fact]
    public void BlockTextRef_ReadsBothBranchesAtByteWidth()
    {
        var bytes = BuildScript(
            new[] { Chunk(1, 0x02) },
            0x1E, 0x01, 0x00, 0x01, 0x01, 0xF1, 0x6C, 0x05, 0x11, 0x22, 0x33, 0x06, 0x09, 0x00, 0x32, 0x1F,
            0x1E, 0x04, 0x00, 0x02, 0x01, 0x03, (byte)'A', (byte)'x', (byte)'e', 0x1F);

        var script = OblivionMobileScript.Parse(bytes, "items.scr");

        Assert.Equal(2, script.Blocks.Count);
        var name = script.Blocks[0].Fields.Single(f => f.Key == 1);
        Assert.Equal(OblivionMobileValueKind.LangId, name.ValueKind);
        Assert.Equal((ushort)364, name.LangId);
        Assert.Equal(0x112233, script.Blocks[0].Fields.Single(f => f.Key == 5).Value);
        Assert.Equal(OblivionMobileValueKind.Flag, script.Blocks[0].Fields.Single(f => f.Key == 6).ValueKind);
        Assert.Equal(50, script.Blocks[0].Fields.Single(f => f.Key == 9).Value);

        var inline = script.Blocks[1].Fields.Single(f => f.Key == 1);
        Assert.Equal(OblivionMobileValueKind.InlineText, inline.ValueKind);
        Assert.Equal("Axe", inline.Text);
        Assert.Equal(2, script.Blocks[1].Slot);
        Assert.Equal(364, Assert.Single(script.LangIds));
    }

    /// <summary>
    ///     An untyped key in one of the four item tables is read sign-extended — the only way spell
    ///     fields like -50 make sense — while the same byte in a loot row is unsigned.
    /// </summary>
    [Fact]
    public void UntypedBlockBytes_AreSignedForItemTablesAndUnsignedElsewhere()
    {
        var bytes = BuildScript(
            new[] { Chunk(1, 0x02) },
            0x1E, 0x08, 0x00, 0x01, 0x03, 0xCE, 0x1F,
            0x1E, 0x0A, 0x00, 0x01, 0x02, 0xCE, 0x1F);

        var script = OblivionMobileScript.Parse(bytes, "signs.scr");

        Assert.Equal(-50, script.Blocks[0].Fields.Single(f => f.Key == 3).Value);
        Assert.Equal(206, script.Blocks[1].Fields.Single(f => f.Key == 2).Value);
    }

    /// <summary>
    ///     A kind-7 (shop stock) block has no keys: bytes are copied in PAIRS until the terminator,
    ///     and the block's slot stays 0 rather than being read out of the first data byte.
    /// </summary>
    [Fact]
    public void ShopStockBlock_CopiesPairsUntilTheTerminator()
    {
        var bytes = BuildScript(new[] { Chunk(1, 0x02) }, 0x1E, 0x07, 0x01, 0x02, 0x03, 0x04, 0x1F);

        var script = OblivionMobileScript.Parse(bytes, "raw.scr");

        var block = Assert.Single(script.Blocks);
        Assert.Equal(OblivionMobileBlockKind.ShopStock, block.Kind);
        Assert.Equal(0, block.Slot);
        Assert.Equal(new[] { 1, 2, 3, 4 }, block.Fields.Select(f => f.Value));
        Assert.All(block.Fields, f => Assert.Equal(OblivionMobileValueKind.RawByte, f.ValueKind));
    }

    /// <summary>
    ///     Opcode 34's key byte picks the width that follows it: one byte for key 3, a
    ///     big-endian u16 for key 7, and nothing at all for key 1. All three sit in one
    ///     chunk, so a wrong width leaves the chunk not tiling to the file end.
    /// </summary>
    [Fact]
    public void SetAttribute_WidthFollowsItsKeyByte()
    {
        var bytes = BuildScript(new[]
        {
            Chunk(1, 0x22, 0x05, 0x03, 0x09, 0x22, 0x05, 0x07, 0x01, 0x2C, 0x22, 0x05, 0x01, 0x02)
        });

        var script = OblivionMobileScript.Parse(bytes, "setattr.scr");
        var instructions = script.Chunks[0].Instructions;

        Assert.Equal(4, instructions.Count);
        Assert.Equal(4, instructions[0].Length);
        Assert.Equal(3, instructions[0].Operands[1].Value);
        Assert.Equal(9, instructions[0].Operands[1].SubArgument);
        Assert.Equal(5, instructions[1].Length);
        Assert.Equal(300, instructions[1].Operands[1].SubArgument);
        Assert.Equal(3, instructions[2].Length);
        Assert.Null(instructions[2].Operands[1].SubArgument);
    }

    /// <summary>
    ///     The <c>l04_4b.scr</c> shape: a chunk whose RET is followed by five more decodable bytes
    ///     the authoring tool orphaned. They are unreachable, they still tile, and rejecting them
    ///     would mean rejecting a shipped file — so they are reported as a count.
    /// </summary>
    [Fact]
    public void BytesAfterTheReturn_AreCountedAsDeadRatherThanThrown()
    {
        var bytes = BuildScript(new[] { Chunk(1, 0x28, 0x02, 0x00, 0x07, 0x01, 0x28, 0x02) });

        var script = OblivionMobileScript.Parse(bytes, "dead.scr");
        var chunk = Assert.Single(script.Chunks);

        Assert.Equal(5, chunk.DeadByteCount);
        Assert.Equal(5, script.DeadByteCount);
        Assert.Equal(6, chunk.Instructions.Count);
        Assert.Equal(0, chunk.Instructions[2].Opcode);
        Assert.Equal(2, script.OpcodeCensus[OblivionMobileScriptOpcodes.Return]);
    }

    /// <summary>The census counts every decoded instruction, dead ones included.</summary>
    [Fact]
    public void OpcodeCensus_CountsEveryDecodedInstruction()
    {
        var bytes = BuildScript(new[] { Chunk(1, 0x28, 0x28, 0x0B, 0x00, 0x01, 0x02) });

        var script = OblivionMobileScript.Parse(bytes, "census.scr");

        Assert.Equal(2, script.OpcodeCensus[40]);
        Assert.Equal(1, script.OpcodeCensus[11]);
        Assert.Equal(4, script.InstructionCount);
        Assert.Empty(script.BlockCensus);
        Assert.Null(script.OverlayIndex);
    }

    /// <summary>
    ///     Resource names are collected from LOADMAP, LOADSCR and LOADLANG and the image names of
    ///     FREEIMG, de-duplicated in first-use order. LOADMAP's pair travels together because the
    ///     sprite set is only meaningful with its map.
    /// </summary>
    [Fact]
    public void ResourceNames_AreCollectedFromTheLoaders()
    {
        var bytes = BuildScript(new[]
        {
            Chunk(
                1,
                0x08,
                0x08, (byte)'/', (byte)'l', (byte)'0', (byte)'1', (byte)'.', (byte)'j', (byte)'t', (byte)'m',
                0x08, (byte)'/', (byte)'l', (byte)'0', (byte)'1', (byte)'.', (byte)'c', (byte)'m', (byte)'l',
                0x48, 0x00, 0x06, (byte)'/', (byte)'1', (byte)'.', (byte)'p', (byte)'n', (byte)'g',
                0x48, 0x00, 0x06, (byte)'/', (byte)'1', (byte)'.', (byte)'p', (byte)'n', (byte)'g',
                0x1D, 0x06, (byte)'/', (byte)'n', (byte)'.', (byte)'s', (byte)'c', (byte)'r',
                0x38, 0x01, (byte)'x', 0x06,
                0x02)
        });

        var script = OblivionMobileScript.Parse(bytes, "res.scr");

        Assert.Equal(new OblivionMobileMapReference("/l01.jtm", "/l01.cml"), Assert.Single(script.Maps));
        Assert.Equal("/1.png", Assert.Single(script.Images));
        Assert.Equal("/n.scr", Assert.Single(script.LoadedScripts));
        Assert.Equal(6, script.OverlayIndex);
    }

    /// <summary>
    ///     Every opcode 0..79 has a width, so a script from another build that uses one of the 15
    ///     no staged script reaches still decodes instead of desyncing. 79 has a case only in the
    ///     China 2007-9-10 interpreter; 5, 6, 65 and 79 are observed only in that build's scripts.
    /// </summary>
    [Fact]
    public void OpcodeTable_CoversEveryInterpreterCaseAndStopsAtEighty()
    {
        for (byte code = 0; code <= OblivionMobileScriptOpcodes.MaxOpcode; code++)
        {
            Assert.NotNull(OblivionMobileScriptOpcodes.Find(code));
        }

        Assert.Null(OblivionMobileScriptOpcodes.Find(80));
        Assert.Null(OblivionMobileScriptOpcodes.Find(255));

        var observed = Enumerable.Range(0, OblivionMobileScriptOpcodes.MaxOpcode + 1)
            .Count(c => OblivionMobileScriptOpcodes.Find((byte)c)!.Observed);
        Assert.Equal(65, observed);
        Assert.Equal(15, OblivionMobileScriptOpcodes.MaxOpcode + 1 - observed);
        Assert.True(OblivionMobileScriptOpcodes.Find(5)!.Observed);
        Assert.True(OblivionMobileScriptOpcodes.Find(6)!.Observed);
        Assert.True(OblivionMobileScriptOpcodes.Find(65)!.Observed);
        Assert.True(OblivionMobileScriptOpcodes.Find(79)!.Observed);
        Assert.Equal(
            new[] { OblivionMobileOperandForm.ObjectSlot, OblivionMobileOperandForm.UInt8 },
            OblivionMobileScriptOpcodes.Find(79)!.Operands);
    }

    /// <summary>
    ///     Every opcode's mnemonic is the name the interpreter reading gave it, and no two opcodes share
    ///     one (a per-opcode count field keyed by name would merge them). Near miss: the table before
    ///     this change fails at code 1 (OP1) and names 72 LOADIMG and 15 DIALOG.
    /// </summary>
    [Fact]
    public void OpcodeTable_MnemonicsAreTheAuditedNames()
    {
        var names = Enumerable.Range(0, OblivionMobileScriptOpcodes.MaxOpcode + 1)
            .Select(c => OblivionMobileScriptOpcodes.Find((byte)c)!.Mnemonic)
            .ToList();

        Assert.Equal(AuditedMnemonics, names);
        Assert.Equal(80, names.Distinct(StringComparer.Ordinal).Count());
    }

    /// <summary>
    ///     The retail bytes of China 2007-9-10 <c>end_16.scr</c> at byte 627: opcode 79 with a slot
    ///     byte and a value byte, then a SETATTR and the RET. Near miss: a row with one operand
    ///     byte decodes <c>4F 02</c>, then <c>01</c> as ERR1, still tiles, and gives four instructions.
    /// </summary>
    [Fact]
    public void Opcode79_ReadsASlotByteAndAValueByte()
    {
        var bytes = BuildScript(new[] { Chunk(1, 0x4F, 0x02, 0x01, 0x22, 0x02, 0x07, 0x00, 0xC8, 0x02) });

        var script = OblivionMobileScript.Parse(bytes, "end_16.scr");
        var chunk = Assert.Single(script.Chunks);

        Assert.Equal(3, chunk.Instructions.Count);
        var op79 = chunk.Instructions[0];
        Assert.Equal(79, op79.Opcode);
        Assert.Equal("SETWINGS", op79.Mnemonic);
        Assert.Equal(3, op79.Length);
        Assert.Equal(2, op79.Operands.Count);
        Assert.Equal(OblivionMobileOperandKind.ObjectSlot, op79.Operands[0].Kind);
        Assert.Equal(2, op79.Operands[0].Value);
        Assert.Equal(OblivionMobileOperandKind.UInt8, op79.Operands[1].Kind);
        Assert.Equal(1, op79.Operands[1].Value);
        Assert.Equal(OblivionMobileScriptOpcodes.SetAttribute, chunk.Instructions[1].Opcode);
        Assert.Equal(200, chunk.Instructions[1].Operands[1].SubArgument);
        Assert.Equal(OblivionMobileScriptOpcodes.Return, chunk.Instructions[2].Opcode);
        Assert.Equal(0, chunk.DeadByteCount);
        Assert.False(script.OpcodeCensus.ContainsKey(1));
    }

    /// <summary>Sub-command widths are 1 for the common set, 2 for 7/14/15, and 0 for the rest.</summary>
    [Fact]
    public void SubCommandWidths_AreOneTwoOrNothing()
    {
        Assert.Equal(1, OblivionMobileScriptOpcodes.SubCommandOperandWidth(3));
        Assert.Equal(1, OblivionMobileScriptOpcodes.SubCommandOperandWidth(20));
        Assert.Equal(2, OblivionMobileScriptOpcodes.SubCommandOperandWidth(7));
        Assert.Equal(2, OblivionMobileScriptOpcodes.SubCommandOperandWidth(14));
        Assert.Equal(2, OblivionMobileScriptOpcodes.SubCommandOperandWidth(15));
        Assert.Equal(0, OblivionMobileScriptOpcodes.SubCommandOperandWidth(0));
        Assert.Equal(0, OblivionMobileScriptOpcodes.SubCommandOperandWidth(16));
        Assert.Equal(0, OblivionMobileScriptOpcodes.SubCommandOperandWidth(255));
    }

    /// <summary>A label table that runs off the end names the entry and the byte it starts at.</summary>
    [Fact]
    public void LabelTableThatOverrunsTheFile_Throws()
    {
        var bytes = new byte[16];
        bytes[0] = 200;

        var error = Assert.Throws<InvalidDataException>(() => OblivionMobileScript.Parse(bytes, "short.scr"));

        Assert.Contains("short.scr", error.Message, StringComparison.Ordinal);
        Assert.Contains("label table entry", error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A block of a kind the engine has no reader for (3, and 11 and up) ends the block section as the engine's
    ///     loader does: neither it nor the pickup block after it is read, and the bytes from its 0x1E to the label-1
    ///     marker are counted. Bytes: header 4 (count, one table entry); a pickup block at 4 (1E 06 00 01 1F); the
    ///     unknown block at 9 (1E k 00 01 1F); a second pickup block at 14 (1E 06 00 02 1F); the marker at 19 to 21; a
    ///     RET at 22; 23 bytes. Unread: 22 - 3 - 9 = 10. Near misses: the old throw; a reader that resumes after the
    ///     unknown block's 0x1F (two blocks); a count from the kind byte (9) or one that takes in the marker (13).
    /// </summary>
    [Theory]
    [InlineData((byte)3)]
    [InlineData((byte)11)]
    public void UnknownBlockKind_EndsTheBlockSection(byte kind)
    {
        var bytes = BuildScript(
            new[] { Chunk(1, 0x02) },
            0x1E, 0x06, 0x00, 0x01, 0x1F,
            0x1E, kind, 0x00, 0x01, 0x1F,
            0x1E, 0x06, 0x00, 0x02, 0x1F);

        var script = OblivionMobileScript.Parse(bytes, "unread.scr");

        var block = Assert.Single(script.Blocks);
        Assert.Equal(OblivionMobileBlockKind.Pickup, block.Kind);
        Assert.Equal(4, block.Offset);
        Assert.Equal(1, block.Slot);
        Assert.Equal(OblivionMobileBlockKind.Pickup, Assert.Single(script.BlockCensus).Key);
        Assert.Equal((byte?)kind, script.UnreadBlockKind);
        Assert.Equal(10, script.UnreadDefinitionBytes);
        Assert.Equal(22, script.CodeStart);
        Assert.Equal(23, script.Size);
        var instruction = Assert.Single(Assert.Single(script.Chunks).Instructions);
        Assert.Equal(OblivionMobileScriptOpcodes.Return, instruction.Opcode);
    }

    /// <summary>
    ///     After an unknown kind the label check is relaxed to "not before the stop plus the marker", and it still
    ///     refuses a label inside the unread section. Bytes: a pickup block at 4 (1E 06 00 01 1F), a kind-3 block at 9
    ///     (1E 03 00 01 1F), the marker at 14, a RET at 17; the label's offset is then set to 10 (bytes 2 and 3), which
    ///     is before 9 + 3 = 12. Near miss: a reader that drops the check whenever a kind is unread reads a "marker"
    ///     at 7 (01 1F 1E) and throws a different message ("should be introduced by").
    /// </summary>
    [Fact]
    public void UnknownBlockKind_LabelInsideTheUnreadBytes_Throws()
    {
        var bytes = BuildScript(
            new[] { Chunk(1, 0x02) },
            0x1E, 0x06, 0x00, 0x01, 0x1F,
            0x1E, 0x03, 0x00, 0x01, 0x1F);
        bytes[2] = 0x00;
        bytes[3] = 0x0A;

        var error = Assert.Throws<InvalidDataException>(() => OblivionMobileScript.Parse(bytes, "early.scr"));

        Assert.Contains("the definition section ends at byte 9", error.Message, StringComparison.Ordinal);
        Assert.Contains("claims byte 10", error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The engine reads a class's skill and spell list bytes (kind 5 keys 2 and 3) and the shop stock bytes (kind 7)
    ///     sign-extended, and the level generator's script pickup list (kind 9 key 20) unsigned. Bytes: a class block at
    ///     4 (1E 05, key 0 = 1, key 2 = 0x80, key 3 = 0xFE, 1F: 9 bytes), a generator block at 13 (1E 09, key 0 = 1,
    ///     key 20 = 0xFE, 1F: 7 bytes), a shop stock block at 20 (1E 07 00 FF 1F). Expected: -128 and -2 (0x80 - 256,
    ///     0xFE - 256), then 254, then 0 and -1. Near misses: the old unsigned reads (128 and 254; 0 and 255); a reader
    ///     that signs the generator list too (-2).
    /// </summary>
    [Fact]
    public void ClassListsAndShopBytes_AreSigned_GeneratorListUnsigned()
    {
        var bytes = BuildScript(
            new[] { Chunk(1, 0x02) },
            0x1E, 0x05, 0x00, 0x01, 0x02, 0x80, 0x03, 0xFE, 0x1F,
            0x1E, 0x09, 0x00, 0x01, 0x14, 0xFE, 0x1F,
            0x1E, 0x07, 0x00, 0xFF, 0x1F);

        var script = OblivionMobileScript.Parse(bytes, "signs5.scr");

        Assert.Equal(3, script.Blocks.Count);
        var lists = script.Blocks[0].Fields.Where(static f => f.Key is 2 or 3).ToList();
        Assert.Equal(ClassListValues, lists.Select(static f => f.Value));
        Assert.All(lists, static f => Assert.Equal(OblivionMobileValueKind.SignedListItem, f.ValueKind));
        var pickups = script.Blocks[1].Fields.Single(static f => f.Key == 20);
        Assert.Equal(OblivionMobileValueKind.ListItem, pickups.ValueKind);
        Assert.Equal(254, pickups.Value);
        Assert.Equal(OblivionMobileBlockKind.ShopStock, script.Blocks[2].Kind);
        Assert.Equal(20, script.Blocks[2].Offset);
        Assert.Equal(ShopStockPairValues, script.Blocks[2].Fields.Select(static f => f.Value));
    }

    /// <summary>
    ///     This reader's own bound on a shop stock block stays 100 data bytes, the size of the engine's list: 50 pairs
    ///     (block at 4, 2 + 100 + 1 = 103 bytes) are read; a 51st pair is refused at its first byte, 4 + 2 + 100 = 106.
    ///     The game itself holds only 98 data bytes (<see cref="OblivionMobileScript.ShopStockDataCapacity" />); the
    ///     reader does not refuse at 98. Near misses: a bound at 98 refuses the 50 pairs; no bound reads 51.
    /// </summary>
    [Fact]
    public void ShopStock_ReadsUpTo100DataBytes()
    {
        var script = OblivionMobileScript.Parse(BuildScript(new[] { Chunk(1, 0x02) }, ShopStockBlock(50)), "shop100.scr");

        var block = Assert.Single(script.Blocks);
        Assert.Equal(100, block.Fields.Count);
        Assert.Equal(103, block.Length);

        var error = Assert.Throws<InvalidDataException>(
            () => OblivionMobileScript.Parse(BuildScript(new[] { Chunk(1, 0x02) }, ShopStockBlock(51)), "shop102.scr"));

        Assert.Contains("100-entry list at byte 106", error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A u8-length block string of 128 bytes: the game reads that length as a signed byte and its own load fails,
    ///     but this reader still reads it. Kind 0 key 1 is a plain string; kind 4 key 1 takes the inline branch because
    ///     0x80's high nibble is not 0xF. Block: 1E k 00 01 01 80, 128 x 'a', 1F = 135 bytes at 4, so the code starts at
    ///     4 + 135 + 3 = 142. Near misses: a reader that throws at 128; one that reads the length signed (-128).
    /// </summary>
    [Theory]
    [InlineData((byte)0)]
    [InlineData((byte)4)]
    public void BlockStringOf128Bytes_IsReadAsToday(byte kind)
    {
        byte[] definitions = [0x1E, kind, 0x00, 0x01, 0x01, 0x80, .. Enumerable.Repeat((byte)'a', 128), 0x1F];
        var expected = kind == 0 ? OblivionMobileValueKind.Text : OblivionMobileValueKind.InlineText;

        var script = OblivionMobileScript.Parse(BuildScript(new[] { Chunk(1, 0x02) }, definitions), "long.scr");

        var block = Assert.Single(script.Blocks);
        Assert.Equal(135, block.Length);
        Assert.Equal(142, script.CodeStart);
        var name = block.Fields.Single(static f => f.Key == 1);
        Assert.Equal(expected, name.ValueKind);
        Assert.Equal(128, name.Value);
        Assert.Equal(new string('a', 128), name.Text);
    }

    /// <summary>A key at or past a record's slot count would write outside the record.</summary>
    [Fact]
    public void BlockKeyPastTheRecordWidth_Throws()
    {
        var bytes = BuildScript(new[] { Chunk(1, 0x02) }, 0x1E, 0x06, 0x00, 0x01, 0x09, 0x00, 0x1F);

        var error = Assert.Throws<InvalidDataException>(() => OblivionMobileScript.Parse(bytes, "wide.scr"));

        Assert.Contains("key 9", error.Message, StringComparison.Ordinal);
        Assert.Contains("7 slots", error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Opcode 80 and up are ignored by every engine but rejected here: a decoder cannot tell a
    ///     future opcode from a sync it lost three instructions ago.
    /// </summary>
    [Fact]
    public void UnknownOpcode_Throws()
    {
        var bytes = BuildScript(new[] { Chunk(1, 0x50, 0x02) });

        var error = Assert.Throws<InvalidDataException>(() => OblivionMobileScript.Parse(bytes, "op80.scr"));

        Assert.Contains("unknown opcode 80", error.Message, StringComparison.Ordinal);
    }

    /// <summary>An operand that needs bytes the file does not have names the width it wanted.</summary>
    [Fact]
    public void OperandThatRunsPastTheFile_Throws()
    {
        var bytes = BuildScript(new[] { Chunk(1, 0x40, 0x12, 0x34) });

        var error = Assert.Throws<InvalidDataException>(() => OblivionMobileScript.Parse(bytes, "cut.scr"));

        Assert.Contains("SETCOLOR", error.Message, StringComparison.Ordinal);
        Assert.Contains("needs 3 bytes", error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A decoder error names the instruction by its audited mnemonic: FREEIMG declares a 5-byte
    ///     string and the file ends after one. Near miss: the old table's message says LOADIMG.
    /// </summary>
    [Fact]
    public void OperandPastTheFile_NamesTheAuditedMnemonic()
    {
        var bytes = BuildScript(new[] { Chunk(1, 0x48, 0x00, 0x05, 0x2F) });

        var error = Assert.Throws<InvalidDataException>(() => OblivionMobileScript.Parse(bytes, "cut72.scr"));

        Assert.Contains("an operand of FREEIMG", error.Message, StringComparison.Ordinal);
        Assert.Contains("needs 5 bytes", error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The tiling check is the whole proof that the operand widths are right, so a chunk that
    ///     overshoots the next marker must be an error rather than a silent re-sync.
    /// </summary>
    [Fact]
    public void ChunkThatDoesNotTileToTheNextMarker_Throws()
    {
        var bytes = BuildScript(new[] { Chunk(1, 0x40, 0x12), Chunk(2, 0x02) });

        var error = Assert.Throws<InvalidDataException>(() => OblivionMobileScript.Parse(bytes, "overshoot.scr"));

        Assert.Contains("past the next marker", error.Message, StringComparison.Ordinal);
    }

    /// <summary>Every chunk is introduced by <c>00 &lt;id&gt; 01</c>; the id byte is checked too.</summary>
    [Fact]
    public void MarkerThatDoesNotNameItsLabel_Throws()
    {
        var bytes = BuildMinimalScript();
        var script = OblivionMobileScript.Parse(bytes, "minimal.scr");
        bytes[script.CodeStart - 2] = 0x09;

        var error = Assert.Throws<InvalidDataException>(() => OblivionMobileScript.Parse(bytes, "marker.scr"));

        Assert.Contains("should be introduced by 00 01 01", error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Label 1's offset is an independent pin on where the code starts. When it disagrees with
    ///     the block walk one of the two is wrong, and neither can be preferred silently.
    /// </summary>
    [Fact]
    public void CodeStartThatDisagreesWithTheBlockWalk_Throws()
    {
        var bytes = BuildMinimalScript();
        bytes[3]++;

        var error = Assert.Throws<InvalidDataException>(() => OblivionMobileScript.Parse(bytes, "pin.scr"));

        Assert.Contains("the definition section ends at byte", error.Message, StringComparison.Ordinal);
    }

    /// <summary>A file with no labels at all has no entry point.</summary>
    [Fact]
    public void ZeroLabels_Throws()
    {
        var error = Assert.Throws<InvalidDataException>(() => OblivionMobileScript.Parse(new byte[12], "empty.scr"));

        Assert.Contains("label count at byte 0 is zero", error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A lang table is CRLF-joined <c>"id text|"</c> records with no trailing CRLF, and the
    ///     recorded offset points at the text rather than at the id.
    /// </summary>
    [Fact]
    public void LangTable_ParsesCrlfFramedRecords()
    {
        var bytes = Encoding.Latin1.GetBytes("1 Health|\r\n43 Take Artifact|\r\n574 Exit|");

        var table = OblivionMobileLang.Parse(bytes, "lang_0.txt");

        Assert.Equal(0, table.Index);
        Assert.Equal(3, table.Strings.Count);
        Assert.Equal(new[] { 1, 43, 574 }, table.Strings.Select(s => s.Id));
        Assert.Equal("Take Artifact", table.Find(43));
        Assert.Null(table.Find(44));
        Assert.Equal(574, table.MaxId);
        Assert.Equal("Health", Encoding.Latin1.GetString(bytes, table.Strings[0].Offset, 6));
        Assert.True(table.TryGetText(574, out var exit));
        Assert.Equal("Exit", exit);
        Assert.False(table.TryGetText(99, out var missing));
        Assert.Equal(string.Empty, missing);
    }

    /// <summary>
    ///     The decoder is ISO-8859-1, not UTF-8. Retail is all-ASCII so the two agree there; a lone
    ///     0xE9 is where they part, and Latin-1 is what the engine does with it.
    /// </summary>
    [Fact]
    public void LangTable_DecodesHighBytesAsLatin1()
    {
        byte[] bytes = [(byte)'7', (byte)' ', (byte)'C', (byte)'a', (byte)'f', 0xE9, (byte)'|'];

        var table = OblivionMobileLang.Parse(bytes, "lang_3.txt");

        Assert.Equal(3, table.Index);
        Assert.Equal("Café", table.Find(7));
        Assert.Equal(4, table.Find(7)!.Length);
    }

    /// <summary>A record with no terminator is the one thing that cannot be recovered from.</summary>
    [Fact]
    public void LangRecordWithoutTerminator_Throws()
    {
        var bytes = Encoding.Latin1.GetBytes("1 Health|\r\n2 Magicka");

        var error = Assert.Throws<InvalidDataException>(() => OblivionMobileLang.Parse(bytes, "lang_0.txt"));

        Assert.Contains("no '|' terminator", error.Message, StringComparison.Ordinal);
    }

    /// <summary>The id is decimal ASCII; anything else means the framing is not what we think.</summary>
    [Fact]
    public void LangRecordWithNonNumericId_Throws()
    {
        var bytes = Encoding.Latin1.GetBytes("one Health|");

        var error = Assert.Throws<InvalidDataException>(() => OblivionMobileLang.Parse(bytes, "lang_0.txt"));

        Assert.Contains("does not start with a decimal id", error.Message, StringComparison.Ordinal);
    }

    /// <summary>The file ends on the last record's terminator; a trailing CRLF is not the format.</summary>
    [Fact]
    public void LangTableWithTrailingCrlf_Throws()
    {
        var bytes = Encoding.Latin1.GetBytes("1 Health|\r\n");

        var error = Assert.Throws<InvalidDataException>(() => OblivionMobileLang.Parse(bytes, "lang_0.txt"));

        Assert.Contains("trailing CRLF", error.Message, StringComparison.Ordinal);
    }

    /// <summary>A bare LF between records is rejected: the separator is exactly CRLF.</summary>
    [Fact]
    public void LangRecordsJoinedByBareLf_Throw()
    {
        var bytes = Encoding.Latin1.GetBytes("1 Health|\n2 Magicka|");

        var error = Assert.Throws<InvalidDataException>(() => OblivionMobileLang.Parse(bytes, "lang_0.txt"));

        Assert.Contains("joined by CRLF", error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A China 2007-9-20 table: a big-endian u16 count, then per record an s16 id, a u16 length
    ///     and Java modified UTF-8. It is keyed by the ids it stores, as the text tables are. Near
    ///     miss: a reader keyed by position answers <c>Find(1)</c> with "Hi".
    /// </summary>
    [Fact]
    public void LangBinaryTable_KeysRecordsByTheirStoredId()
    {
        byte[] bytes =
        [
            0x00, 0x02,
            0x00, 0x2B, 0x00, 0x02, 0x48, 0x69,
            0x00, 0x07, 0x00, 0x06, 0xE8, 0xAF, 0xAD, 0xE8, 0xA8, 0x80
        ];

        var table = OblivionMobileLang.ParseBinary(bytes, "lang_3.dat");

        Assert.Equal(3, table.Index);
        Assert.False(table.LookupByPosition);
        Assert.Equal(StoredIdTableIds, table.Strings.Select(s => s.Id));
        Assert.Equal(StoredIdTableIds, table.Strings.Select(s => s.StoredId));
        Assert.Equal(StoredIdTableOffsets, table.Strings.Select(s => s.Offset));
        Assert.Equal("Hi", table.Find(43));
        Assert.Equal("\u8BED\u8A00", table.Find(7));
        Assert.Null(table.Find(1));
        Assert.Null(table.Find(2));
        Assert.Equal(43, table.MaxId);
    }

    /// <summary>
    ///     The China 2007-9-10 <c>lang.dat</c>: its engine answers an id by the record's 1-based
    ///     position and never reads the stored ids. The same bytes under another name are keyed by
    ///     their stored ids. Near miss: keying by stored id plus one fits the retail file (its ids are
    ///     dense) and answers <c>Find(10)</c> with "B" here.
    /// </summary>
    [Fact]
    public void LangBinarySingleTable_IsKeyedByRecordPosition()
    {
        byte[] bytes = [0x00, 0x02, 0x00, 0x00, 0x00, 0x01, 0x41, 0x00, 0x09, 0x00, 0x01, 0x42];

        var single = OblivionMobileLang.ParseBinary(bytes, "lang.dat");

        Assert.Equal(0, single.Index);
        Assert.True(single.LookupByPosition);
        Assert.Equal(PositionTableIds, single.Strings.Select(s => s.Id));
        Assert.Equal(PositionTableStoredIds, single.Strings.Select(s => s.StoredId));
        Assert.Equal("A", single.Find(1));
        Assert.Equal("B", single.Find(2));
        Assert.Null(single.Find(0));
        Assert.Null(single.Find(9));
        Assert.Null(single.Find(10));

        var numbered = OblivionMobileLang.ParseBinary(bytes, "lang_0.dat");

        Assert.Equal(0, numbered.Index);
        Assert.False(numbered.LookupByPosition);
        Assert.Equal("B", numbered.Find(9));
        Assert.Null(numbered.Find(2));
    }

    /// <summary>
    ///     The text is Java modified UTF-8: <c>C0 80</c> is U+0000 and a surrogate is its own
    ///     three-byte group. Near miss: <c>Encoding.UTF8</c> turns <c>C0 80</c> and each surrogate
    ///     group into U+FFFD, so the text is not four units long.
    /// </summary>
    [Fact]
    public void LangBinaryText_IsJavaModifiedUtf8()
    {
        byte[] bytes = [0x00, 0x01, 0x00, 0x05, 0x00, 0x09, 0xC0, 0x80, 0xED, 0xA0, 0xBD, 0xED, 0xB8, 0x80, 0x41];

        var table = OblivionMobileLang.ParseBinary(bytes, "lang_0.dat");
        var text = table.Find(5);

        Assert.NotNull(text);
        Assert.Equal(ModifiedUtf8Units, text.Select(c => (int)c));
    }

    /// <summary>
    ///     What the layout cannot hold throws, naming the file. Near misses: a reader that stops after
    ///     its count accepts the trailing byte, and <c>Encoding.UTF8</c> accepts the four-byte form.
    /// </summary>
    [Theory]
    [InlineData(new byte[] { 0x00 }, "too short")]
    [InlineData(new byte[] { 0x00, 0x02, 0x00, 0x01, 0x00, 0x01, 0x41 }, "record 1 of 2 needs its 4-byte header at byte 7")]
    [InlineData(new byte[] { 0x00, 0x01, 0x00, 0x01, 0x00, 0x05, 0x41 }, "declares 5 text bytes at byte 6")]
    [InlineData(new byte[] { 0x00, 0x01, 0x00, 0x01, 0x00, 0x01, 0x41, 0x00 }, "follow the last")]
    [InlineData(new byte[] { 0x00, 0x01, 0x00, 0x01, 0x00, 0x01, 0x80 }, "not Java modified UTF-8 at byte 6")]
    [InlineData(new byte[] { 0x00, 0x01, 0x00, 0x01, 0x00, 0x04, 0xF0, 0x9F, 0x98, 0x80 }, "not Java modified UTF-8 at byte 6")]
    [InlineData(new byte[] { 0x00, 0x01, 0x00, 0x01, 0x00, 0x02, 0xE8, 0xAF }, "not Java modified UTF-8 at byte 6")]
    [InlineData(new byte[] { 0x00, 0x01, 0x00, 0x01, 0x00, 0x02, 0xC3, 0x41 }, "not Java modified UTF-8 at byte 6")]
    public void LangBinaryTable_RejectsWhatTheLayoutCannotHold(byte[] bytes, string expected)
    {
        var error = Assert.Throws<InvalidDataException>(() => OblivionMobileLang.ParseBinary(bytes, "lang_0.dat"));

        Assert.Contains("lang_0.dat", error.Message, StringComparison.Ordinal);
        Assert.Contains(expected, error.Message, StringComparison.Ordinal);
    }

    /// <summary><c>start.txt</c> has no ids and no line breaks at all — just terminated entries.</summary>
    [Fact]
    public void StartText_ParsesTerminatedEntriesByOrdinal()
    {
        var bytes = Encoding.Latin1.GetBytes("Loading|Press any key|Resume game?|Yes|Exit|");

        var entries = OblivionMobileLang.ParseStartText(bytes, "start.txt");

        Assert.Equal(new[] { "Loading", "Press any key", "Resume game?", "Yes", "Exit" }, entries);
    }

    /// <summary>An unterminated trailing entry in start.txt is an error, not a silent extra.</summary>
    [Fact]
    public void StartTextWithoutTerminator_Throws()
    {
        var bytes = Encoding.Latin1.GetBytes("Loading|Press any key");

        var error = Assert.Throws<InvalidDataException>(() => OblivionMobileLang.ParseStartText(bytes, "start.txt"));

        Assert.Contains("no '|' terminator", error.Message, StringComparison.Ordinal);
    }
}
