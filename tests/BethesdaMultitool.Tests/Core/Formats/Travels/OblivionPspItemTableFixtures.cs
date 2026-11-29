using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

namespace BethesdaMultitool.Tests.Core.Formats.Travels;

/// <summary>
///     Little-endian writers for synthetic Oblivion PSP <c>rwID_ITEMS</c>, <c>rwID_RULES</c> and <c>rwID_ICONS</c>
///     payloads, on <see cref="OblivionPspBlockFixtures.Container" />. The tables below are typed from the item layout study,
///     never from the production <see cref="OblivionPspItemLayout" /> or <see cref="OblivionPspNamedTextLayout" />:
///     <c>TestOutput/mobile-20261111/PSP-ITEMS/layout/LAYOUT.md</c> sections 1 (lines 73 to 78: one pair per pointer
///     field, null ones included, in rising field order with the type header's (4, 8) LAST), 2 (the 8-byte type header and
///     the pool), 3.2 (the 212-byte record), 3.5 (the 176-byte record), 4 and 5 (the 40-byte icon and rule records), and the
///     dumps <c>dumps/2007-4-27/GlobalStream-R4-rwID_ITEMS.txt</c>, <c>-R7-rwID_ICONS.txt</c>, <c>-R8-rwID_RULES.txt</c>.
/// </summary>
/// <remarks>
///     The block is written as the dumps show it: the type header, the record array, then the pool, each distinct string
///     once in record order (the asset, then rule1 to rule3; a rule or icon record's one string), the empty string shared.
///     Set pointers store a made-up nonzero address word, null pointers 0. A record may be written at another size (the
///     desynchronized controls): its fields stay at their offsets, a field that no longer fits is dropped with its pair, and
///     added bytes are 0. A table with no records gets a null array pointer: the only form that tiles an empty table (the
///     container refuses a target at B, and any byte after the header would be unclaimed); no retail table is empty.
///     Hashes are this file's own add fold (<see cref="Fold31" />), pinned against the main session's measured values.
/// </remarks>
internal static class OblivionPspItemTableFixtures
{
    /// <summary>The type word of every item table (LAYOUT.md 1).</summary>
    public const uint ItemsWord = 0x1101;

    /// <summary>The type word of every rule table.</summary>
    public const uint RulesWord = 0x1104;

    /// <summary>The type word of every icon table.</summary>
    public const uint IconsWord = 0x1400;

    /// <summary>A null pointer's stored target.</summary>
    public const uint NullTarget = 0xFFFFFFFF;

    /// <summary>The type header's length, and record 0's block offset (LAYOUT.md 2).</summary>
    public const int HeaderBytes = 8;

    private const uint AddressBase = 0x00BF0000;
    private const byte Unwritten = 0xCD;
    private const int NameBytes = 32;
    private const int NamedTextBytes = 40;

    /// <summary>Two unwritten bytes as every measured record and header holds them.</summary>
    private static readonly byte[] UnwrittenPair = [Unwritten, Unwritten];

    /// <summary>LAYOUT.md 3.2: 212 bytes; element +0x94, numbers +0xB8, fill +0xC2, rule1 +0xC4, tail +0xD0.</summary>
    private static readonly ItemTable R212Table = new(212, 0x94, 0xB8, 0xC2, 0xC4, 0xD0);

    /// <summary>LAYOUT.md 3.5: 176 bytes; no element, numbers +0x94, fill +0x9E, rule1 +0xA0, tail +0xAC.</summary>
    private static readonly ItemTable R176Table = new(176, null, 0x94, 0x9E, 0xA0, 0xAC);

    /// <summary>
    ///     The string-key fold, this file's own: h = h x 33 + byte over the Latin-1 bytes, start 0, 32-bit wrap, then the top
    ///     bit cleared (LAYOUT.md lines 113 to 118).
    /// </summary>
    public static uint Fold31(string text)
    {
        uint value = 0;
        foreach (var b in Encoding.Latin1.GetBytes(text))
        {
            value = unchecked((value * 33) + b);
        }

        return value & 0x7FFFFFFF;
    }

    /// <summary>A hashed name whose stored hash is the fold of its text and whose buffer is the text, then zeros.</summary>
    public static FixtureName N(string text)
    {
        return new FixtureName(text);
    }

    /// <summary>Record 0 of every measured item table (K2-2007-4-27 line 144): every name UNDEFINED, four null pointers, numbers 0.</summary>
    public static FixtureItem Undefined()
    {
        return new FixtureItem(N("UNDEFINED"), N("UNDEFINED"), N("UNDEFINED"), null, N("UNDEFINED"), N("UNDEFINED"), 0, 0, 0, 0, 0,
            null, null, null);
    }

    /// <summary>GOLDCOIN, 2007-4-27 record 1 (K2-2007-4-27 line 145).</summary>
    public static FixtureItem GoldCoin()
    {
        return new FixtureItem(N("GOLDCOIN"), N("MISC"), N("MISC"), "psp_item_goldcoin", N("ICON_GOLDCOIN"), N(string.Empty),
            0, 1, 0, 0, 1, string.Empty, string.Empty, string.Empty);
    }

    /// <summary>M_FLESH, 2007-4-27 record 11 (K2-2007-4-27 line 155): tail 1.</summary>
    public static FixtureItem MortFlesh()
    {
        return new FixtureItem(N("M_FLESH"), N("ALCHEMY"), N("INGREDIENTS"), "psp_item_mort_flesh", N("ICON_MORTFLESH"),
            N(string.Empty), 15, 25, 0, 0, 1, string.Empty, string.Empty, "Mod(This.Health,This.Health-5)", 1);
    }

    /// <summary>MGK_DEMORALIZE, 2007-4-27 record 298 (K2-2007-4-27 line 442): rule1 and rule2 one string, tail 0.</summary>
    public static FixtureItem Demoralize()
    {
        return new FixtureItem(N("MGK_DEMORALIZE"), N("TARGETMAGIC"), N("ILLUSION"), "spell_Demoralize",
            N("ICON_COMMANDILLUSION"), N(string.Empty), 0, 8, 20, 0, 50, "<enter rule>", "<enter rule>",
            "Mod(This.Magicka,This.Magicka-8)");
    }

    /// <summary>CHEATBLADE, 2006-11-21 record 1 (K2-2006-11-21 line 309).</summary>
    public static FixtureItem CheatBlade()
    {
        return new FixtureItem(N("CHEATBLADE"), N("ALCHEMY"), N("POTIONS"), "cht_ptn_blade", N("POTION"), N(string.Empty),
            1, 1, 0, 0, 1, string.Empty, string.Empty, "Mod(This.blade_growth,This.blade_growth+40)");
    }

    /// <summary>An item named <paramref name="name" /> with no null pointer and nothing outside the measured values.</summary>
    public static FixtureItem Simple(string name)
    {
        return new FixtureItem(N(name), N("MISC"), N("MISC"), string.Empty, N("ICON_BADITEM"), N(string.Empty), 15, 25, 0, 0, 1,
            string.Empty, string.Empty, string.Empty);
    }

    /// <summary>UNDEFINED, GOLDCOIN, M_FLESH and MGK_DEMORALIZE: four 212-byte records at block offsets 8, 220, 432 and 644.</summary>
    public static FixtureItem[] FourR212()
    {
        return [Undefined(), GoldCoin(), MortFlesh(), Demoralize()];
    }

    /// <summary>UNDEFINED and CHEATBLADE: two 176-byte records at block offsets 8 and 184.</summary>
    public static FixtureItem[] TwoR176()
    {
        return [Undefined(), CheatBlade()];
    }

    /// <summary>
    ///     Writes an item block and its pairs.
    /// </summary>
    /// <param name="family">Which of this file's two record tables is used.</param>
    /// <param name="items">The records, array order.</param>
    /// <param name="recordSizeDelta">Bytes added to (or taken from) every record.</param>
    /// <param name="arrayStart">Where the array begins (8; another value leaves zero bytes before it and points the header there).</param>
    /// <param name="storedCount">The count word to store, when not the number of records.</param>
    /// <param name="pointerFirst">A quest-style header: the array pointer at block offset 0, the count at 4, the fill at 6.</param>
    /// <param name="swapIconAndAsset">The icon name at +0x6C and the asset pointer at +0x90.</param>
    /// <param name="reversePool">The pool strings in the reverse order.</param>
    /// <param name="headerFill">The type header's two unwritten bytes, when not CD CD.</param>
    public static TableFixture Items(OblivionPspItemFamily family, IReadOnlyList<FixtureItem> items, int recordSizeDelta = 0,
        int arrayStart = HeaderBytes, int? storedCount = null, bool pointerFirst = false, bool swapIconAndAsset = false,
        bool reversePool = false, byte[]? headerFill = null)
    {
        var table = family == OblivionPspItemFamily.R176 ? R176Table : R212Table;
        var size = table.Size + recordSizeDelta;
        var texts = new List<string?>();
        foreach (var item in items)
        {
            texts.Add(item.Asset);
            texts.Add(item.Rule1);
            texts.Add(item.Rule2);
            texts.Add(item.Rule3);
        }

        var pool = Pool(texts, arrayStart + items.Count * size, reversePool);
        var block = new byte[pool.End];
        pool.WriteTo(block);
        var pairs = new List<(uint Field, uint Target)>();
        var recordOffsets = new List<int>(items.Count);
        for (var index = 0; index < items.Count; index++)
        {
            var item = items[index];
            var offset = arrayStart + index * size;
            recordOffsets.Add(offset);
            var record = new Slot(block, offset, size, pairs);
            record.Name(0x00, item.Name);
            record.Name(0x24, item.Class);
            record.Name(0x48, item.Category);
            if (swapIconAndAsset)
            {
                record.Name(0x6C, item.Icon);
                record.Pointer(0x90, pool.At(item.Asset));
            }
            else
            {
                record.Pointer(0x6C, pool.At(item.Asset));
                record.Name(0x70, item.Icon);
            }

            if (table.Element is { } element)
            {
                record.Name(element, item.Element);
            }

            record.U16(table.Numbers, item.N1);
            record.U16(table.Numbers + 2, item.N2);
            record.U16(table.Numbers + 4, item.N3);
            record.U16(table.Numbers + 6, item.N4);
            record.U16(table.Numbers + 8, item.N5);
            record.Bytes(table.Fill, item.Fill ?? UnwrittenPair);
            record.Pointer(table.Rule1, pool.At(item.Rule1));
            record.Pointer(table.Rule1 + 4, pool.At(item.Rule2));
            record.Pointer(table.Rule1 + 8, pool.At(item.Rule3));
            record.U32(table.Tail, item.Tail);
        }

        var header = new Slot(block, 0, arrayStart, pairs);
        int? arrayTarget = items.Count > 0 ? arrayStart : null;
        var count = (ushort)(storedCount ?? items.Count);
        if (pointerFirst)
        {
            header.Pointer(0, arrayTarget);
            header.U16(4, count);
            header.Bytes(6, headerFill ?? UnwrittenPair);
        }
        else
        {
            header.U16(0, count);
            header.Bytes(2, headerFill ?? UnwrittenPair);
            header.Pointer(4, arrayTarget);
        }

        return new TableFixture(ItemsWord, block, pairs, recordOffsets, pool.Offsets);
    }

    /// <summary>Writes a rule or icon block (LAYOUT.md 4 and 5) and its pairs.</summary>
    /// <param name="typeWord">The type word of the payload.</param>
    /// <param name="records">The records, array order.</param>
    /// <param name="recordSizeDelta">Bytes added to (or taken from) every 40-byte record.</param>
    /// <param name="textPointerFirst">The string pointer at +0x00 and the hashed name at +0x04.</param>
    public static TableFixture NamedText(uint typeWord, FixtureNamedText[] records, int recordSizeDelta = 0,
        bool textPointerFirst = false)
    {
        var size = NamedTextBytes + recordSizeDelta;
        var pool = Pool(records.Select(static record => record.Text), HeaderBytes + records.Length * size, false);
        var block = new byte[pool.End];
        pool.WriteTo(block);
        var pairs = new List<(uint Field, uint Target)>();
        var recordOffsets = new List<int>(records.Length);
        for (var index = 0; index < records.Length; index++)
        {
            var offset = HeaderBytes + index * size;
            recordOffsets.Add(offset);
            var slot = new Slot(block, offset, size, pairs);
            if (textPointerFirst)
            {
                slot.Pointer(0x00, pool.At(records[index].Text));
                slot.Name(0x04, records[index].Name);
            }
            else
            {
                slot.Name(0x00, records[index].Name);
                slot.Pointer(0x24, pool.At(records[index].Text));
            }
        }

        var header = new Slot(block, 0, HeaderBytes, pairs);
        header.U16(0, (ushort)records.Length);
        header.Bytes(2, UnwrittenPair);
        header.Pointer(4, records.Length > 0 ? HeaderBytes : null);
        return new TableFixture(typeWord, block, pairs, recordOffsets, pool.Offsets);
    }

    /// <summary><paramref name="count" /> records named R000, R001, ... whose strings are all the one empty string.</summary>
    public static FixtureNamedText[] Numbered(int count)
    {
        var records = new FixtureNamedText[count];
        for (var index = 0; index < count; index++)
        {
            records[index] = new FixtureNamedText(N("R" + index.ToString("D3", CultureInfo.InvariantCulture)), string.Empty);
        }

        return records;
    }

    private static StringPool Pool(IEnumerable<string?> texts, int start, bool reverse)
    {
        var distinct = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var text in texts)
        {
            if (text is not null && seen.Add(text))
            {
                distinct.Add(text);
            }
        }

        if (reverse)
        {
            distinct.Reverse();
        }

        var offsets = new Dictionary<string, int>(StringComparer.Ordinal);
        var cursor = start;
        foreach (var text in distinct)
        {
            offsets.Add(text, cursor);
            cursor += Encoding.Latin1.GetByteCount(text) + 1;
        }

        return new StringPool(offsets, cursor);
    }

    /// <summary>A hashed name: its text, the stored hash (the fold of the text unless given) and the 32 buffer bytes (the text cut at 32, then zeros, unless given).</summary>
    internal sealed record FixtureName(string Text, uint? Hash = null, byte[]? Buffer = null)
    {
        /// <summary>The u32 written before the buffer.</summary>
        public uint StoredHash => Hash ?? Fold31(Text);
    }

    /// <summary>An item record's stored values (LAYOUT.md 3.2; the element is not written in a 176-byte record).</summary>
    internal sealed record FixtureItem(
        FixtureName Name,
        FixtureName Class,
        FixtureName Category,
        string? Asset,
        FixtureName Icon,
        FixtureName Element,
        ushort N1,
        ushort N2,
        ushort N3,
        ushort N4,
        ushort N5,
        string? Rule1,
        string? Rule2,
        string? Rule3,
        uint Tail = 0,
        byte[]? Fill = null);

    /// <summary>A rule or icon record: its hashed name and its one string (null for a null pointer).</summary>
    internal sealed record FixtureNamedText(FixtureName Name, string? Text);

    /// <summary>One item record table, this file's own: size and the offsets of the element, numbers, fill, rule1 and tail.</summary>
    private sealed record ItemTable(int Size, int? Element, int Numbers, int Fill, int Rule1, int Tail);

    /// <summary>The pool's strings and where each starts, and the block's end.</summary>
    private sealed record StringPool(Dictionary<string, int> Offsets, int End)
    {
        public int? At(string? text)
        {
            return text is null ? null : Offsets[text];
        }

        public void WriteTo(byte[] block)
        {
            foreach (var (text, offset) in Offsets)
            {
                Encoding.Latin1.GetBytes(text).CopyTo(block, offset);
            }
        }
    }

    /// <summary>Writes the fields of one record; a field past the record's size is dropped (with its pair).</summary>
    private sealed class Slot
    {
        private readonly byte[] _block;
        private readonly int _start;
        private readonly int _size;
        private readonly List<(uint Field, uint Target)> _pairs;

        public Slot(byte[] block, int start, int size, List<(uint Field, uint Target)> pairs)
        {
            _block = block;
            _start = start;
            _size = size;
            _pairs = pairs;
        }

        public void U16(int field, ushort value)
        {
            if (field + 2 <= _size)
            {
                BinaryPrimitives.WriteUInt16LittleEndian(_block.AsSpan(_start + field), value);
            }
        }

        public void U32(int field, uint value)
        {
            if (field + 4 <= _size)
            {
                BinaryPrimitives.WriteUInt32LittleEndian(_block.AsSpan(_start + field), value);
            }
        }

        public void Bytes(int field, byte[] value)
        {
            var fits = Math.Min(value.Length, _size - field);
            if (fits > 0)
            {
                value.AsSpan(0, fits).CopyTo(_block.AsSpan(_start + field));
            }
        }

        public void Pointer(int field, int? target)
        {
            if (field + 4 > _size)
            {
                return;
            }

            if (target is { } set)
            {
                U32(field, AddressBase + (uint)set);
                _pairs.Add(((uint)(_start + field), (uint)set));
            }
            else
            {
                U32(field, 0);
                _pairs.Add(((uint)(_start + field), NullTarget));
            }
        }

        public void Name(int field, FixtureName name)
        {
            U32(field, name.StoredHash);
            var buffer = new byte[NameBytes];
            if (name.Buffer is { } given)
            {
                given.AsSpan(0, Math.Min(given.Length, NameBytes)).CopyTo(buffer);
            }
            else
            {
                var text = Encoding.Latin1.GetBytes(name.Text);
                text.AsSpan(0, Math.Min(text.Length, NameBytes)).CopyTo(buffer);
            }

            Bytes(field + 4, buffer);
        }
    }

    /// <summary>A written table block, its pairs and where each record and string sits.</summary>
    internal sealed class TableFixture
    {
        public TableFixture(uint typeWord, byte[] block, List<(uint Field, uint Target)> pairs, List<int> recordOffsets,
            Dictionary<string, int> stringOffsets)
        {
            TypeWord = typeWord;
            Block = block;
            Pairs = pairs;
            RecordOffsets = recordOffsets;
            StringOffsets = stringOffsets;
        }

        /// <summary>The type word <see cref="Payload" /> writes unless given another.</summary>
        public uint TypeWord { get; }

        /// <summary>The block bytes (tests may change them before <see cref="Payload" />).</summary>
        public byte[] Block { get; }

        /// <summary>The pairs, in the order written (rising fields, the type header's last).</summary>
        public List<(uint Field, uint Target)> Pairs { get; }

        /// <summary>The block offset of each record, array order.</summary>
        public List<int> RecordOffsets { get; }

        /// <summary>The block offset of each pool string.</summary>
        public Dictionary<string, int> StringOffsets { get; }

        /// <summary>The payload: the container around the block and the pairs, with <see cref="TypeWord" /> or the given type word.</summary>
        public byte[] Payload(uint? typeWord = null)
        {
            return OblivionPspBlockFixtures.Container(typeWord ?? TypeWord, Block, Pairs);
        }

        /// <summary>Points the pair of a field at another target and stores a matching address word.</summary>
        public void SetPairTarget(int field, uint target)
        {
            var index = Pairs.FindIndex(pair => pair.Field == (uint)field);
            if (index < 0)
            {
                throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"No pair names field 0x{field:X}."),
                    nameof(field));
            }

            Pairs[index] = ((uint)field, target);
            BinaryPrimitives.WriteUInt32LittleEndian(Block.AsSpan(field), target == NullTarget ? 0u : AddressBase + target);
        }

        /// <summary>Removes the pair of a field (it must exist).</summary>
        public void RemovePair(int field)
        {
            if (Pairs.RemoveAll(pair => pair.Field == (uint)field) == 0)
            {
                throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"No pair names field 0x{field:X}."),
                    nameof(field));
            }
        }

        /// <summary>Adds a pair, leaving the block's bytes at the field as they are.</summary>
        public void AddPair(int field, uint target)
        {
            Pairs.Add(((uint)field, target));
        }

        /// <summary>Overwrites the stored word at a field, leaving its pair as it is.</summary>
        public void SetStoredWord(int field, uint value)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(Block.AsSpan(field), value);
        }
    }
}
