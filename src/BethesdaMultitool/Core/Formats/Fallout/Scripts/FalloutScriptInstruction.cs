namespace BethesdaMultitool.Core.Formats.Fallout.Scripts;

/// <summary>
///     One instruction of a Fallout <c>.INT</c> (BIG-endian): a u16 word with bit 15 set, dispatched on its low ten
///     bits, and for the push family alone a u32 operand after it (REPORT.md part 1; VERIFY.md V2). A value type: an
///     install's scripts are decoded one at a time and their instructions are never kept for the whole install.
/// </summary>
/// <param name="Offset">The word's file offset.</param>
/// <param name="Word">The word as stored (C001, A001 and 9001 keep their type bits).</param>
/// <param name="Operand">The push family's u32 operand; null for every other instruction.</param>
internal readonly record struct FalloutScriptInstruction(int Offset, ushort Word, uint? Operand)
{
    /// <summary>The integer push word: its operand is a 32-bit integer.</summary>
    public const ushort IntegerPush = 0xC001;

    /// <summary>The float push word: its operand is the bits of a 32-bit float.</summary>
    public const ushort FloatPush = 0xA001;

    /// <summary>
    ///     The static string push word: its operand is an offset into the string table, relative to its size word.
    /// </summary>
    public const ushort StringPush = 0x9001;

    /// <summary>The opcode value the word dispatches to: 0x8000 or its low ten bits.</summary>
    public int Value => 0x8000 | (Word & FalloutScriptOpcodeTable.DispatchMask);

    /// <summary>True for the push family, the only instructions with inline data.</summary>
    public bool IsPush => Value == FalloutScriptOpcode.PushValue;

    /// <summary>Bytes the instruction occupies: 6 for a push, else 2.</summary>
    public int Length => IsPush ? 6 : 2;

    /// <summary>The offset after the instruction.</summary>
    public int End => Offset + Length;
}
