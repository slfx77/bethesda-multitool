using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using System.Text;

namespace BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     A level's placement list (DDF class-8 slot 1, type 6; docs/formats/bos-level-worlds.md section 14), read as
///     stored and resolved against the level's own <c>.DDF</c>.
///     <para>
///         Layout (spec 14.1 [C 0x001517B8, 0x00150E40, 0x00150D68]): s16 entry count E, u16 flags (bit 1 set by the
///         engine after its fix-up, zero on disk), u32 string-pool offset; from <c>+0x08</c> E entries of s32 name offset
///         into the pool (negative = none), s16 entry size, s16 angle, f32 x, y, z, then s32 property offsets ended by a
///         zero dword. Offsets are relative to the pool; the properties are NUL-terminated <c>key=value</c> strings.
///     </para>
///     <para>
///         ⚑ Enforced, each holding on all 54 PS2 levels (S4 package, scripts/census_placements.py, 2026-10-11): the entry
///         size is 20 + 4 x (properties + 1); the walk ends exactly at the pool; every name and property offset lands on a
///         string start of the pool; the pool ends with a NUL as the section's last byte. The flags are 0 on all 54, kept raw.
///         33,645 entries, 106,857 properties (659 a bare <c>}</c>, which the spec counts as 670; 11 without <c>=</c>);
///         the largest list is 70,875 bytes (BRDG_2).
///     </para>
///     <para>
///         Names (spec 14.3 [C 0x00150FF0, 0x0012FD20]): handled before the class dispatch are <c>Player1</c>,
///         <c>waypoint</c>, <c>routepoint</c>, <c>Trigger</c> and <c>poketrigger</c> (<see cref="BosPlacementKind.Special" />)
///         and the three light names (<see cref="BosPlacementKind.Light" />), compared ordinally (the ordinal comparison
///         reproduces the spec's census: 20,443 entries over the 54 PS2 levels, 20,281 positions and 162 light names);
///         <c>landmine</c> is NOT special.
///         Every other name is widened to UTF-16, name-hashed (<see cref="BosNameHash" />) and looked up among the level
///         <c>.DDF</c>'s records: 12,874 retail entries resolve (classes 1: 7,231, 0: 2,568, 6: 2,096, 3: 612, 13: 197,
///         2: 149, 11: 7, 5: 6, 10: 6, 12: 2) and 328 do not, which the engine ignores.
///     </para>
/// </summary>
internal sealed class BosPlacementList
{
    /// <summary>Bytes before the first entry.</summary>
    public const int HeaderLength = 8;

    /// <summary>Bytes of an entry before its property offsets.</summary>
    public const int EntryFixedLength = 20;

    /// <summary>Bytes per name or property offset.</summary>
    public const int OffsetLength = 4;

    private static readonly string[] SpecialNameTable = ["Player1", "waypoint", "routepoint", "Trigger", "poketrigger"];

    private static readonly string[] LightNameTable =
        ["charAmbient_Light", "charDirectional_Light", "charDirectional_LightD"];

    private BosPlacementList(ushort flags, int poolOffset, IReadOnlyList<BosPlacement> entries, int propertyCount)
    {
        Flags = flags;
        PoolOffset = poolOffset;
        Entries = entries;
        PropertyCount = propertyCount;
    }

    /// <summary>The special names placed at their position (spec 14.3), compared ordinally.</summary>
    public static IReadOnlyList<string> SpecialNames => SpecialNameTable;

    /// <summary>The three light names, whose x, y, z are a color or a direction (spec 14.3).</summary>
    public static IReadOnlyList<string> LightNames => LightNameTable;

    /// <summary>The u16 flags at <c>+2</c>, raw (zero on disk; bit 1 is the engine's fix-up mark).</summary>
    public ushort Flags { get; }

    /// <summary>The string pool's offset in the section.</summary>
    public int PoolOffset { get; }

    /// <summary>The entries, in stored order.</summary>
    public IReadOnlyList<BosPlacement> Entries { get; }

    /// <summary>Properties over every entry.</summary>
    public int PropertyCount { get; }

    /// <summary>Parses a placement list, throwing <see cref="InvalidDataException" /> when it does not fit.</summary>
    public static BosPlacementList Parse(ReadOnlySpan<byte> section, BosDataFile levelFile, string name)
    {
        if (!TryParse(section, levelFile, name, out var list, out var error))
        {
            throw new InvalidDataException(error);
        }

        return list;
    }

    /// <summary>
    ///     Parses a placement list and resolves its names against <paramref name="levelFile" /> (the level's own
    ///     <c>.DDF</c>), reporting why rather than throwing. Every offset is checked against the section.
    /// </summary>
    public static bool TryParse(ReadOnlySpan<byte> section, BosDataFile levelFile, string name,
        out BosPlacementList list, out string error)
    {
        ArgumentNullException.ThrowIfNull(levelFile);
        list = null!;
        var culture = CultureInfo.InvariantCulture;
        if (section.Length < HeaderLength)
        {
            error = string.Create(culture, $"{name}: {section.Length} bytes is shorter than the {HeaderLength}-byte header.");
            return false;
        }

        var count = BinaryPrimitives.ReadInt16LittleEndian(section);
        var flags = BinaryPrimitives.ReadUInt16LittleEndian(section[2..]);
        var pool = BinaryPrimitives.ReadUInt32LittleEndian(section[4..]);
        if (count < 0 || pool < HeaderLength || pool > section.Length)
        {
            error = string.Create(culture,
                $"{name}: {count} entries with the string pool at {pool} do not fit the {section.Length}-byte section.");
            return false;
        }

        var poolStart = (int)pool;
        if (poolStart < section.Length && section[^1] != 0)
        {
            error = string.Create(culture, $"{name}: the string pool does not end with a NUL at the section's end.");
            return false;
        }

        var starts = StringStarts(section[poolStart..]);
        var keys = Index(levelFile);
        var entries = new List<BosPlacement>(count);
        var at = HeaderLength;
        var properties = 0;
        for (var i = 0; i < count; i++)
        {
            if (!TryReadEntry(section, poolStart, starts, at, out var stored, out error))
            {
                error = string.Create(culture, $"{name}: entry {i} at {at}: {error}");
                return false;
            }

            entries.Add(Classify(i, at, stored, keys));
            properties += stored.Properties.Count;
            at += stored.Size;
        }

        if (at != poolStart)
        {
            error = string.Create(culture, $"{name}: the {count} entries end at {at}, not at the string pool {poolStart}.");
            return false;
        }

        list = new BosPlacementList(flags, poolStart, entries, properties);
        error = string.Empty;
        return true;
    }

    /// <summary>One entry's stored fields (see the type remarks).</summary>
    private static bool TryReadEntry(ReadOnlySpan<byte> section, int poolStart, HashSet<int> starts, int at,
        out StoredEntry entry, out string error)
    {
        entry = null!;
        var culture = CultureInfo.InvariantCulture;
        if (at + (long)EntryFixedLength + OffsetLength > poolStart)
        {
            error = "the entry runs into the string pool";
            return false;
        }

        var nameOffset = BinaryPrimitives.ReadInt32LittleEndian(section[at..]);
        var size = BinaryPrimitives.ReadInt16LittleEndian(section[(at + 4)..]);
        var properties = new List<string>();
        var cursor = at + EntryFixedLength;
        while (true)
        {
            if (cursor + OffsetLength > poolStart)
            {
                error = "the property list runs into the string pool";
                return false;
            }

            var offset = BinaryPrimitives.ReadInt32LittleEndian(section[cursor..]);
            cursor += OffsetLength;
            if (offset == 0)
            {
                break;
            }

            if (!TryString(section, poolStart, starts, offset, out var property))
            {
                error = string.Create(culture, $"property offset {offset} lands on no string of the pool");
                return false;
            }

            properties.Add(property);
        }

        if (size != cursor - at)
        {
            error = string.Create(culture,
                $"the stored size {size} is not 20 + 4 x ({properties.Count} properties + 1) = {cursor - at}");
            return false;
        }

        string? text = null;
        if (nameOffset >= 0 && !TryString(section, poolStart, starts, nameOffset, out text))
        {
            error = string.Create(culture, $"name offset {nameOffset} lands on no string of the pool");
            return false;
        }

        var position = new Vector3(BinaryPrimitives.ReadSingleLittleEndian(section[(at + 8)..]),
            BinaryPrimitives.ReadSingleLittleEndian(section[(at + 12)..]),
            BinaryPrimitives.ReadSingleLittleEndian(section[(at + 16)..]));
        entry = new StoredEntry(nameOffset, text, size, BinaryPrimitives.ReadInt16LittleEndian(section[(at + 6)..]),
            position, properties);
        error = string.Empty;
        return true;
    }

    /// <summary>Resolves one entry's name (see the type remarks).</summary>
    private static BosPlacement Classify(int index, int offset, StoredEntry stored,
        Dictionary<uint, List<BosDataRecord>> keys)
    {
        var kind = BosPlacementKind.Unnamed;
        BosDataRecord? record = null;
        var homes = 0;
        if (stored.Name is { } text)
        {
            if (LightNameTable.Contains(text, StringComparer.Ordinal))
            {
                kind = BosPlacementKind.Light;
            }
            else if (SpecialNameTable.Contains(text, StringComparer.Ordinal))
            {
                kind = BosPlacementKind.Special;
            }
            else if (keys.TryGetValue(BosNameHash.Compute(text), out var found))
            {
                kind = BosPlacementKind.Record;
                record = found[0];
                homes = found.Count;
            }
            else
            {
                kind = BosPlacementKind.Unresolved;
            }
        }

        return new BosPlacement
        {
            Index = index,
            Offset = offset,
            NameOffset = stored.NameOffset,
            Name = stored.Name,
            EntrySize = stored.Size,
            Angle = stored.Angle,
            X = stored.Position.X,
            Y = stored.Position.Y,
            Z = stored.Position.Z,
            Properties = stored.Properties,
            Kind = kind,
            Record = record,
            RecordHomes = homes
        };
    }

    /// <summary>The level file's records by key, each list in directory order.</summary>
    private static Dictionary<uint, List<BosDataRecord>> Index(BosDataFile levelFile)
    {
        var keys = new Dictionary<uint, List<BosDataRecord>>();
        foreach (var record in levelFile.Records)
        {
            if (!keys.TryGetValue(record.Hash, out var list))
            {
                list = [];
                keys.Add(record.Hash, list);
            }

            list.Add(record);
        }

        return keys;
    }

    /// <summary>The pool-relative start of every NUL-terminated string of the pool.</summary>
    private static HashSet<int> StringStarts(ReadOnlySpan<byte> pool)
    {
        var starts = new HashSet<int>();
        var start = 0;
        for (var i = 0; i < pool.Length; i++)
        {
            if (pool[i] != 0)
            {
                continue;
            }

            starts.Add(start);
            start = i + 1;
        }

        return starts;
    }

    /// <summary>The string a pool-relative offset names, when the offset is a string start.</summary>
    private static bool TryString(ReadOnlySpan<byte> section, int poolStart, HashSet<int> starts, int offset,
        out string text)
    {
        text = string.Empty;
        if (offset < 0 || !starts.Contains(offset))
        {
            return false;
        }

        var bytes = section[(poolStart + offset)..];
        text = Encoding.Latin1.GetString(bytes[..bytes.IndexOf((byte)0)]);
        return true;
    }

    /// <summary>One entry's stored fields before its name is resolved.</summary>
    /// <param name="NameOffset">The s32 name offset.</param>
    /// <param name="Name">The name, or null for a negative offset.</param>
    /// <param name="Size">The s16 entry size.</param>
    /// <param name="Angle">The s16 angle, raw.</param>
    /// <param name="Position">x, y, z in world units.</param>
    /// <param name="Properties">The property strings.</param>
    private sealed record StoredEntry(
        int NameOffset,
        string? Name,
        short Size,
        short Angle,
        Vector3 Position,
        IReadOnlyList<string> Properties);
}
