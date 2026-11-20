using System.Buffers.Binary;

namespace BethesdaMultitool.Core.Formats.Fallout.Scripts;

/// <summary>
///     The linear walk of one region of a Fallout <c>.INT</c> (the init code or one body) into instructions. Words
///     are BIG-endian u16; a word with bit 15 set is dispatched on its low ten bits; only the push family (C001 int,
///     A001 float, 9001 string: dispatch index 1) carries inline data, a BIG-endian u32 (FALLOUTW 0x45bc98: pc += 4;
///     VERIFY.md V2). The walk stops that region, and reports why, at a word with bit 15 clear, at a value this game
///     does not register, at an operand cut by the region's end, or at the bound.
/// </summary>
internal static class FalloutScriptDisassembler
{
    /// <summary>Decodes <c>[start, end)</c> and appends the instructions to <paramref name="into" />.</summary>
    /// <param name="bytes">The whole file.</param>
    /// <param name="start">The region's first offset.</param>
    /// <param name="end">The offset after the region (the next body or the file's end).</param>
    /// <param name="table">The game's opcode table.</param>
    /// <param name="maximumInstructions">The most instructions this region may add.</param>
    /// <param name="into">Where the instructions go, in order.</param>
    /// <param name="procedure">The procedure the region belongs to, for the condition; null for the init code.</param>
    /// <returns>Why the region stopped early, or null when it was decoded to its end.</returns>
    public static FalloutScriptCondition? Decode(
        ReadOnlySpan<byte> bytes,
        int start,
        int end,
        FalloutScriptOpcodeTable table,
        int maximumInstructions,
        List<FalloutScriptInstruction> into,
        int? procedure)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(into);
        var limit = Math.Min(end, bytes.Length);
        var added = 0;
        var position = start;
        while (position < limit)
        {
            if (added >= maximumInstructions)
            {
                return new FalloutScriptCondition(FalloutScriptConditionKind.OverBound, position, procedure,
                    $"more than {maximumInstructions} instructions; the rest of this code is not decoded");
            }

            if (position + 2 > limit)
            {
                return new FalloutScriptCondition(FalloutScriptConditionKind.OperandPastEnd, position, procedure,
                    "one byte is left where a word should start");
            }

            var word = BinaryPrimitives.ReadUInt16BigEndian(bytes[position..]);
            if ((word & 0x8000) == 0)
            {
                return new FalloutScriptCondition(FalloutScriptConditionKind.BadWord, position, procedure,
                    $"word {word:X4} has bit 15 clear: not an instruction; the code stops here");
            }

            if (table.Find(word) is null)
            {
                return new FalloutScriptCondition(FalloutScriptConditionKind.UndefinedOpcode, position, procedure,
                    $"word {word:X4} is not one of this game's {FalloutScriptOpcodeTable.RegisteredCount} values; "
                    + "the code stops here");
            }

            if ((word & FalloutScriptOpcodeTable.DispatchMask) == (FalloutScriptOpcode.PushValue & 0x3FF))
            {
                if (position + 6 > limit)
                {
                    return new FalloutScriptCondition(FalloutScriptConditionKind.OperandPastEnd, position, procedure,
                        $"the operand of {word:X4} runs past the end of its code");
                }

                into.Add(new FalloutScriptInstruction(position, word,
                    BinaryPrimitives.ReadUInt32BigEndian(bytes[(position + 2)..])));
                position += 6;
            }
            else
            {
                into.Add(new FalloutScriptInstruction(position, word, null));
                position += 2;
            }

            added++;
        }

        return null;
    }
}
