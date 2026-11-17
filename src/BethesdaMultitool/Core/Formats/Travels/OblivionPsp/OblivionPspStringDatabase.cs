using System.Buffers.Binary;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>The order of a string database's key table.</summary>
internal enum OblivionPspKeyOrder
{
    /// <summary>Every key is greater than the one before it (the five later builds).</summary>
    Ascending,

    /// <summary>Some key is smaller than the one before it: the table is in stored order (the June 2006 build).</summary>
    Stored
}

/// <summary>
///     One Oblivion PSP string database: a pack member named <c>*.sdb</c> (the five builds from 2006-11-21, six per
///     build, one per language) or <c>String.db</c> (the June 2006 build). Everything is little-endian:
///     <code>
///     u32 version     2 in every retail member
///     u32 N           the number of keys
///     N x (u32 key, u32 offset)
///     text heap       to the member's end: UTF-16LE strings, each ended by one 0x0000 unit
///     </code>
///     A text offset counts UTF-16 UNITS from the heap's start, never bytes. Measured on the 30 later members and the June
///     member: as units every offset lands on a string's first unit, as bytes only a few do; the heap is tiled exactly by
///     the strings the keys name, and several keys may name one offset. Nobody read the game's program: the layout is
///     the data's.
/// </summary>
/// <remarks>
///     <para>
///         The reader is strict: two refusals of size (over <see cref="MaximumMemberBytes" />; under the 8-byte header)
///         and eight of structure (a version other than 2, a count that does not fit or exceeds
///         <see cref="MaximumKeys" />, an odd heap, a key twice, an unterminated last string, an offset past the heap or
///         inside a string) refuse the WHOLE member with <see cref="InvalidDataException" />: each is the sign of a wrong
///         reading, and the tiling is all or nothing.
///     </para>
///     <para>
///         Reported and read: the key order (<see cref="KeyOrder" />, <see cref="KeyDescents" />), keys above 0x7FFFFFFF
///         (<see cref="KeysAboveMask" />: the later builds' rule never gives one, so such a key can have no name),
///         unreferenced heap strings, control units, lone surrogates, 0x0D and 0x0A units. The unit counters run over
///         the heap's strings, each unit once. Texts are built from the units themselves, never through an
///         <see cref="Encoding" />, and one string is built per heap string. Cost: O(units + keys x log strings).
///     </para>
/// </remarks>
internal sealed class OblivionPspStringDatabase
{
    /// <summary>The only version known: every retail member's.</summary>
    public const uint Version = 2;

    /// <summary>The header: version and count.</summary>
    public const int HeaderLength = 8;

    /// <summary>One key pair: key and text offset.</summary>
    public const int PairLength = 8;

    /// <summary>The reader's size bound. Measured: the largest retail member is 169,096 bytes (2007-4-27).</summary>
    public const int MaximumMemberBytes = 4 * 1024 * 1024;

    /// <summary>The reader's key bound. Measured: the largest retail member holds 1,894 keys (2007-4-27).</summary>
    public const int MaximumKeys = 65_536;

    private const uint KeyMask = 0x7FFFFFFF;

    private readonly OblivionPspStringEntry[] _entries;
    private readonly Dictionary<uint, int> _indexByKey;

    private OblivionPspStringDatabase(string name, OblivionPspKeyRule rule, OblivionPspStringEntry[] entries,
        Dictionary<uint, int> indexByKey, Counts counts)
    {
        Name = name;
        Rule = rule;
        _entries = entries;
        _indexByKey = indexByKey;
        KeyDescents = counts.KeyDescents;
        KeyOrder = counts.KeyDescents == 0 ? OblivionPspKeyOrder.Ascending : OblivionPspKeyOrder.Stored;
        KeysAboveMask = counts.KeysAboveMask;
        HeapUnits = counts.HeapUnits;
        HeapStrings = counts.HeapStrings;
        UnreferencedStrings = counts.UnreferencedStrings;
        ControlUnits = counts.ControlUnits;
        LoneSurrogates = counts.LoneSurrogates;
        CarriageReturns = counts.CarriageReturns;
        LineFeeds = counts.LineFeeds;
    }

    /// <summary>The member's name, as the refusals name it.</summary>
    public string Name { get; }

    /// <summary>The key rule, taken from the member's name.</summary>
    public OblivionPspKeyRule Rule { get; }

    /// <summary>The keys in table order.</summary>
    public IReadOnlyList<OblivionPspStringEntry> Entries => _entries;

    /// <summary>Ascending when every key is greater than the one before it, else Stored.</summary>
    public OblivionPspKeyOrder KeyOrder { get; }

    /// <summary>The steps from one key to the next in table order where the key falls.</summary>
    public int KeyDescents { get; }

    /// <summary>The keys above 0x7FFFFFFF.</summary>
    public int KeysAboveMask { get; }

    /// <summary>The heap's length in UTF-16 units.</summary>
    public int HeapUnits { get; }

    /// <summary>The strings that tile the heap.</summary>
    public int HeapStrings { get; }

    /// <summary>The heap strings no key names.</summary>
    public int UnreferencedStrings { get; }

    /// <summary>Text units below 0x20 other than 0x0D and 0x0A, over the heap's strings, each unit once.</summary>
    public int ControlUnits { get; }

    /// <summary>Text units that are a surrogate without its pair, over the heap's strings.</summary>
    public int LoneSurrogates { get; }

    /// <summary>0x0D text units over the heap's strings.</summary>
    public int CarriageReturns { get; }

    /// <summary>0x0A text units over the heap's strings.</summary>
    public int LineFeeds { get; }

    /// <summary>Parses a member whose key rule its name gives (<see cref="OblivionPspKeyHash.RuleFor" />).</summary>
    /// <param name="bytes">The member's bytes.</param>
    /// <param name="name">The member's name.</param>
    /// <returns>The database.</returns>
    /// <exception cref="ArgumentException">The name is neither a <c>.sdb</c> nor <c>String.db</c>.</exception>
    /// <exception cref="InvalidDataException">The member is refused; the message gives the reason.</exception>
    public static OblivionPspStringDatabase Parse(ReadOnlySpan<byte> bytes, string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return Parse(bytes, name, RuleOf(name));
    }

    /// <summary>Parses a member with the given key rule.</summary>
    /// <param name="bytes">The member's bytes.</param>
    /// <param name="name">The member's name.</param>
    /// <param name="rule">The key rule.</param>
    /// <returns>The database.</returns>
    /// <exception cref="InvalidDataException">The member is refused; the message gives the reason.</exception>
    public static OblivionPspStringDatabase Parse(ReadOnlySpan<byte> bytes, string name, OblivionPspKeyRule rule)
    {
        ArgumentNullException.ThrowIfNull(name);
        var length = bytes.Length;
        if (length > MaximumMemberBytes)
        {
            throw SizeRefusal(name, length);
        }

        if (length < HeaderLength)
        {
            throw Refuse(name, $"it is {length} bytes, shorter than its 8-byte header.");
        }

        var version = BinaryPrimitives.ReadUInt32LittleEndian(bytes);
        if (version != Version)
        {
            throw Refuse(name, $"its version is {version}; only version 2 is known (every retail database).");
        }

        var count = BinaryPrimitives.ReadUInt32LittleEndian(bytes[4..]);
        var needed = HeaderLength + ((long)PairLength * count);
        if (needed > length)
        {
            throw Refuse(name, $"it declares {count} keys, which need {needed} bytes; the member is {length}.");
        }

        if (count > MaximumKeys)
        {
            throw Refuse(name,
                $"it declares {count} keys; the largest retail database has 1,894 and the reader stops at 65,536.");
        }

        var heapBytes = bytes[(int)needed..];
        if (heapBytes.Length % 2 != 0)
        {
            throw Refuse(name, $"its text heap is {heapBytes.Length} bytes, an odd number: UTF-16 units cannot tile it.");
        }

        var keyCount = (int)count;
        var counts = new Counts();
        var keys = new uint[keyCount];
        var indexByKey = new Dictionary<uint, int>(keyCount);
        for (var i = 0; i < keyCount; i++)
        {
            var key = BinaryPrimitives.ReadUInt32LittleEndian(bytes[(HeaderLength + (PairLength * i))..]);
            if (!indexByKey.TryAdd(key, i))
            {
                throw Refuse(name, $"key 0x{key:X8} occurs twice (entries {indexByKey[key]} and {i}).");
            }

            if (i > 0 && key < keys[i - 1])
            {
                counts.KeyDescents++;
            }

            if (key > KeyMask)
            {
                counts.KeysAboveMask++;
            }

            keys[i] = key;
        }

        var units = heapBytes.Length / 2;
        ReadOnlySpan<char> heap;
        if (BitConverter.IsLittleEndian)
        {
            heap = MemoryMarshal.Cast<byte, char>(heapBytes);
        }
        else
        {
            heap = UnitsOf(heapBytes);
        }

        var starts = new List<int>();
        var strings = new List<string>();
        var cursor = 0;
        while (cursor < units)
        {
            var rest = heap[cursor..];
            var end = rest.IndexOf('\0');
            if (end < 0)
            {
                throw Refuse(name, $"the heap's last string, at unit {cursor}, has no ending 0x0000 unit.");
            }

            var text = rest[..end];
            CountUnits(text, counts);
            starts.Add(cursor);
            strings.Add(new string(text));
            cursor += end + 1;
        }

        var stringOfKey = new int[keyCount];
        var keysAt = new int[strings.Count];
        for (var i = 0; i < keyCount; i++)
        {
            var offset = BinaryPrimitives.ReadUInt32LittleEndian(bytes[(HeaderLength + (PairLength * i) + 4)..]);
            if (offset >= (uint)units)
            {
                throw Refuse(name, $"key 0x{keys[i]:X8} names unit {offset}; the heap holds {units} units.");
            }

            var at = (int)offset;
            var index = starts.BinarySearch(at);
            if (index < 0)
            {
                var start = starts[~index - 1];
                throw Refuse(name,
                    $"key 0x{keys[i]:X8} names unit {at}, inside the string that starts at unit {start}. Offsets count UTF-16 units, not bytes.");
            }

            stringOfKey[i] = index;
            keysAt[index]++;
        }

        var entries = new OblivionPspStringEntry[keyCount];
        for (var i = 0; i < keyCount; i++)
        {
            var index = stringOfKey[i];
            entries[i] = new OblivionPspStringEntry(keys[i], starts[index], strings[index], keysAt[index]);
        }

        counts.HeapUnits = units;
        counts.HeapStrings = strings.Count;
        foreach (var keysOfString in keysAt)
        {
            if (keysOfString == 0)
            {
                counts.UnreferencedStrings++;
            }
        }

        return new OblivionPspStringDatabase(name, rule, entries, indexByKey, counts);
    }

    /// <summary>Reads a loose member's file: the size bound is checked on the file's length before the read.</summary>
    /// <param name="path">The file: a <c>.sdb</c> or <c>String.db</c>, whose name gives the key rule.</param>
    /// <returns>The database.</returns>
    /// <exception cref="ArgumentException">The file's name is neither a <c>.sdb</c> nor <c>String.db</c>.</exception>
    /// <exception cref="InvalidDataException">The member is refused; the message gives the reason.</exception>
    public static OblivionPspStringDatabase ReadFile(string path)
    {
        return ReadFile(path, MaximumMemberBytes);
    }

    /// <summary>
    ///     <see cref="ReadFile(string)" /> with the size bound given (tests); the refusal's text is the one of
    ///     <see cref="MaximumMemberBytes" />.
    /// </summary>
    /// <param name="path">The file.</param>
    /// <param name="maximumBytes">The size bound.</param>
    /// <returns>The database.</returns>
    internal static OblivionPspStringDatabase ReadFile(string path, long maximumBytes)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var name = Path.GetFileName(path);
        var rule = RuleOf(name);
        var length = new FileInfo(path).Length;
        if (length > maximumBytes)
        {
            throw SizeRefusal(name, length);
        }

        var bytes = File.ReadAllBytes(path);
        if (bytes.LongLength > maximumBytes)
        {
            throw SizeRefusal(name, bytes.LongLength);
        }

        return Parse(bytes, name, rule);
    }

    /// <summary>The entry of <paramref name="key" />, or null. A lookup, so a table in stored order is found too.</summary>
    /// <param name="key">The key.</param>
    /// <returns>The entry, or null.</returns>
    public OblivionPspStringEntry? Find(uint key)
    {
        return _indexByKey.TryGetValue(key, out var index) ? _entries[index] : null;
    }

    /// <summary>
    ///     The text on one line: <c>\</c> as <c>\\</c>, 0x0D as <c>\r</c>, 0x0A as <c>\n</c>, any other unit below 0x20 as
    ///     <c>\uXXXX</c> (four upper-case hex digits); every other unit as stored.
    /// </summary>
    /// <param name="text">A stored text.</param>
    /// <returns>The escaped text.</returns>
    public static string Escape(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var plain = true;
        foreach (var c in text)
        {
            if (c == '\\' || c < ' ')
            {
                plain = false;
                break;
            }
        }

        if (plain)
        {
            return text;
        }

        var builder = new StringBuilder(text.Length + 8);
        foreach (var c in text)
        {
            switch (c)
            {
                case '\\':
                    builder.Append(@"\\");
                    break;
                case '\r':
                    builder.Append(@"\r");
                    break;
                case '\n':
                    builder.Append(@"\n");
                    break;
                default:
                    if (c < ' ')
                    {
                        builder.Append(@"\u").Append(((int)c).ToString("X4", CultureInfo.InvariantCulture));
                    }
                    else
                    {
                        builder.Append(c);
                    }

                    break;
            }
        }

        return builder.ToString();
    }

    /// <summary>The refusal of a member over <see cref="MaximumMemberBytes" />: one text wherever the bound is checked.</summary>
    /// <param name="name">The member's name.</param>
    /// <param name="length">Its length in bytes.</param>
    /// <returns>The exception to throw.</returns>
    internal static InvalidDataException SizeRefusal(string name, long length)
    {
        return Refuse(name,
            $"it is {length} bytes; the largest retail database is 169,096 bytes and the reader stops at 4 MiB.");
    }

    /// <summary>The words every refusal starts with, before its reason.</summary>
    /// <param name="name">The member's name.</param>
    /// <returns>The prefix.</returns>
    internal static string RefusalPrefix(string name)
    {
        return $"'{name}' is not an Oblivion PSP string database: ";
    }

    private static InvalidDataException Refuse(string name, string reason)
    {
        return new InvalidDataException(RefusalPrefix(name) + reason);
    }

    private static OblivionPspKeyRule RuleOf(string name)
    {
        return OblivionPspKeyHash.RuleFor(name) ?? throw new ArgumentException(
            $"'{name}' is neither a .sdb nor a String.db member, so its key rule is unknown.", nameof(name));
    }

    private static char[] UnitsOf(ReadOnlySpan<byte> heapBytes)
    {
        var units = new char[heapBytes.Length / 2];
        for (var i = 0; i < units.Length; i++)
        {
            units[i] = (char)BinaryPrimitives.ReadUInt16LittleEndian(heapBytes[(2 * i)..]);
        }

        return units;
    }

    private static void CountUnits(ReadOnlySpan<char> text, Counts counts)
    {
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c == '\r')
            {
                counts.CarriageReturns++;
            }
            else if (c == '\n')
            {
                counts.LineFeeds++;
            }
            else if (c < ' ')
            {
                counts.ControlUnits++;
            }
            else if (char.IsHighSurrogate(c))
            {
                if (i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
                {
                    i++;
                }
                else
                {
                    counts.LoneSurrogates++;
                }
            }
            else if (char.IsLowSurrogate(c))
            {
                counts.LoneSurrogates++;
            }
        }
    }

    /// <summary>The counters a parse gathers.</summary>
    private sealed class Counts
    {
        public int KeyDescents { get; set; }

        public int KeysAboveMask { get; set; }

        public int HeapUnits { get; set; }

        public int HeapStrings { get; set; }

        public int UnreferencedStrings { get; set; }

        public int ControlUnits { get; set; }

        public int LoneSurrogates { get; set; }

        public int CarriageReturns { get; set; }

        public int LineFeeds { get; set; }
    }
}
