using System.Buffers.Binary;

namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>What an operand slot holds, decided in the loader's order.</summary>
internal enum DaggerfallQbnOperandKind
{
    /// <summary>The packed reference is the marker 0x12345678: the i32 at +7 is a value.</summary>
    Immediate,

    /// <summary>The i32 at +7 is -1: no operand (a condition that counts as true, a setter that does nothing).</summary>
    Absent,

    /// <summary>The i32 at +7 is -2: an absent list entry (retail: always section 9).</summary>
    AbsentListEntry,

    /// <summary>A record reference: section = packed &gt;&gt; 8 (arithmetic), index = packed &amp; 0xFF.</summary>
    Reference
}

/// <summary>How an action's message word reads.</summary>
internal enum DaggerfallQbnMessageKind
{
    /// <summary>-1: no message.</summary>
    None,

    /// <summary>A message id of the quest's own QRC.</summary>
    Quest,

    /// <summary>Bit 15 set: the low 15 bits are an engine text id (TEXT.RSC; <c>sub_3F09F</c>). No retail action uses it.</summary>
    EngineText
}

/// <summary>The signed low word consumed by the message dispatcher, regardless of its source.</summary>
internal readonly record struct DaggerfallQbnMessageValue(short Word)
{
    public DaggerfallQbnMessageKind Kind => Word switch
    {
        -1 => DaggerfallQbnMessageKind.None,
        < 0 => DaggerfallQbnMessageKind.EngineText,
        _ => DaggerfallQbnMessageKind.Quest
    };

    public int Id => Word == -1 ? -1 : Word & 0x7FFF;
}

/// <summary>
///     One 15-byte operand slot: +0 flags (bit 0 negates a state), +1 u32 packed reference, +5 i16 stored section, +7 i32
///     stored index or immediate value, +0xB runtime pointer.
/// </summary>
/// <remarks>
///     Resolution follows the loader (1.07 0x335DB..0x33659, 1.0 0x32AAE..0x32B5B): the immediate marker first, then -1 or
///     -2 in the i32 at +7, then the packed reference. The loader never reads +5 and never range-checks; this reader exposes
///     +5 and +7 as stored and reports where they disagree with the packed reference
///     (<see cref="DaggerfallQbnDiagnosticKind" />). Op 9 alone reads its chance from slot 3's +5 word; ops 84 and 87
///     read it from slot 3's +7 (<see cref="DaggerfallQbnAction.TryGetChance" />).
/// </remarks>
internal sealed class DaggerfallQbnOperand
{
    /// <summary>The value of the packed reference that marks an immediate.</summary>
    public const uint ImmediateMarker = 0x12345678;

    /// <summary>The bytes of one operand slot.</summary>
    public const int Length = 15;

    public DaggerfallQbnOperand(int slot, ReadOnlyMemory<byte> raw, bool isResidue)
    {
        Slot = slot;
        Raw = raw;
        IsResidue = isResidue;
        var value = StoredValue;
        Kind = PackedReference == ImmediateMarker
            ? DaggerfallQbnOperandKind.Immediate
            : value switch
            {
                -1 => DaggerfallQbnOperandKind.Absent,
                -2 => DaggerfallQbnOperandKind.AbsentListEntry,
                _ => DaggerfallQbnOperandKind.Reference
            };
    }

    /// <summary>The slot (0..4); slot 0 is the owning state (a condition, or the state a trigger sets).</summary>
    public int Slot { get; }

    /// <summary>The slot's 15 bytes as stored.</summary>
    public ReadOnlyMemory<byte> Raw { get; }

    /// <summary>
    ///     Whether the slot lies between the file's operand count and COUNT.DAT's: residue the game still resolves (8
    ///     retail op-7 records, slots 2..4).
    /// </summary>
    public bool IsResidue { get; }

    /// <summary>What the slot holds.</summary>
    public DaggerfallQbnOperandKind Kind { get; }

    /// <summary>The flags byte (0 or 1 in retail).</summary>
    public byte Flags => Raw.Span[0];

    /// <summary>Bit 0: "not" / "until" (298 retail operands, all state references).</summary>
    public bool IsNegated => (Flags & 0x01) != 0;

    /// <summary>The packed reference at +1: <c>(section &lt;&lt; 8) | (index &amp; 0xFF)</c>, or the immediate marker.</summary>
    public uint PackedReference => BinaryPrimitives.ReadUInt32LittleEndian(Raw.Span[1..]);

    /// <summary>The section word at +5 as stored (op 9 reads its chance from slot 3's).</summary>
    public short StoredSection => BinaryPrimitives.ReadInt16LittleEndian(Raw.Span[5..]);

    /// <summary>The i32 at +7 as stored: the index, the immediate value, or -1 / -2.</summary>
    public int StoredValue => BinaryPrimitives.ReadInt32LittleEndian(Raw.Span[7..]);

    /// <summary>The runtime record object pointer at +0xB (residue in the file).</summary>
    public uint RuntimePointer => BinaryPrimitives.ReadUInt32LittleEndian(Raw.Span[0xB..]);

    /// <summary>A reference's section, <c>packed &gt;&gt; 8</c> arithmetic (meaningful for <see cref="DaggerfallQbnOperandKind.Reference" />).</summary>
    public int Section => unchecked((int)PackedReference) >> 8;

    /// <summary>A reference's index, <c>packed &amp; 0xFF</c>.</summary>
    public int RecordIndex => (int)(PackedReference & 0xFF);
}

/// <summary>
///     One action (87 bytes; the tick dispatcher <c>sub_29958</c>): +0 i16 opcode, +2 u16 flags (0 in the file; runtime bit
///     0 = done), +4 i16 the file's operand count (the loader overwrites it from COUNT.DAT), +6 five 15-byte operand slots,
///     +0x51 i16 message, +0x53 runtime timestamp (residue in the file; ops 9, 84 and 87 read it at run time).
/// </summary>
internal sealed class DaggerfallQbnAction
{
    /// <summary>Where the five operand slots start.</summary>
    public const int OperandsOffset = 6;

    /// <summary>Where the message word sits.</summary>
    public const int MessageOffset = 0x51;

    public DaggerfallQbnAction(int index, ReadOnlyMemory<byte> raw, int effectiveOperandCount)
    {
        Index = index;
        Raw = raw;
        EffectiveOperandCount = effectiveOperandCount;
        var fileCount = FileOperandCount;
        var operands = new DaggerfallQbnOperand[effectiveOperandCount];
        for (var slot = 0; slot < operands.Length; slot++)
        {
            operands[slot] = new DaggerfallQbnOperand(slot, SlotBytes(slot), slot >= fileCount);
        }

        Operands = operands;
    }

    /// <summary>The action's position in the action section.</summary>
    public int Index { get; }

    /// <summary>The action's 87 bytes as stored.</summary>
    public ReadOnlyMemory<byte> Raw { get; }

    /// <summary>The opcode (the dispatcher compares the word unsigned; COUNT.DAT is indexed by it signed).</summary>
    public short Opcode => BinaryPrimitives.ReadInt16LittleEndian(Raw.Span);

    /// <summary>The flags word as stored; bit 0 is the runtime "done" bit.</summary>
    public ushort RuntimeFlags => BinaryPrimitives.ReadUInt16LittleEndian(Raw.Span[2..]);

    /// <summary>The operand count the file stores.</summary>
    public short FileOperandCount => BinaryPrimitives.ReadInt16LittleEndian(Raw.Span[4..]);

    /// <summary>The operand count the game uses: COUNT.DAT's, or the clamped file count for an opcode outside the table.</summary>
    public int EffectiveOperandCount { get; }

    /// <summary>The slots the game resolves (the first <see cref="EffectiveOperandCount" />); later slots stay raw.</summary>
    public IReadOnlyList<DaggerfallQbnOperand> Operands { get; }

    /// <summary>Slot 0, the owning state, when the action has one.</summary>
    public DaggerfallQbnOperand? Owner => Operands.Count > 0 ? Operands[0] : null;

    /// <summary>The message word as stored.</summary>
    public short MessageWord => BinaryPrimitives.ReadInt16LittleEndian(Raw.Span[MessageOffset..]);

    /// <summary>The ordinary message at +0x51.</summary>
    public DaggerfallQbnMessageValue Message => new(MessageWord);

    /// <summary>Op 29 sends the signed low word at +0x3A regardless of the slot marker or COUNT.DAT.</summary>
    public DaggerfallQbnMessageValue PromptMessage => Opcode == 29
        ? new(BinaryPrimitives.ReadInt16LittleEndian(Raw.Span[0x3A..]))
        : new(-1);

    /// <summary>How the ordinary message word reads.</summary>
    public DaggerfallQbnMessageKind MessageKind => Message.Kind;

    /// <summary>The ordinary message id, or -1 when none.</summary>
    public int MessageId => Message.Id;

    /// <summary>The runtime timestamp at +0x53.</summary>
    public uint RuntimeTimestamp => BinaryPrimitives.ReadUInt32LittleEndian(Raw.Span[0x53..]);

    /// <summary>The raw 15 bytes of any of the five slots, resolved or not.</summary>
    public ReadOnlyMemory<byte> SlotBytes(int slot)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(slot);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(slot, DaggerfallQbnOpcodes.MaximumOperands);
        return Raw.Slice(OperandsOffset + slot * DaggerfallQbnOperand.Length, DaggerfallQbnOperand.Length);
    }

    /// <summary>
    ///     The chance, in percent, of op 9 (create foe), op 84 (play sound every) and op 87 (send foe): op 9's handler
    ///     reads slot 3's +5 word (0x2961A); ops 84 and 87 compare <c>rand(1, 100)</c> with the i32 at +0x3A, slot 3's
    ///     +7 (op 84: 1.07 0x2B126, 1.0 0x2AB21; read and independently verified 2026-10-14). Retail op 9 immediates
    ///     store the same value in both words (207/207 Steam); op 84's one retail action, S0000977 #7, stores 25 at +7
    ///     and 0 at +5, which is what daggerfall-unity prints ("play sound vengence 5 0"), so the +5 reading gives 0.
    /// </summary>
    public bool TryGetChance(out int chance)
    {
        chance = 0;
        if (Operands.Count <= 3)
        {
            return false;
        }

        switch (Opcode)
        {
            case 9:
                chance = Operands[3].StoredSection;
                return true;
            case 84:
            case 87:
                chance = Operands[3].StoredValue;
                return true;
            default:
                return false;
        }
    }
}
