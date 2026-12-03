using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>Where a message id a quest program uses comes from.</summary>
internal enum DaggerfallQbnMessageSource
{
    /// <summary>An action's message word (+0x51), shown when the action fires.</summary>
    Action,

    /// <summary>Op 23 (log step), slot 1's immediate.</summary>
    LogEntry,

    /// <summary>Op 29 (prompt), the low word of slot 3's value at +0x3A.</summary>
    Prompt,

    /// <summary>Op 38 (rumor mill), slot 1's immediate.</summary>
    RumorMill,

    /// <summary>An item's first message (+0xF).</summary>
    ItemMessage1,

    /// <summary>An item's second message (+0x11; a letter's text).</summary>
    ItemMessage2,

    /// <summary>An NPC's first message (+0x10).</summary>
    NpcMessage1,

    /// <summary>An NPC's second message (+0x12).</summary>
    NpcMessage2,

    /// <summary>A place's first message (+0x14).</summary>
    PlaceMessage1,

    /// <summary>A place's second message (+0x16).</summary>
    PlaceMessage2
}

/// <summary>One QRC message id a quest program uses.</summary>
/// <param name="Source">Which field or opcode slot carries it.</param>
/// <param name="RecordIndex">The action, item, NPC or place index.</param>
/// <param name="MessageId">The QRC message id.</param>
internal readonly record struct DaggerfallQbnMessageReference(DaggerfallQbnMessageSource Source, int RecordIndex,
    int MessageId);

/// <summary>
///     Daggerfall's compiled quest program (<c>ARENA2\*.QBN</c>), read from FALL.EXE 1.07 and the 1.0 CD (the section
///     initializer <c>sub_332F7</c>, the size table <c>sub_4BA70</c>, the loader's operand pass) and independently verified
///     on 2026-10-13: <c>TestOutput/daggerfall-qbn-re-20261013/REPORT.md</c> and its verifier,
///     <c>TestOutput/daggerfall-qbn-re-verify-20261013/REPORT.md</c>, whose binding brief this reader follows.
/// </summary>
/// <remarks>
///     <para>
///         Layout: a 60-byte header (bytes 0..14 are runtime fields, zero in every retail file; byte 0x0F is 1 exactly when a
///         symbol table is present), ten i16 record counts at 0x10 + 2s, ten i16 section offsets at 0x24 + 2s (read with
///         <c>movsx</c>), and the symbol table's u32 offset at 0x38 (0 = none). The non-empty sections, sorted by offset, tile
///         exactly from byte 60 to the symbol table; the table is 27-byte entries ending in a full 27-byte record whose first
///         byte is 0, and that terminator ends the file. An empty section may carry any offset. Tiling holds on 232/232 Steam
///         and 231/231 CD files; the near misses (a size off by one, two sizes swapped, the count words read two bytes off)
///         keep only the files where the changed section is empty.
///     </para>
///     <para>
///         The parser refuses only what cannot tile: a short header, a negative count, a gap, an overlap, a truncation, or
///         bytes past the end. Everything else is a <see cref="Diagnostics" /> entry, including sections out of the writer's
///         order, a populated section 1, 2 or 5, operand references the game resolves differently from their stored words,
///         and an action whose stored operand count is not COUNT.DAT's (<see cref="DaggerfallQbnOpcodes" />).
///     </para>
/// </remarks>
internal sealed class DaggerfallQbnFile
{
    /// <summary>The fixed header's length, where the first section starts.</summary>
    public const int HeaderLength = 60;

    /// <summary>Header offset of section 0's record count (i16 per section).</summary>
    public const int CountsOffset = 0x10;

    /// <summary>Header offset of section 0's file offset (i16 per section).</summary>
    public const int OffsetsOffset = 0x24;

    /// <summary>Header offset of the symbol table's u32 offset.</summary>
    public const int SymbolTableField = 0x38;

    /// <summary>Header offset of the flags byte.</summary>
    public const int FlagsOffset = 0x0F;

    /// <summary>The bytes of one symbol-table entry, the terminator included.</summary>
    public const int SymbolRecordLength = 27;

    private readonly IReadOnlyList<DaggerfallQbnRecord>?[] _named;

    private DaggerfallQbnFile(string name, ReadOnlyMemory<byte> bytes, short[] counts, short[] offsets,
        uint symbolTableOffset, DaggerfallQbnOpcodes opcodes)
    {
        Name = name;
        Bytes = bytes;
        Counts = counts;
        Offsets = offsets;
        SymbolTableOffset = symbolTableOffset;
        Opcodes = opcodes;
        _named = new IReadOnlyList<DaggerfallQbnRecord>?[DaggerfallQbnSections.Count];
    }

    /// <summary>Source name, for messages.</summary>
    public string Name { get; }

    /// <summary>The whole file as read.</summary>
    public ReadOnlyMemory<byte> Bytes { get; }

    /// <summary>The 60-byte header.</summary>
    public ReadOnlyMemory<byte> Header => Bytes[..HeaderLength];

    /// <summary>Header byte 0x0F: bit 0 is set exactly when the file has a symbol table; bit 1 is the runtime "reward given".</summary>
    public byte HeaderFlags => Bytes.Span[FlagsOffset];

    /// <summary>The runtime quest id at +0 (written at load; 0 in the file).</summary>
    public ushort RuntimeQuestId => BinaryPrimitives.ReadUInt16LittleEndian(Bytes.Span);

    /// <summary>The runtime questor faction at +2 (set when the name's sixth letter is 'Y'; 0 in the file).</summary>
    public short RuntimeQuestorFaction => BinaryPrimitives.ReadInt16LittleEndian(Bytes.Span[2..]);

    /// <summary>The runtime word at +4 (written by the unused ops 66 and 67).</summary>
    public ushort RuntimeWord4 => BinaryPrimitives.ReadUInt16LittleEndian(Bytes.Span[4..]);

    /// <summary>The runtime copy of the quest's 8-character name at +6.</summary>
    public ReadOnlyMemory<byte> RuntimeName => Bytes[6..14];

    /// <summary>The record count of each section as stored.</summary>
    public IReadOnlyList<short> Counts { get; }

    /// <summary>The offset of each section as stored (an empty section's means nothing).</summary>
    public IReadOnlyList<short> Offsets { get; }

    /// <summary>The symbol table's offset, or 0.</summary>
    public uint SymbolTableOffset { get; }

    /// <summary>The operand-count table the actions were decoded with.</summary>
    public DaggerfallQbnOpcodes Opcodes { get; }

    /// <summary>Items, in section order.</summary>
    public IReadOnlyList<DaggerfallQbnItem> Items { get; private set; } = [];

    /// <summary>NPCs, in section order.</summary>
    public IReadOnlyList<DaggerfallQbnNpc> Npcs { get; private set; } = [];

    /// <summary>Places, in section order.</summary>
    public IReadOnlyList<DaggerfallQbnPlace> Places { get; private set; } = [];

    /// <summary>Clocks, in section order.</summary>
    public IReadOnlyList<DaggerfallQbnClock> Clocks { get; private set; } = [];

    /// <summary>Foes, in section order.</summary>
    public IReadOnlyList<DaggerfallQbnFoe> Foes { get; private set; } = [];

    /// <summary>States, in section order.</summary>
    public IReadOnlyList<DaggerfallQbnState> States { get; private set; } = [];

    /// <summary>Actions, in section order.</summary>
    public IReadOnlyList<DaggerfallQbnAction> Actions { get; private set; } = [];

    /// <summary>The symbol table's entries (empty without a table).</summary>
    public IReadOnlyList<DaggerfallQbnSymbol> Symbols { get; private set; } = [];

    /// <summary>The 27-byte terminator record (first byte 0; the other 26 are residue), or empty without a table.</summary>
    public ReadOnlyMemory<byte> SymbolTerminator { get; private set; }

    /// <summary>Everything noted while decoding (see <see cref="DaggerfallQbnDiagnosticKind" />).</summary>
    public IReadOnlyList<DaggerfallQbnDiagnostic> Diagnostics { get; private set; } = [];

    /// <summary>The QRC message ids the program uses, in record order.</summary>
    public IReadOnlyList<DaggerfallQbnMessageReference> MessageReferences { get; private set; } = [];

    /// <summary>Parses a QBN, throwing <see cref="InvalidDataException" /> when it does not tile.</summary>
    public static DaggerfallQbnFile Parse(ReadOnlyMemory<byte> bytes, string name, DaggerfallQbnOpcodes? opcodes = null)
    {
        if (!TryParse(bytes, name, opcodes ?? DaggerfallQbnOpcodes.ForBuild(), out var file, out var error))
        {
            throw new InvalidDataException(error);
        }

        return file;
    }

    /// <summary>Reads the 1995 demos' 56-byte layout with its own record sizes and stored operand counts.</summary>
    public static bool TryParse1995(ReadOnlyMemory<byte> bytes, [NotNullWhen(true)] out DaggerfallQbn1995Program? program,
        [NotNullWhen(false)] out string? error)
    {
        return DaggerfallQbn1995Program.TryParse(bytes, out program, out error);
    }

    /// <summary>Parses a QBN with the baked 1.07 operand counts, reporting why rather than throwing.</summary>
    public static bool TryParse(ReadOnlyMemory<byte> bytes, string name, [NotNullWhen(true)] out DaggerfallQbnFile? file,
        [NotNullWhen(false)] out string? error)
    {
        return TryParse(bytes, name, DaggerfallQbnOpcodes.ForBuild(), out file, out error);
    }

    /// <summary>Parses a QBN with the given operand-count table, reporting why rather than throwing.</summary>
    public static bool TryParse(ReadOnlyMemory<byte> bytes, string name, DaggerfallQbnOpcodes opcodes,
        [NotNullWhen(true)] out DaggerfallQbnFile? file, [NotNullWhen(false)] out string? error)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(opcodes);

        file = null;
        var culture = CultureInfo.InvariantCulture;
        var span = bytes.Span;
        if (span.Length < HeaderLength)
        {
            error = string.Create(culture,
                $"{name}: {span.Length} bytes is shorter than the {HeaderLength}-byte QBN header");
            return false;
        }

        var counts = new short[DaggerfallQbnSections.Count];
        var offsets = new short[DaggerfallQbnSections.Count];
        for (var s = 0; s < counts.Length; s++)
        {
            counts[s] = BinaryPrimitives.ReadInt16LittleEndian(span[(CountsOffset + 2 * s)..]);
            offsets[s] = BinaryPrimitives.ReadInt16LittleEndian(span[(OffsetsOffset + 2 * s)..]);
            if (counts[s] < 0)
            {
                error = string.Create(culture, $"{name}: section {s} declares a negative record count, {counts[s]}");
                return false;
            }
        }

        var symbolTable = BinaryPrimitives.ReadUInt32LittleEndian(span[SymbolTableField..]);
        if (!TryTile(span, name, counts, offsets, symbolTable, out var sectionsEnd, out error))
        {
            return false;
        }

        var parsed = new DaggerfallQbnFile(name, bytes, counts, offsets, symbolTable, opcodes);
        if (!parsed.TryReadSymbols(sectionsEnd, out error))
        {
            return false;
        }

        parsed.Decode();
        file = parsed;
        return true;
    }

    /// <summary>The bytes of record <paramref name="index" /> of any section, the unused ones included.</summary>
    public ReadOnlyMemory<byte> RecordBytes(DaggerfallQbnSection section, int index)
    {
        var s = (int)section;
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, (int)Counts[s]);
        var size = DaggerfallQbnSections.RecordSize(section);
        return Bytes.Slice(Offsets[s] + size * index, size);
    }

    /// <summary>The named records of a section (empty for sections 1, 2, 5 and 8).</summary>
    public IReadOnlyList<DaggerfallQbnRecord> NamedRecords(DaggerfallQbnSection section)
    {
        return _named[(int)section] ?? [];
    }

    /// <summary>A named record by section and index, or null when there is none.</summary>
    public DaggerfallQbnRecord? Record(DaggerfallQbnSection section, int index)
    {
        if (!DaggerfallQbnSections.IsDefined((int)section))
        {
            return null;
        }

        var records = NamedRecords(section);
        return index >= 0 && index < records.Count ? records[index] : null;
    }

    /// <summary>
    ///     Every item, place, NPC, foe and clock carrying <paramref name="hash" />, in the order the game's symbol lookup
    ///     searches them; the first entry is the record the game resolves a QRC macro to.
    /// </summary>
    public IReadOnlyList<DaggerfallQbnRecord> FindByHash(uint hash)
    {
        var matches = new List<DaggerfallQbnRecord>();
        foreach (var section in DaggerfallQbnSections.KeyLookupOrder)
        {
            foreach (var record in NamedRecords(section))
            {
                if (record.Hash == hash)
                {
                    matches.Add(record);
                }
            }
        }

        return matches;
    }

    /// <summary>Every state carrying <paramref name="hash" />, in order; a clock's expiry sets the first.</summary>
    public IReadOnlyList<DaggerfallQbnState> FindStatesByHash(uint hash)
    {
        return [.. States.Where(state => state.Hash == hash)];
    }

    private static bool TryTile(ReadOnlySpan<byte> span, string name, short[] counts, short[] offsets, uint symbolTable,
        out int sectionsEnd, [NotNullWhen(false)] out string? error)
    {
        var culture = CultureInfo.InvariantCulture;
        sectionsEnd = HeaderLength;
        var spans = new List<(int Offset, int Section)>();
        for (var s = 0; s < counts.Length; s++)
        {
            if (counts[s] > 0)
            {
                spans.Add((offsets[s], s));
            }
        }

        spans.Sort();
        var position = HeaderLength;
        foreach (var (offset, s) in spans)
        {
            if (offset > position)
            {
                error = string.Create(culture,
                    $"{name}: section {s} starts at {offset}, leaving a gap of {offset - position} byte(s) after the data that ends at {position}");
                return false;
            }

            if (offset < position)
            {
                error = string.Create(culture,
                    $"{name}: section {s} starts at {offset}, overlapping the data that ends at {position}");
                return false;
            }

            var end = offset + counts[s] * DaggerfallQbnSections.RecordSize((DaggerfallQbnSection)s);
            if (end > span.Length)
            {
                error = string.Create(culture,
                    $"{name}: section {s} ({counts[s]} record(s)) runs to byte {end}, past the {span.Length}-byte file");
                return false;
            }

            position = end;
        }

        sectionsEnd = position;
        if (symbolTable != 0 && symbolTable != (uint)position)
        {
            error = string.Create(culture,
                $"{name}: the symbol table is declared at {symbolTable}, but the sections end at {position}");
            return false;
        }

        if (symbolTable == 0 && position != span.Length)
        {
            error = string.Create(culture,
                $"{name}: {span.Length - position} byte(s) follow the last section, which ends at {position}, and there is no symbol table");
            return false;
        }

        error = null;
        return true;
    }

    private bool TryReadSymbols(int start, [NotNullWhen(false)] out string? error)
    {
        var culture = CultureInfo.InvariantCulture;
        error = null;
        if (SymbolTableOffset == 0)
        {
            SymbolTerminator = ReadOnlyMemory<byte>.Empty;
            return true;
        }

        var symbols = new List<DaggerfallQbnSymbol>();
        var position = start;
        while (true)
        {
            if (position + SymbolRecordLength > Bytes.Length)
            {
                error = string.Create(culture,
                    $"{Name}: the symbol table runs past the end at {position}; no full {SymbolRecordLength}-byte terminator follows");
                return false;
            }

            var record = Bytes.Slice(position, SymbolRecordLength);
            if (record.Span[0] == 0)
            {
                SymbolTerminator = record;
                position += SymbolRecordLength;
                break;
            }

            symbols.Add(new DaggerfallQbnSymbol(position, record));
            position += SymbolRecordLength;
        }

        if (position != Bytes.Length)
        {
            error = string.Create(culture,
                $"{Name}: {Bytes.Length - position} byte(s) follow the symbol table's terminator, which ends at {position}");
            return false;
        }

        Symbols = symbols;
        return true;
    }

    private void Decode()
    {
        var diagnostics = new List<DaggerfallQbnDiagnostic>();
        CheckLayout(diagnostics);

        Items = ReadNamed(DaggerfallQbnSection.Item, (i, raw) => new DaggerfallQbnItem(i, raw), diagnostics);
        Npcs = ReadNamed(DaggerfallQbnSection.Npc, (i, raw) => new DaggerfallQbnNpc(i, raw), diagnostics);
        Places = ReadNamed(DaggerfallQbnSection.Place, (i, raw) => new DaggerfallQbnPlace(i, raw), diagnostics);
        Clocks = ReadNamed(DaggerfallQbnSection.Clock, (i, raw) => new DaggerfallQbnClock(i, raw), diagnostics);
        Foes = ReadNamed(DaggerfallQbnSection.Foe, (i, raw) => new DaggerfallQbnFoe(i, raw), diagnostics);
        States = ReadNamed(DaggerfallQbnSection.State, (i, raw) => new DaggerfallQbnState(i, raw), diagnostics);

        CheckPlaces(diagnostics);
        CheckClocks(diagnostics);
        CheckSymbols(diagnostics);
        Actions = ReadActions(diagnostics);
        MessageReferences = CollectMessageReferences();
        Diagnostics = diagnostics;
    }

    private void CheckLayout(List<DaggerfallQbnDiagnostic> diagnostics)
    {
        var culture = CultureInfo.InvariantCulture;
        if (FirstWriterOrderMismatch(true) is { } mismatch && FirstWriterOrderMismatch(false) is not null)
        {
            diagnostics.Add(new DaggerfallQbnDiagnostic(DaggerfallQbnDiagnosticKind.SectionOrder, mismatch));
        }

        DaggerfallQbnSection[] unused =
            [DaggerfallQbnSection.Unused1, DaggerfallQbnSection.Unused2, DaggerfallQbnSection.Unused5];
        foreach (var section in unused)
        {
            if (Counts[(int)section] > 0)
            {
                diagnostics.Add(new DaggerfallQbnDiagnostic(DaggerfallQbnDiagnosticKind.UnusedSectionPopulated,
                    string.Create(culture,
                        $"section {(int)section} holds {Counts[(int)section]} record(s); no FALL.EXE 1.07 code reads it (kept raw)")));
            }
        }

        if (((HeaderFlags & 0x01) != 0) != (SymbolTableOffset != 0))
        {
            diagnostics.Add(new DaggerfallQbnDiagnostic(DaggerfallQbnDiagnosticKind.SymbolFlagDisagrees,
                string.Create(culture,
                    $"header byte 0x0F is 0x{HeaderFlags:X2} but the symbol table offset is {SymbolTableOffset}")));
        }
    }

    /// <summary>
    ///     The first place the offsets leave the writer's layout (each section where the previous one ends, empty ones
    ///     included, section 2 at 0), or null when they follow it. Sections 1 and 5 are tried in both orders.
    /// </summary>
    private string? FirstWriterOrderMismatch(bool oneBeforeFive)
    {
        var order = DaggerfallQbnSections.WriterOrder.ToList();
        if (!oneBeforeFive)
        {
            var one = order.IndexOf(DaggerfallQbnSection.Unused1);
            var five = order.IndexOf(DaggerfallQbnSection.Unused5);
            (order[one], order[five]) = (order[five], order[one]);
        }

        var position = HeaderLength;
        foreach (var section in order)
        {
            var s = (int)section;
            if (Offsets[s] != position)
            {
                return string.Create(CultureInfo.InvariantCulture,
                    $"section {s} is at {Offsets[s]}; the compiler's order (item, place, NPC, 1, 5, clock, state, foe, action) puts it at {position}");
            }

            position += Counts[s] * DaggerfallQbnSections.RecordSize(section);
        }

        return Offsets[(int)DaggerfallQbnSection.Unused2] != 0
            ? string.Create(CultureInfo.InvariantCulture,
                $"section 2 is at {Offsets[(int)DaggerfallQbnSection.Unused2]}; the compiler leaves it at 0")
            : null;
    }

    private T[] ReadNamed<T>(DaggerfallQbnSection section, Func<int, ReadOnlyMemory<byte>, T> create,
        List<DaggerfallQbnDiagnostic> diagnostics) where T : DaggerfallQbnRecord
    {
        var count = Counts[(int)section];
        var records = new T[count];
        for (var i = 0; i < count; i++)
        {
            records[i] = create(i, RecordBytes(section, i));
            if (records[i].StoredIndex != i)
            {
                diagnostics.Add(new DaggerfallQbnDiagnostic(DaggerfallQbnDiagnosticKind.RecordIndexMismatch,
                    string.Create(CultureInfo.InvariantCulture,
                        $"{DaggerfallQbnSections.Label(section)}{i} leads with index {records[i].StoredIndex}")));
            }
        }

        _named[(int)section] = records;
        return records;
    }

    private void CheckPlaces(List<DaggerfallQbnDiagnostic> diagnostics)
    {
        foreach (var place in Places.Where(p => p.Scope == DaggerfallQbnPlaceScope.Unknown))
        {
            diagnostics.Add(new DaggerfallQbnDiagnostic(DaggerfallQbnDiagnosticKind.PlaceScopeUnknown,
                string.Create(CultureInfo.InvariantCulture,
                    $"L{place.Index}: scope byte {place.ScopeByte} is not 0 (permanent), 1 (local) or 2 (remote)")));
        }
    }

    private void CheckClocks(List<DaggerfallQbnDiagnostic> diagnostics)
    {
        var culture = CultureInfo.InvariantCulture;
        var stateHashes = States.Select(s => s.Hash).ToHashSet();
        foreach (var clock in Clocks)
        {
            if (!clock.IsKindKnown)
            {
                diagnostics.Add(new DaggerfallQbnDiagnostic(DaggerfallQbnDiagnosticKind.ClockKindUnknown,
                    string.Create(culture, $"C{clock.Index}: kind {clock.Kind} is past the six-entry tables")));
            }
            else
            {
                CheckEndpoint(diagnostics, clock, "A", clock.UsesEndpointA, clock.EndpointASection, clock.EndpointAIndex);
                CheckEndpoint(diagnostics, clock, "B", clock.UsesEndpointB, clock.EndpointBSection, clock.EndpointBIndex);
            }

            if (!stateHashes.Contains(clock.Hash))
            {
                diagnostics.Add(new DaggerfallQbnDiagnostic(DaggerfallQbnDiagnosticKind.ClockWithoutState,
                    string.Create(culture,
                        $"C{clock.Index}: no state carries its hash 0x{clock.Hash:X}, so its expiry sets nothing")));
            }
        }
    }

    private void CheckEndpoint(List<DaggerfallQbnDiagnostic> diagnostics, DaggerfallQbnClock clock, string which,
        bool used, DaggerfallQbnSection section, int index)
    {
        if (used && (index < 0 || index >= Counts[(int)section]))
        {
            diagnostics.Add(new DaggerfallQbnDiagnostic(DaggerfallQbnDiagnosticKind.ClockEndpointOutOfRange,
                string.Create(CultureInfo.InvariantCulture,
                    $"C{clock.Index}: endpoint {which} is {DaggerfallQbnSections.Label(section)}{index}, but the section holds {Counts[(int)section]} record(s)")));
        }
    }

    private void CheckSymbols(List<DaggerfallQbnDiagnostic> diagnostics)
    {
        var culture = CultureInfo.InvariantCulture;
        foreach (var symbol in Symbols)
        {
            if (!symbol.NameTerminated)
            {
                diagnostics.Add(new DaggerfallQbnDiagnostic(DaggerfallQbnDiagnosticKind.SymbolNameUnterminated,
                    string.Create(culture, $"symbol at {symbol.Offset}: '{symbol.Name}' fills its 20 bytes with no NUL")));
            }

            var named = DaggerfallQbnSections.IsDefined(symbol.SectionByte) &&
                        Record((DaggerfallQbnSection)symbol.SectionByte, symbol.RecordIndex) is not null;
            if (!named)
            {
                diagnostics.Add(new DaggerfallQbnDiagnostic(DaggerfallQbnDiagnosticKind.SymbolOutOfRange,
                    string.Create(culture,
                        $"symbol '{symbol.Name}' names section {symbol.SectionByte} index {symbol.RecordIndex}, which holds no named record")));
            }
        }
    }

    private DaggerfallQbnAction[] ReadActions(List<DaggerfallQbnDiagnostic> diagnostics)
    {
        var culture = CultureInfo.InvariantCulture;
        var count = Counts[(int)DaggerfallQbnSection.Action];
        var actions = new DaggerfallQbnAction[count];
        for (var i = 0; i < count; i++)
        {
            var raw = RecordBytes(DaggerfallQbnSection.Action, i);
            var opcode = BinaryPrimitives.ReadInt16LittleEndian(raw.Span);
            var fileCount = BinaryPrimitives.ReadInt16LittleEndian(raw.Span[4..]);
            int effective;
            if (Opcodes.TryGetOperandCount(opcode, out var tableCount))
            {
                effective = tableCount;
                if (fileCount != tableCount)
                {
                    var residue = fileCount < tableCount
                        ? string.Create(culture,
                            $"; slots {Math.Max((int)fileCount, 0)}..{tableCount - 1} are residue the game resolves")
                        : string.Empty;
                    diagnostics.Add(new DaggerfallQbnDiagnostic(DaggerfallQbnDiagnosticKind.OperandCountDiffers,
                        string.Create(culture,
                            $"#{i} (op {opcode}): the file stores {fileCount} operand(s), {Opcodes.Source} gives {tableCount}{residue}")));
                }
            }
            else
            {
                diagnostics.Add(new DaggerfallQbnDiagnostic(DaggerfallQbnDiagnosticKind.OpcodeOutsideTable,
                    string.Create(culture,
                        $"#{i}: op {opcode} is outside the {Opcodes.OpcodeCount}-entry {DaggerfallQbnOpcodes.BuildLabel(Opcodes.Build)} table; its stored count {fileCount} is used")));
                effective = Math.Clamp((int)fileCount, 0, DaggerfallQbnOpcodes.MaximumOperands);
                if (effective != fileCount)
                {
                    diagnostics.Add(new DaggerfallQbnDiagnostic(DaggerfallQbnDiagnosticKind.OperandCountOutOfRange,
                        string.Create(culture, $"#{i}: operand count {fileCount} clamped to {effective}")));
                }
            }

            actions[i] = new DaggerfallQbnAction(i, raw, effective);
            foreach (var operand in actions[i].Operands)
            {
                CheckOperand(diagnostics, actions[i], operand);
            }
        }

        return actions;
    }

    private void CheckOperand(List<DaggerfallQbnDiagnostic> diagnostics, DaggerfallQbnAction action,
        DaggerfallQbnOperand operand)
    {
        if (operand.Kind != DaggerfallQbnOperandKind.Reference)
        {
            return;
        }

        var culture = CultureInfo.InvariantCulture;
        var where = string.Create(culture,
            $"#{action.Index} (op {action.Opcode}) slot {operand.Slot}{(operand.IsResidue ? " (residue)" : string.Empty)}");
        var section = operand.Section;
        var index = operand.RecordIndex;
        if (!DaggerfallQbnSections.IsDefined(section) || !DaggerfallQbnSections.IsNamed((DaggerfallQbnSection)section))
        {
            diagnostics.Add(new DaggerfallQbnDiagnostic(DaggerfallQbnDiagnosticKind.OperandSectionInvalid,
                string.Create(culture,
                    $"{where}: reference 0x{operand.PackedReference:X8} decodes to section {section}, which holds no named records")));
        }
        else if (index >= Counts[section])
        {
            diagnostics.Add(new DaggerfallQbnDiagnostic(DaggerfallQbnDiagnosticKind.OperandIndexOutOfRange,
                string.Create(culture,
                    $"{where}: {DaggerfallQbnSections.Label((DaggerfallQbnSection)section)}{index} is past the {Counts[section]} record(s) of section {section}")));
        }

        if (operand.StoredSection != section)
        {
            diagnostics.Add(new DaggerfallQbnDiagnostic(DaggerfallQbnDiagnosticKind.OperandSectionDisagrees,
                string.Create(culture,
                    $"{where}: the stored section word is {operand.StoredSection}; the packed reference gives {section}")));
        }

        if (operand.StoredValue == index)
        {
            return;
        }

        var aliases = operand.StoredValue > 0xFF && (operand.StoredValue & 0xFF) == index;
        diagnostics.Add(new DaggerfallQbnDiagnostic(
            aliases ? DaggerfallQbnDiagnosticKind.OperandIndexAliases : DaggerfallQbnDiagnosticKind.OperandIndexDisagrees,
            aliases
                ? string.Create(culture,
                    $"{where}: the stored index {operand.StoredValue} (0x{operand.StoredValue:X}) aliases to {index} in the packed byte; the game uses {index}")
                : string.Create(culture,
                    $"{where}: the stored index is {operand.StoredValue}; the packed reference gives {index}, which the game uses")));
    }

    private List<DaggerfallQbnMessageReference> CollectMessageReferences()
    {
        var references = new List<DaggerfallQbnMessageReference>();
        foreach (var action in Actions)
        {
            if (action.MessageKind == DaggerfallQbnMessageKind.Quest)
            {
                references.Add(new DaggerfallQbnMessageReference(DaggerfallQbnMessageSource.Action, action.Index,
                    action.MessageId));
            }

            if (action.PromptMessage is { Kind: DaggerfallQbnMessageKind.Quest } prompt)
            {
                references.Add(new DaggerfallQbnMessageReference(DaggerfallQbnMessageSource.Prompt, action.Index,
                    prompt.Id));
            }

            var (source, slot) = action.Opcode switch
            {
                23 => (DaggerfallQbnMessageSource.LogEntry, 1),
                38 => (DaggerfallQbnMessageSource.RumorMill, 1),
                _ => (DaggerfallQbnMessageSource.Action, -1)
            };
            if (slot >= 0 && slot < action.Operands.Count &&
                action.Operands[slot].Kind == DaggerfallQbnOperandKind.Immediate)
            {
                references.Add(new DaggerfallQbnMessageReference(source, action.Index,
                    action.Operands[slot].StoredValue));
            }
        }

        foreach (var item in Items)
        {
            AddRecordMessage(references, DaggerfallQbnMessageSource.ItemMessage1, item.Index, item.Message1);
            AddRecordMessage(references, DaggerfallQbnMessageSource.ItemMessage2, item.Index, item.Message2);
        }

        foreach (var npc in Npcs)
        {
            AddRecordMessage(references, DaggerfallQbnMessageSource.NpcMessage1, npc.Index, npc.Message1);
            AddRecordMessage(references, DaggerfallQbnMessageSource.NpcMessage2, npc.Index, npc.Message2);
        }

        foreach (var place in Places)
        {
            AddRecordMessage(references, DaggerfallQbnMessageSource.PlaceMessage1, place.Index, place.Message1);
            AddRecordMessage(references, DaggerfallQbnMessageSource.PlaceMessage2, place.Index, place.Message2);
        }

        return references;
    }

    private static void AddRecordMessage(List<DaggerfallQbnMessageReference> references,
        DaggerfallQbnMessageSource source, int index, ushort message)
    {
        // Record message fields use 0 for none (the talk and letter code compare them against 0).
        if (message != 0)
        {
            references.Add(new DaggerfallQbnMessageReference(source, index, message));
        }
    }
}
