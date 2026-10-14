using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.Daggerfall;

namespace BethesdaMultitool.Tests.Core.Formats.Daggerfall;

/// <summary>
///     Synthetic QBN images in the retail layout verified on 2026-10-13: a 60-byte header (i16 counts at 0x10 + 2s, i16
///     offsets at 0x24 + 2s, the symbol table's u32 offset at 0x38, byte 0x0F = 1 with a table), sections laid out in the
///     compiler's writer order (item, place, NPC, 1, 5, clock, state, foe, action; an empty section at the position where it
///     would start, section 2 at 0), then an optional symbol table and its 27-byte terminator. Record sizes 19, 94, 34, 20,
///     24, 16, 33, 14, 87, 8.
/// </summary>
internal static class DaggerfallQbnFixture
{
    /// <summary>The packed reference that marks an immediate operand.</summary>
    public const uint ImmediateMarker = 0x12345678;

    /// <summary>
    ///     The retail Steam COUNT.DAT (FALL.EXE 1.07): 89 digits, op 87 is '5' and op 88 '0', then two CR LF pairs.
    /// </summary>
    public const string SteamCountDat = "33325315354422553432223323342433335524234443222222215522231123322224335423352223132442250\r\n\r\n";

    /// <summary>The retail 1.0 CD COUNT.DAT: 88 digits, op 87 is '0', then one CR LF.</summary>
    public const string CdCountDat = "3332531535442255343222332334243333552423444322222221552223112332222433542335222313244220\r\n";

    private static readonly int[] Sizes = [19, 94, 34, 20, 24, 16, 33, 14, 87, 8];

    /// <summary>The writer order, as section numbers.</summary>
    public static IReadOnlyList<DaggerfallQbnSection> WriterOrder { get; } =
    [
        DaggerfallQbnSection.Item, DaggerfallQbnSection.Place, DaggerfallQbnSection.Npc,
        DaggerfallQbnSection.Unused1, DaggerfallQbnSection.Unused5, DaggerfallQbnSection.Clock,
        DaggerfallQbnSection.State, DaggerfallQbnSection.Foe, DaggerfallQbnSection.Action
    ];

    /// <summary>A name's hash, computed the game's way by hand-checked code (see the hash tests).</summary>
    public static uint Hash(string name)
    {
        return DaggerfallQbnSymbolHash.Compute(name);
    }

    /// <summary>An item record.</summary>
    public static byte[] Item(int index, byte flags, short word3, short word5, uint hash, ushort message1 = 0,
        ushort message2 = 0)
    {
        var record = Record(DaggerfallQbnSection.Item, index);
        record[2] = flags;
        BinaryPrimitives.WriteInt16LittleEndian(record.AsSpan(3), word3);
        BinaryPrimitives.WriteInt16LittleEndian(record.AsSpan(5), word5);
        BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(7), hash);
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(0xF), message1);
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(0x11), message2);
        return record;
    }

    /// <summary>An NPC record.</summary>
    public static byte[] Npc(int index, ushort flags, short kind, short value, uint hash, ushort message1 = 0,
        ushort message2 = 0)
    {
        var record = Record(DaggerfallQbnSection.Npc, index);
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(2), flags);
        BinaryPrimitives.WriteInt16LittleEndian(record.AsSpan(4), kind);
        BinaryPrimitives.WriteInt16LittleEndian(record.AsSpan(6), value);
        BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(8), hash);
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(0x10), message1);
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(0x12), message2);
        return record;
    }

    /// <summary>A place record (its first message word stays 0).</summary>
    public static byte[] Place(int index, byte scope, ushort word4, short word6, short word8, uint hash,
        ushort message2 = 0)
    {
        var record = Record(DaggerfallQbnSection.Place, index);
        record[3] = scope;
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(4), word4);
        BinaryPrimitives.WriteInt16LittleEndian(record.AsSpan(6), word6);
        BinaryPrimitives.WriteInt16LittleEndian(record.AsSpan(8), word8);
        BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(0xC), hash);
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(0x16), message2);
        return record;
    }

    /// <summary>A clock record: endpoint indices A and B, and the two minute words.</summary>
    public static byte[] Clock(int index, ushort flags, byte kind, uint hash, (int A, int B) endpoints = default,
        (int First, int Second) minutes = default)
    {
        var record = Record(DaggerfallQbnSection.Clock, index);
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(2), flags);
        record[4] = kind;
        BinaryPrimitives.WriteInt32LittleEndian(record.AsSpan(5), minutes.First);
        BinaryPrimitives.WriteInt32LittleEndian(record.AsSpan(9), minutes.Second);
        BinaryPrimitives.WriteInt32LittleEndian(record.AsSpan(0x15), endpoints.A);
        BinaryPrimitives.WriteInt32LittleEndian(record.AsSpan(0x19), endpoints.B);
        BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(0x1D), hash);
        return record;
    }

    /// <summary>A foe record.</summary>
    public static byte[] Foe(int index, byte monster, byte groupSize, uint hash)
    {
        var record = Record(DaggerfallQbnSection.Foe, index);
        record[3] = monster;
        record[4] = groupSize;
        BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(6), hash);
        return record;
    }

    /// <summary>A state record.</summary>
    public static byte[] State(int index, bool global, byte value, uint hash)
    {
        var record = Record(DaggerfallQbnSection.State, index);
        record[2] = global ? (byte)1 : (byte)0;
        record[3] = value;
        BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(4), hash);
        return record;
    }

    /// <summary>An action: opcode, the file's operand count, the message word, then up to five operand slots.</summary>
    public static byte[] ActionRecord(short opcode, short fileCount, short message, params byte[][] operands)
    {
        if (operands.Length > 5)
        {
            throw new ArgumentException("An action has five operand slots.", nameof(operands));
        }

        var record = new byte[87];
        BinaryPrimitives.WriteInt16LittleEndian(record, opcode);
        BinaryPrimitives.WriteInt16LittleEndian(record.AsSpan(4), fileCount);
        for (var slot = 0; slot < operands.Length; slot++)
        {
            if (operands[slot].Length != 15)
            {
                throw new ArgumentException("An operand slot is 15 bytes.", nameof(operands));
            }

            operands[slot].CopyTo(record, 6 + 15 * slot);
        }

        BinaryPrimitives.WriteInt16LittleEndian(record.AsSpan(0x51), message);
        return record;
    }

    /// <summary>An operand slot written field by field.</summary>
    public static byte[] Operand(byte flags, uint packed, short storedSection, int storedValue)
    {
        var slot = new byte[15];
        slot[0] = flags;
        BinaryPrimitives.WriteUInt32LittleEndian(slot.AsSpan(1), packed);
        BinaryPrimitives.WriteInt16LittleEndian(slot.AsSpan(5), storedSection);
        BinaryPrimitives.WriteInt32LittleEndian(slot.AsSpan(7), storedValue);
        return slot;
    }

    /// <summary>A consistent reference: packed (section &lt;&lt; 8) | index, +5 section, +7 index.</summary>
    public static byte[] Reference(int section, int index, bool negated = false)
    {
        return Operand(negated ? (byte)1 : (byte)0, (uint)((section << 8) | (index & 0xFF)), (short)section, index);
    }

    /// <summary>An immediate: the marker, a +5 word, and the value at +7.</summary>
    public static byte[] Immediate(int value, short storedSection = 0)
    {
        return Operand(0, ImmediateMarker, storedSection, value);
    }

    /// <summary>An absent operand as retail writes it: packed (section &lt;&lt; 8) | 0xFF or 0xFE, value -1 or -2.</summary>
    public static byte[] Absent(int section, int value = -1)
    {
        return Operand(0, (uint)((section << 8) | (value & 0xFF)), (short)section, value);
    }

    /// <summary>A symbol-table entry: the NUL-padded name, the section byte and the i16 index.</summary>
    public static byte[] Symbol(string name, int section, short index)
    {
        var entry = new byte[27];
        Encoding.Latin1.GetBytes(name).CopyTo(entry, 0);
        entry[0x14] = (byte)section;
        BinaryPrimitives.WriteInt16LittleEndian(entry.AsSpan(0x15), index);
        return entry;
    }

    /// <summary>
    ///     Builds a file. Sections are laid out in <paramref name="order" /> (the writer order by default); every listed
    ///     section, empty or not, takes the position where it starts; an unlisted section must be empty and gets offset 0.
    ///     With <paramref name="symbols" /> the table follows, then <paramref name="terminator" /> (27 zero bytes by
    ///     default), and byte 0x0F is set to 1.
    /// </summary>
    public static byte[] Build(IReadOnlyDictionary<DaggerfallQbnSection, IReadOnlyList<byte[]>> sections,
        IReadOnlyList<byte[]>? symbols = null, IReadOnlyList<DaggerfallQbnSection>? order = null,
        byte[]? terminator = null)
    {
        var layout = order ?? WriterOrder;
        var header = new byte[60];
        var body = new List<byte>();
        var unplaced = sections.Where(p => p.Value.Count > 0 && !layout.Contains(p.Key)).Select(p => p.Key).ToList();
        if (unplaced.Count > 0)
        {
            throw new ArgumentException($"Section {unplaced[0]} has records but no place in the order.", nameof(order));
        }

        var position = 60;
        foreach (var section in layout)
        {
            var s = (int)section;
            IReadOnlyList<byte[]> records = sections.TryGetValue(section, out var list) ? list : [];
            BinaryPrimitives.WriteInt16LittleEndian(header.AsSpan(0x10 + 2 * s), (short)records.Count);
            BinaryPrimitives.WriteInt16LittleEndian(header.AsSpan(0x24 + 2 * s), (short)position);
            foreach (var record in records)
            {
                if (record.Length != Sizes[s])
                {
                    throw new ArgumentException($"A section {s} record is {Sizes[s]} bytes, not {record.Length}.",
                        nameof(sections));
                }

                body.AddRange(record);
                position += record.Length;
            }
        }

        if (symbols is not null)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(0x38), (uint)position);
            header[0x0F] = 1;
            foreach (var symbol in symbols)
            {
                body.AddRange(symbol);
            }

            body.AddRange(terminator ?? new byte[27]);
        }

        return [.. header, .. body];
    }

    /// <summary>Overwrites an i16 header word (a count at 0x10 + 2s or an offset at 0x24 + 2s).</summary>
    public static byte[] WithWord(byte[] file, int offset, short value)
    {
        var copy = (byte[])file.Clone();
        BinaryPrimitives.WriteInt16LittleEndian(copy.AsSpan(offset), value);
        return copy;
    }

    private static byte[] Record(DaggerfallQbnSection section, int index)
    {
        var record = new byte[Sizes[(int)section]];
        BinaryPrimitives.WriteUInt16LittleEndian(record, (ushort)index);
        return record;
    }
}
