using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Daggerfall;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>Preview admission counts before existing allocating parsers; these are not format or heap limits.</summary>
internal static class DaggerfallQuestPreviewLimits
{
    internal const int Operations = 2;
    internal const int HalfBytes = 1 << 20;
    internal const int QbnRecords = 4096;
    internal const int MaximumSymbols = 4096;
    internal const int QrcRows = 4096;
    internal const long ReferencedTextBytes = 8L << 20;
    internal const int MaximumSubrecords = 32768;
    internal const int LineOpportunities = 131072;
    internal const int MaximumMacros = 8192;
    internal const long MacroLookupWork = 16777216;
    internal const int CountBytes = 4096;
    internal const int FactionBytes = 1 << 20;
    internal const int FactionLines = 32768;
    // MAGIC.DEF: retail is 3,662 bytes (59 records of 62); the count cannot exceed what the bytes hold, so this also
    // bounds DaggerfallMagicDef.Parse's records (1,056 at most).
    internal const int MagicBytes = 1 << 16;
    internal const int CatalogEntries = 32768;
    internal const int NamespaceCount = 8;
    internal const int ConcreteLayers = 32;
    internal const int LayerDepth = 8;
    internal const int ObservationNodes = (ConcreteLayers + 1) * (LayerDepth + 1);
    internal const int ArchiveDirectoryEntries = 4096;
    internal const int MapsEntryBytes = 8 << 20;
    internal const long MapsBytes = 64L << 20;
    internal const int MapsLocations = 32768;
    internal const int MapsBuildings = 1048576;
    internal const int MapsDungeons = 16384;
    internal const int MapsBlocks = 262144;
    internal const long MapsFramingBytes = 128L << 20;

    internal static QuestAdmission Measure(byte[]? qbn, byte[]? qrc, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var program = qbn is null ? default : MeasureProgram(qbn, token);
        var text = qrc is null ? default : MeasureText(qrc, token, program.Demo1995,
            qbn is null && DaggerfallTextFile.HasFinalMessage(qrc));
        // Demo key resolution uses a dictionary for diagnostics, listing and structured reference rows.
        var work = program.Demo1995 ? 3L * text.Macros : checked(2L * text.Macros * program.LookupRecords);
        Demand(work <= MacroLookupWork, "QRC macro lookup work exceeds the preview budget.");
        return new QuestAdmission(qbn?.Length ?? 0, qrc?.Length ?? 0, program, text, work);
    }

    internal static ProgramAdmission MeasureProgram(ReadOnlySpan<byte> bytes, CancellationToken token)
    {
        Demand(bytes.Length <= HalfBytes, "QBN bytes exceed the preview budget.");
        token.ThrowIfCancellationRequested();
        // A short header is safe for the existing TryParse refusal and remains ProgramError, not absence.
        var demo1995 = DaggerfallQbn1995Program.Is1995Layout(bytes);
        if (bytes.Length < (demo1995 ? DaggerfallQbn1995Program.HeaderLength : DaggerfallQbnFile.HeaderLength))
            return default;
        var records = 0;
        var lookups = 0;
        for (var section = 0; section < DaggerfallQbnSections.Count; section++)
        {
            token.ThrowIfCancellationRequested();
            var count = BinaryPrimitives.ReadInt16LittleEndian(bytes[(DaggerfallQbnFile.CountsOffset + section * 2)..]);
            Demand(count >= 0, "QBN has a negative declared record count.");
            records = checked(records + count);
            Demand(records <= QbnRecords, "QBN declared records exceed the preview budget.");
            if (section is 0 or 3 or 4 || !demo1995 && section is (6 or 7))
                lookups += count;
        }
        // On the 56-byte layout the first record occupies the retail symbol-pointer field.
        if (demo1995)
            return new ProgramAdmission(records, lookups, 0, Demo1995: true);
        var symbolStart = BinaryPrimitives.ReadUInt32LittleEndian(bytes[DaggerfallQbnFile.SymbolTableField..]);
        var symbols = 0;
        // Invalid offsets are safely refused by TryTile before symbol allocation. Do not invent parser diagnostics.
        if (symbolStart >= DaggerfallQbnFile.HeaderLength && symbolStart < bytes.Length)
        {
            for (var position = (long)symbolStart; position + DaggerfallQbnFile.SymbolRecordLength <= bytes.Length;
                 position += DaggerfallQbnFile.SymbolRecordLength)
            {
                token.ThrowIfCancellationRequested();
                if (bytes[(int)position] == 0)
                    break;
                Demand(++symbols <= MaximumSymbols, "QBN symbols exceed the preview budget.");
            }
        }
        return new ProgramAdmission(records, lookups, symbols);
    }

    internal static TextAdmission MeasureText(ReadOnlySpan<byte> bytes, CancellationToken token, bool demo1995 = false,
        bool standaloneFinalMessage = false)
    {
        Demand(bytes.Length <= HalfBytes && bytes.Length >= 2, "QRC byte length is outside preview framing.");
        var header = BinaryPrimitives.ReadUInt16LittleEndian(bytes);
        Demand(header >= 6 && header % 6 == 0 && 2L + header <= bytes.Length, "QRC has an invalid entry table.");
        var rows = DaggerfallTextFile.RecordCount(bytes.Slice(2, header), demo1995 || standaloneFinalMessage);
        Demand(rows <= QrcRows, "QRC table rows exceed the preview budget.");
        long rawBytes = 0;
        var subrecords = 0;
        var lines = 0;
        var macros = 0;
        for (var row = 0; row < rows; row++)
        {
            token.ThrowIfCancellationRequested();
            var offset = BinaryPrimitives.ReadUInt32LittleEndian(bytes[(4 + row * 6)..]);
            Demand(offset < bytes.Length, "QRC record starts outside the file.");
            var position = (int)offset;
            var remaining = ReferencedTextBytes - rawBytes;
            // Same literal first 0xFE as TextFile.Parse, including a prefix argument that happens to be 0xFE.
            while (position < bytes.Length && position - (long)offset < remaining && bytes[position] != 0xFE)
            {
                if ((position & 1023) == 0)
                    token.ThrowIfCancellationRequested();
                position++;
            }
            Demand(position < bytes.Length && position - (long)offset < remaining && bytes[position] == 0xFE,
                "QRC has no literal terminator within its remaining referenced-byte budget.");
            rawBytes = checked(rawBytes + position - offset + 1);
            var raw = bytes[(int)offset..position];
            // SplitSubrecords always emits a final range, including the empty range after a trailing separator.
            Demand(++subrecords <= MaximumSubrecords && ++lines <= LineOpportunities,
                "QRC subrecord or rendering-line budget exceeded.");
            for (var cursor = 0; cursor < raw.Length;)
            {
                if ((cursor & 1023) <= 1)
                    token.ThrowIfCancellationRequested();
                var value = raw[cursor];
                if (value == DaggerfallTextTokens.SubrecordSeparator)
                    Demand(++subrecords <= MaximumSubrecords && ++lines <= LineOpportunities,
                        "QRC subrecord or rendering-line budget exceeded.");
                else if (value is DaggerfallTextTokens.NewLine or DaggerfallTextTokens.JustifyLeft
                         or DaggerfallTextTokens.JustifyCenter or DaggerfallTextTokens.EndOfPage)
                    Demand(++lines <= LineOpportunities, "QRC rendering-line budget exceeded.");
                else if (demo1995 && value == (byte)'%' &&
                         DaggerfallQbn1995Macro.TryRead(raw[cursor..], out _, out _, out _))
                    Demand(++macros <= MaximumMacros, "QRC macros exceed the preview budget.");
                cursor += DaggerfallTextTokens.TakesArgument(value) ? 2 : 1;
            }
            // The existing view scans retail delimiters as well. Each pass counts its own grammar independently.
            macros = checked(macros + CountMacros(raw, token));
            Demand(macros <= MaximumMacros, "QRC macros exceed the preview budget.");
        }
        token.ThrowIfCancellationRequested();
        return new TextAdmission(rows, rawBytes, subrecords, lines, macros);
    }

    private static int CountMacros(ReadOnlySpan<byte> raw, CancellationToken token)
    {
        var count = 0;
        var cursor = 0;
        while (cursor < raw.Length)
        {
            CheckByte(cursor, token);
            var opener = raw[cursor++];
            if (opener is not ((byte)'_' or (byte)'='))
                continue;
            count++;
            Demand(count <= MaximumMacros, "QRC macros exceed the preview budget.");
            while (cursor < raw.Length && raw[cursor] == opener)
                CheckByte(cursor++, token);
            while (cursor < raw.Length && raw[cursor] is not ((byte)'_' or (byte)'`'))
                CheckByte(cursor++, token);
            if (cursor < raw.Length && raw[cursor] == (byte)'`')
            {
                cursor++;
                while (cursor < raw.Length && raw[cursor] != (byte)'_')
                    CheckByte(cursor++, token);
            }
            if (cursor < raw.Length)
                cursor++;
        }
        return count;
    }

    internal static void CheckFactions(ReadOnlySpan<byte> bytes, CancellationToken token)
    {
        Demand(bytes.Length <= FactionBytes, "Faction bytes exceed the preview budget.");
        var lines = 1;
        for (var index = 0; index < bytes.Length; index++)
        {
            CheckByte(index, token);
            if (bytes[index] == (byte)'\n')
                Demand(++lines <= FactionLines, "Faction lines exceed the preview budget.");
        }
        token.ThrowIfCancellationRequested();
    }

    internal static void MeasureRegion(ReadOnlySpan<byte> names, ReadOnlySpan<byte> table,
        ReadOnlySpan<byte> exteriors, ReadOnlySpan<byte> dungeons, MapsAdmission totals, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (names.IsEmpty)
        {
            Demand(table.IsEmpty && exteriors.IsEmpty && dungeons.Length is 0 or 4,
                "Empty MAPNAMES has incompatible sibling framing.");
            return; // The current parser ignores the four dungeon bytes in this empty-name shape.
        }
        Demand(names.Length >= 4, "MAPNAMES has no count.");
        var locations = BinaryPrimitives.ReadUInt32LittleEndian(names);
        Demand(4L + locations * 32L == names.Length && locations * 17L == table.Length
               && locations * 4L <= exteriors.Length, "MAPS location tables do not frame exactly.");
        totals.Locations = checked(totals.Locations + locations);
        Demand(totals.Locations <= MapsLocations, "MAPS location occurrences exceed the preview budget.");
        for (var index = 0; index < (int)locations; index++)
        {
            if ((index & 255) == 0)
                token.ThrowIfCancellationRequested();
            var start = locations * 4L + BinaryPrimitives.ReadUInt32LittleEndian(exteriors[(index * 4)..]);
            var header = RecordHeader(exteriors, start);
            var buildingHeader = checked(header + 112L);
            Demand(buildingHeader + 7 <= exteriors.Length, "MAPS exterior lacks its building header.");
            var buildings = BinaryPrimitives.ReadUInt16LittleEndian(exteriors[(int)buildingHeader..]);
            totals.Buildings = checked(totals.Buildings + buildings);
            Demand(totals.Buildings <= MapsBuildings, "MAPS building occurrences exceed the preview budget.");
            var end = checked(buildingHeader + 7 + buildings * 26L + 416);
            Demand(end <= exteriors.Length, "MAPS exterior framing is truncated.");
            ChargeFrame(totals, end - start);
        }
        if (!dungeons.IsEmpty)
        {
            Demand(dungeons.Length >= 4, "MAPDITEM has no count.");
            var rows = BinaryPrimitives.ReadUInt32LittleEndian(dungeons);
            totals.Dungeons = checked(totals.Dungeons + rows);
            Demand(totals.Dungeons <= MapsDungeons, "MAPS dungeon row occurrences exceed the preview budget.");
            var tableEnd = checked(4L + rows * 8L);
            Demand(tableEnd <= dungeons.Length, "MAPDITEM offset table is truncated.");
            for (var index = 0; index < (int)rows; index++)
            {
                if ((index & 255) == 0)
                    token.ThrowIfCancellationRequested();
                var start = tableEnd + BinaryPrimitives.ReadUInt32LittleEndian(dungeons[(4 + index * 8)..]);
                var header = RecordHeader(dungeons, start);
                var end = checked(header + 112L + 17 + 32 * 4);
                Demand(end <= dungeons.Length, "MAPDITEM fixed slot area is truncated.");
                var blocks = BinaryPrimitives.ReadUInt16LittleEndian(dungeons[(header + 112 + 10)..]);
                Demand(blocks <= 32, "MAPDITEM used block count exceeds its fixed slots.");
                totals.Blocks = checked(totals.Blocks + blocks);
                Demand(totals.Blocks <= MapsBlocks, "MAPS block occurrences exceed the preview budget.");
                ChargeFrame(totals, end - start);
            }
        }
        token.ThrowIfCancellationRequested();
    }

    private static int RecordHeader(ReadOnlySpan<byte> bytes, long start)
    {
        Demand(start >= 0 && start + 4 <= bytes.Length, "MAPS record has no door count.");
        var doors = BinaryPrimitives.ReadUInt32LittleEndian(bytes[(int)start..]);
        var header = checked(start + 4 + doors * 6L);
        Demand(header + 112 <= bytes.Length && header <= int.MaxValue,
            "MAPS door/header framing exceeds the bounded input.");
        return (int)header;
    }

    private static void ChargeFrame(MapsAdmission totals, long bytes)
    {
        totals.FramingBytes = checked(totals.FramingBytes + bytes);
        Demand(totals.FramingBytes <= MapsFramingBytes, "MAPS referenced framing exceeds the preview budget.");
    }

    private static void CheckByte(int index, CancellationToken token)
    {
        if ((index & 1023) <= 1)
            token.ThrowIfCancellationRequested();
    }

    private static void Demand(bool condition, string reason)
    {
        if (!condition)
            throw new InvalidDataException(reason);
    }

    internal readonly record struct ProgramAdmission(int Records, int LookupRecords, int Symbols, bool Demo1995 = false);
    internal readonly record struct TextAdmission(int Rows, long ReferencedBytes, int Subrecords, int Lines, int Macros);
    internal sealed record QuestAdmission(int QbnBytes, int QrcBytes, ProgramAdmission Program, TextAdmission Text,
        long MacroWork);

    /// <summary>Mutable admission counters exist only while constructing one component; never retained in a preview.</summary>
    internal sealed class MapsAdmission
    {
        internal long Locations { get; set; }
        internal long Buildings { get; set; }
        internal long Dungeons { get; set; }
        internal long Blocks { get; set; }
        internal long FramingBytes { get; set; }
    }
}
