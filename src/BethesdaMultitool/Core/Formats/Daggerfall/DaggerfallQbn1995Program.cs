using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>
///     A quest program from the October or November 1995 demo. FALL.EXE's size tables (October 0x32D18,
///     November 0x32ACA) describe ten sections. The signed offsets address the file from its beginning.
/// </summary>
internal sealed class DaggerfallQbn1995Program
{
    public const int HeaderLength = 0x38;

    private static readonly int[] Sizes = [20, 94, 436, 16, 24, 16, 27, 18, DaggerfallQbn1995Action.Length, 8];
    private readonly Dictionary<(int Section, uint Key), int> _macroRecords = [];

    private DaggerfallQbn1995Program(ReadOnlyMemory<byte> bytes, short[] counts, short[] offsets, int sectionsEnd)
    {
        Bytes = bytes;
        Counts = counts;
        Offsets = offsets;
        TrailingBytes = bytes[sectionsEnd..];
        Items = ReadRecords(0, static (index, raw) => new DaggerfallQbn1995Item(index, raw));
        Section1 = ReadRecords(1, static (_, raw) => raw);
        Section2 = ReadRecords(2, static (_, raw) => raw);
        Npcs = ReadRecords(3, static (index, raw) => new DaggerfallQbn1995Npc(index, raw));
        Places = ReadRecords(4, static (index, raw) => new DaggerfallQbn1995Place(index, raw));
        Topics = ReadRecords(5, static (index, raw) => new DaggerfallQbn1995Topic(index, raw));
        Clocks = ReadRecords(6, static (index, raw) => new DaggerfallQbn1995Clock(index, raw));
        Foes = ReadRecords(7, static (index, raw) => new DaggerfallQbn1995Foe(index, raw));
        Actions = ReadRecords(8, static (_, raw) => DaggerfallQbn1995Action.Read(raw));
        States = ReadRecords(9, static (index, raw) => new DaggerfallQbn1995State(index, raw));
        IndexMacroKeys(0, Items);
        IndexMacroKeys(3, Npcs);
        IndexMacroKeys(4, Places);
    }

    public ReadOnlyMemory<byte> Bytes { get; }
    public ReadOnlyMemory<byte> Header => Bytes[..HeaderLength];
    public ushort RuntimeQuestId => BinaryPrimitives.ReadUInt16LittleEndian(Header.Span);
    public ReadOnlyMemory<byte> RuntimeName => Header[8..0x10];
    public IReadOnlyList<short> Counts { get; }
    public IReadOnlyList<short> Offsets { get; }

    /// <summary>Data past the counted sections. STARTUP keeps two extra action-sized records here.</summary>
    public ReadOnlyMemory<byte> TrailingBytes { get; }

    public IReadOnlyList<DaggerfallQbn1995Item> Items { get; }
    public IReadOnlyList<ReadOnlyMemory<byte>> Section1 { get; }
    public IReadOnlyList<ReadOnlyMemory<byte>> Section2 { get; }
    public IReadOnlyList<DaggerfallQbn1995Npc> Npcs { get; }
    public IReadOnlyList<DaggerfallQbn1995Place> Places { get; }
    public IReadOnlyList<DaggerfallQbn1995Topic> Topics { get; }
    public IReadOnlyList<DaggerfallQbn1995Clock> Clocks { get; }
    public IReadOnlyList<DaggerfallQbn1995Foe> Foes { get; }
    public IReadOnlyList<DaggerfallQbn1995Action> Actions { get; }
    public IReadOnlyList<DaggerfallQbn1995State> States { get; }

    public static int RecordSize(int section) => Sizes[section];

    /// <summary>The demo writer records 56 in section 0's offset, including when the section is empty.</summary>
    public static bool HasHeaderOffset(ReadOnlySpan<byte> bytes)
    {
        return bytes.Length >= DaggerfallQbnFile.OffsetsOffset + sizeof(short) &&
               BinaryPrimitives.ReadInt16LittleEndian(bytes[DaggerfallQbnFile.OffsetsOffset..]) == HeaderLength;
    }

    /// <summary>Checks the full layout before allocating records, including for bounded asset previews.</summary>
    public static bool Is1995Layout(ReadOnlySpan<byte> bytes)
    {
        Span<short> counts = stackalloc short[DaggerfallQbnSections.Count];
        Span<short> offsets = stackalloc short[DaggerfallQbnSections.Count];
        return TryReadLayout(bytes, counts, offsets, false, out _, out _);
    }

    /// <summary>The ordinal of the first item, NPC or place carrying the macro's 32-bit key in the specified section.</summary>
    public int? FindMacroRecord(int section, uint key)
    {
        return _macroRecords.TryGetValue((section, key), out var index) ? index : null;
    }

    internal static bool TryParse(ReadOnlyMemory<byte> bytes, [NotNullWhen(true)] out DaggerfallQbn1995Program? program,
        [NotNullWhen(false)] out string? error)
    {
        Span<short> counts = stackalloc short[DaggerfallQbnSections.Count];
        Span<short> offsets = stackalloc short[DaggerfallQbnSections.Count];
        if (!TryReadLayout(bytes.Span, counts, offsets, true, out var sectionsEnd, out error))
        {
            program = null;
            return false;
        }

        program = new DaggerfallQbn1995Program(bytes, counts.ToArray(), offsets.ToArray(), sectionsEnd);
        return true;
    }

    private static bool TryReadLayout(ReadOnlySpan<byte> span, Span<short> counts, Span<short> offsets, bool explain,
        out int sectionsEnd, [NotNullWhen(false)] out string? error)
    {
        sectionsEnd = HeaderLength;
        var culture = CultureInfo.InvariantCulture;
        if (span.Length < HeaderLength)
        {
            error = explain
                ? string.Create(culture, $"{span.Length} bytes is shorter than the {HeaderLength}-byte 1995 QBN header")
                : string.Empty;
            return false;
        }

        if (!HasHeaderOffset(span))
        {
            error = "Section 0 does not have the 1995 QBN offset of 56";
            return false;
        }

        Span<(int Offset, int Section)> sections = stackalloc (int, int)[DaggerfallQbnSections.Count];
        var used = 0;
        for (var s = 0; s < Sizes.Length; s++)
        {
            counts[s] = BinaryPrimitives.ReadInt16LittleEndian(span[(DaggerfallQbnFile.CountsOffset + 2 * s)..]);
            offsets[s] = BinaryPrimitives.ReadInt16LittleEndian(span[(DaggerfallQbnFile.OffsetsOffset + 2 * s)..]);
            if (counts[s] < 0)
            {
                error = explain
                    ? string.Create(culture, $"1995 QBN section {s} declares a negative record count, {counts[s]}")
                    : string.Empty;
                return false;
            }

            if (counts[s] > 0)
            {
                sections[used++] = (offsets[s], s);
            }
        }

        // With no populated span to validate, only the writer's empty layout identifies the format.
        if (used == 0 && (span.Length != HeaderLength || offsets.ContainsAnyExcept((short)HeaderLength)))
        {
            error = "Empty 1995 QBN does not tile to the end of its 56-byte header";
            return false;
        }

        var populated = sections[..used];
        populated.Sort();
        foreach (var (offset, s) in populated)
        {
            if (offset != sectionsEnd)
            {
                error = explain
                    ? string.Create(culture, $"1995 QBN section {s} starts at {offset}, expected {sectionsEnd}")
                    : string.Empty;
                return false;
            }

            // Signed 16-bit offset and nonnegative signed 16-bit count, maximum record size 436.
            var end = offset + counts[s] * Sizes[s];
            if (end > span.Length)
            {
                error = explain
                    ? string.Create(culture, $"1995 QBN section {s} ends at {end}, past the {span.Length}-byte file")
                    : string.Empty;
                return false;
            }

            sectionsEnd = end;
        }

        error = null;
        return true;
    }

    private T[] ReadRecords<T>(int section, Func<int, ReadOnlyMemory<byte>, T> read)
    {
        var records = new T[Counts[section]];
        var size = Sizes[section];
        for (var i = 0; i < records.Length; i++)
        {
            records[i] = read(i, Bytes.Slice(Offsets[section] + i * size, size));
        }

        return records;
    }

    private void IndexMacroKeys(int section, IReadOnlyList<DaggerfallQbn1995NamedRecord> records)
    {
        foreach (var record in records)
        {
            _macroRecords.TryAdd((section, record.Key), record.Index);
        }
    }
}
