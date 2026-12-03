using System.Buffers.Binary;

namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>One stored 20-byte block. Its three entries remain inspectable even when the opcode ignores the block.</summary>
internal readonly record struct DaggerfallQbn1995MessageBlock(ReadOnlyMemory<byte> Raw)
{
    public const int Length = 20;

    public short Style => BinaryPrimitives.ReadInt16LittleEndian(Raw.Span);

    /// <summary>0x61E13 indexes entries at 6*k. Flags are at +2 and the signed stored ID is at +4.</summary>
    public (ushort Flags, int StoredId) EntryAt(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, 3);
        var entry = Raw.Span[(2 + 6 * index)..];
        return (BinaryPrimitives.ReadUInt16LittleEndian(entry), BinaryPrimitives.ReadInt32LittleEndian(entry[2..]));
    }
}

/// <summary>A message field consumed on a demonstrated handler path. World state can still prevent its display.</summary>
internal sealed record DaggerfallQbn1995Message(string Source, int? Slot, short Style, ushort Flags, int StoredId)
{
    // All three calls of the presenter studied here pass EBX = 0. The journal routine also uses entry zero.
    public const int Entry = 0;

    // The presenter tests the full dword, then passes the low word to the text reader (e.g. 0x6203F).
    public int Id => unchecked((ushort)StoredId);
    public bool IsEngineText => (Flags & 1) != 0;
}

/// <summary>One of the five physical slots. Its stored section is independent of the section selected by the handler.</summary>
internal sealed class DaggerfallQbn1995Operand
{
    public const int Length = 48;

    internal DaggerfallQbn1995Operand(int slot, ReadOnlyMemory<byte> raw, ushort opcode, short count)
    {
        Slot = slot;
        Raw = raw;
        IsPastCount = slot >= count;
        (Role, ReferenceSection) = IsPastCount
            ? ("Past stored count (residue)", (int?)null)
            : DaggerfallQbn1995Opcodes.Operand(opcode, slot, Flags);
    }

    public int Slot { get; }
    public ReadOnlyMemory<byte> Raw { get; }
    public bool IsPastCount { get; }
    public ushort Flags => BinaryPrimitives.ReadUInt16LittleEndian(Raw.Span);
    public short StoredSection => BinaryPrimitives.ReadInt16LittleEndian(Raw.Span[2..]);
    public int StoredValue => BinaryPrimitives.ReadInt32LittleEndian(Raw.Span[4..]);
    public DaggerfallQbn1995MessageBlock Block => new(Raw[0x1C..]);
    public string Role { get; }
    public int? ReferenceSection { get; }

    // The stored absent marker occupies the full dword. The indexed lookups use its signed low word
    // (e.g. condition 0x61D4D/0x61D66, item 0x335FE, topic 0x60EAC).
    public int? ReferenceIndex => ReferenceSection.HasValue && StoredValue != -1 ? unchecked((short)StoredValue) : null;
}

/// <summary>
///     The 1995 demos' section 8 record. October 0x60650 advances by 0x10A. Its slot flags, section and index begin
///     at +6, +8 and +0xA and repeat every 0x30 bytes. df-1995-qbn/verify/VERIFY.md claims 23–26, 38–43 and 58–67.
/// </summary>
internal sealed class DaggerfallQbn1995Action
{
    public const int Length = 266;
    private const int SlotCount = 5;

    private DaggerfallQbn1995Action(ReadOnlyMemory<byte> record)
    {
        Raw = record;
        var operands = new DaggerfallQbn1995Operand[SlotCount];
        for (var i = 0; i < operands.Length; i++)
        {
            var raw = record.Slice(6 + i * DaggerfallQbn1995Operand.Length, DaggerfallQbn1995Operand.Length);
            operands[i] = new DaggerfallQbn1995Operand(i, raw, Opcode, StoredOperandCount);
        }

        Operands = operands;
        LiveMessages = ReadMessages();
    }

    public ReadOnlyMemory<byte> Raw { get; }
    public ushort Opcode => BinaryPrimitives.ReadUInt16LittleEndian(Raw.Span);
    public string Name => DaggerfallQbn1995Opcodes.Name(Opcode);
    public bool HasDispatchCase => Opcode < DaggerfallQbn1995Opcodes.CaseCount;
    public ushort Flags => BinaryPrimitives.ReadUInt16LittleEndian(Raw.Span[2..]);
    public bool IsDone => (Flags & 1) != 0;
    public short StoredOperandCount => BinaryPrimitives.ReadInt16LittleEndian(Raw.Span[4..]);
    public IReadOnlyList<DaggerfallQbn1995Operand> Operands { get; }
    public DaggerfallQbn1995MessageBlock CompletionBlock => new(Raw[0xF6..]);
    public IReadOnlyList<DaggerfallQbn1995Message> LiveMessages { get; }

    /// <summary>The pattern in all six op-16 records across the distinct samples. Neither demo presents its slot 4.</summary>
    public bool IsAnswerShapedDayWindow =>
        Opcode == 16 && StoredOperandCount == SlotCount &&
        Operands[2].StoredSection == 5 && Operands[2].StoredValue >= 0 &&
        Operands[3].StoredSection == 1 && Operands[3].StoredValue == 0;

    public static DaggerfallQbn1995Action Read(ReadOnlyMemory<byte> record) =>
        record.Length == Length
            ? new DaggerfallQbn1995Action(record)
            : throw new InvalidDataException($"A 1995 QBN action requires {Length} bytes, found {record.Length}.");

    private List<DaggerfallQbn1995Message> ReadMessages()
    {
        var messages = new List<DaggerfallQbn1995Message>();
        // Done (0x620B8) displays its block once. The prompt calls done before displaying its question.
        if (!IsDone && DaggerfallQbn1995Opcodes.UsesCompletion(Opcode))
        {
            AddMessage(messages, CompletionBlock, "Completion", null);
        }

        switch (Opcode)
        {
            case 14 or 15 when !Operands[4].IsPastCount:
                // 0x62103 consumes this block only after the corresponding topic bit was set.
                AddMessage(messages, Operands[4].Block, "Topic answer", 4);
                break;
            case 23 when !IsDone && !Operands[1].IsPastCount:
                // 0x338C1..0x33900 forwards the low ID word directly. It can look up journal line text at ID 0.
                AddMessage(messages, Operands[1].Block, "Journal", 1, journal: true);
                break;
            case 29 when !IsDone && !Operands[3].IsPastCount:
                AddMessage(messages, Operands[3].Block, "Question", 3);
                break;
        }

        return messages;
    }

    private static void AddMessage(List<DaggerfallQbn1995Message> messages, DaggerfallQbn1995MessageBlock block,
        string source, int? slot, bool journal = false)
    {
        var (flags, id) = block.EntryAt(0);
        // The generic presenter requires a positive stored dword (0x61E39). ID 0xFFFF is a directory terminator.
        if ((journal || id > 0) && unchecked((ushort)id) != ushort.MaxValue)
        {
            messages.Add(new DaggerfallQbn1995Message(source, slot, block.Style, flags, id));
        }
    }
}
