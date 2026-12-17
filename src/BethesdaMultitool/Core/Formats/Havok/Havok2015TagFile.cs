// SPDX-License-Identifier: 0BSD
using System.Buffers.Binary;
using System.Text;

namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>
///     The objects of a Havok 2015.1 tag file, as Fallout 76 keeps its animations and rigs ("TAG0", SDK version
///     20150100). Each section starts with a big-endian word, its two top bits flags and the rest its size with the
///     header, then four letters; TAG0 holds SDKV, DATA, TYPE and INDX, and TYPE and INDX hold the rest. DATA keeps the
///     objects in their native 64-bit layout; a pointer, string or array field there holds the index of an item of
///     INDX/ITEM, and INDX/PTCH lists every such field. TYPE names the types (TNAM, from the strings of TSTR) and pins
///     each declaration by a hash (THSH). Counts and indices in TYPE are packed in one to nine bytes, the leading bits
///     of the first giving the length, the rest big-endian; sections are padded to four bytes with zeros.
/// </summary>
internal sealed class Havok2015TagFile
{
    private const uint ObjectItem = 0x10;

    private Havok2015TagFile(int dataStart, int dataLength, Dictionary<int, (int Offset, int Count)> fields,
        List<(int Offset, string ClassName, uint Hash)> objects)
    {
        DataStart = dataStart;
        DataLength = dataLength;
        Fields = fields;
        Objects = objects;
    }

    /// <summary>Where DATA's payload starts in the file.</summary>
    internal int DataStart { get; }

    /// <summary>The length of DATA's payload.</summary>
    internal int DataLength { get; }

    /// <summary>Every pointer, string or array field that holds an item, by its offset in DATA: the item's place and count.</summary>
    internal IReadOnlyDictionary<int, (int Offset, int Count)> Fields { get; }

    /// <summary>Every object in item order, the first being the root: its offset in DATA, class and declaration hash.</summary>
    internal IReadOnlyList<(int Offset, string ClassName, uint Hash)> Objects { get; }

    /// <summary>Whether bytes begin like a tag file.</summary>
    internal static bool Recognizes(ReadOnlySpan<byte> bytes) => bytes.Length >= 8 && bytes[4..8].SequenceEqual("TAG0"u8);

    /// <summary>Reads the sections, types, items and fields of a 2015.1 tag file.</summary>
    /// <param name="bytes">The whole file.</param>
    /// <param name="cancellationToken">Checked while walking tables.</param>
    /// <exception cref="InvalidDataException">A section, table or index is malformed.</exception>
    /// <exception cref="NotSupportedException">The file is another SDK version.</exception>
    internal static Havok2015TagFile Read(ReadOnlySpan<byte> bytes, CancellationToken cancellationToken = default)
    {
        var (rootTag, rootStart, rootEnd, rootLeaf) = Header(bytes, 0, bytes.Length);
        if (rootTag != "TAG0" || rootLeaf || rootEnd != bytes.Length)
        {
            throw new InvalidDataException("A Havok tag file starts with a TAG0 section that spans it.");
        }
        var sections = new Dictionary<string, (int Start, int End)>(StringComparer.Ordinal);
        Walk(bytes, rootStart, rootEnd, sections, true);
        var version = Section(sections, "SDKV");
        if (!bytes[version.Start..version.End].SequenceEqual("20150100"u8))
        {
            throw new NotSupportedException("Only Havok 2015.1 tag files (SDK version 20150100) are supported.");
        }
        var data = Section(sections, "DATA");
        var strings = Strings(bytes, Section(sections, "TSTR"));
        var names = TypeNames(bytes, Section(sections, "TNAM"), strings, cancellationToken);
        var hashes = Hashes(bytes, Section(sections, "THSH"), names.Length, cancellationToken);
        var items = Items(bytes, Section(sections, "ITEM"), names.Length, data.End - data.Start);
        var fields = PatchedFields(bytes, Section(sections, "PTCH"), data, items, names, cancellationToken);
        var objects = new List<(int Offset, string ClassName, uint Hash)>();
        foreach (var (type, flags, offset, _) in items)
        {
            if ((flags & ObjectItem) != 0)
            {
                objects.Add((offset, names[type], hashes.GetValueOrDefault(type)));
            }
        }
        return new Havok2015TagFile(data.Start, data.End - data.Start, fields, objects);
    }

    private static (string Tag, int Start, int End, bool Leaf) Header(ReadOnlySpan<byte> bytes, int at, int limit)
    {
        if (limit - at < 8)
        {
            throw new InvalidDataException("A Havok tag section header is cut off.");
        }
        var word = BinaryPrimitives.ReadUInt32BigEndian(bytes[at..]);
        var size = (int)(word & 0x3fffffff);
        if (size < 8 || size > limit - at)
        {
            throw new InvalidDataException("A Havok tag section overruns its parent.");
        }
        return (Encoding.ASCII.GetString(bytes.Slice(at + 4, 4)), at + 8, at + size, (word >> 30) != 0);
    }

    private static void Walk(ReadOnlySpan<byte> bytes, int start, int end, Dictionary<string, (int Start, int End)> sections,
        bool top)
    {
        for (var at = start; at < end;)
        {
            var (tag, payload, next, leaf) = Header(bytes, at, end);
            if (!sections.TryAdd(tag, (payload, next)))
            {
                throw new InvalidDataException($"The Havok tag section {tag} appears twice.");
            }
            if (top && !leaf && tag is "TYPE" or "INDX")
            {
                Walk(bytes, payload, next, sections, false);
            }
            at = next;
        }
    }

    private static (int Start, int End) Section(Dictionary<string, (int Start, int End)> sections, string tag) =>
        sections.TryGetValue(tag, out var range) ? range : throw new InvalidDataException($"The Havok tag file has no {tag} section.");

    private static string[] Strings(ReadOnlySpan<byte> bytes, (int Start, int End) range)
    {
        var text = bytes[range.Start..range.End];
        var end = text.LastIndexOf((byte)0);
        if (end < 0 || text[(end + 1)..].ContainsAnyExcept((byte)0))
        {
            throw new InvalidDataException("The Havok tag strings are not terminated.");
        }
        return Encoding.UTF8.GetString(text[..end]).Split('\0');
    }

    private static string[] TypeNames(ReadOnlySpan<byte> bytes, (int Start, int End) range, string[] strings,
        CancellationToken cancellationToken)
    {
        var at = range.Start;
        var count = Count(Packed(bytes, ref at, range.End), 1 << 20, "type");
        var names = new string[count];
        names[0] = "";
        for (var type = 1; type < count; type++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            names[type] = String(strings, Packed(bytes, ref at, range.End));
            var templates = Count(Packed(bytes, ref at, range.End), 64, "template");
            for (var template = 0; template < templates; template++)
            {
                String(strings, Packed(bytes, ref at, range.End));
                Packed(bytes, ref at, range.End);
            }
        }
        RequirePadding(bytes, at, range.End);
        return names;
    }

    private static Dictionary<int, uint> Hashes(ReadOnlySpan<byte> bytes, (int Start, int End) range, int types,
        CancellationToken cancellationToken)
    {
        var at = range.Start;
        var count = Count(Packed(bytes, ref at, range.End), types, "hash");
        var hashes = new Dictionary<int, uint>(count);
        for (var index = 0; index < count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var type = Count(Packed(bytes, ref at, range.End), types - 1, "hashed type");
            if (range.End - at < 4)
            {
                throw new InvalidDataException("A Havok tag type hash is cut off.");
            }
            hashes[type] = BinaryPrimitives.ReadUInt32LittleEndian(bytes[at..]);
            at += 4;
        }
        RequirePadding(bytes, at, range.End);
        return hashes;
    }

    private static List<(int Type, uint Flags, int Offset, int Count)> Items(ReadOnlySpan<byte> bytes, (int Start, int End) range,
        int types, int dataLength)
    {
        if ((range.End - range.Start) % 12 != 0)
        {
            throw new InvalidDataException("The Havok tag item table is not whole.");
        }
        var items = new List<(int Type, uint Flags, int Offset, int Count)>((range.End - range.Start) / 12);
        for (var at = range.Start; at < range.End; at += 12)
        {
            var kind = BinaryPrimitives.ReadUInt32LittleEndian(bytes[at..]);
            var offset = BinaryPrimitives.ReadUInt32LittleEndian(bytes[(at + 4)..]);
            var count = BinaryPrimitives.ReadUInt32LittleEndian(bytes[(at + 8)..]);
            var type = (int)(kind & 0xffffff);
            if (type >= types || offset > (uint)dataLength || count > int.MaxValue)
            {
                throw new InvalidDataException("A Havok tag item names an unknown type or lies outside the data.");
            }
            items.Add((type, kind >> 24, (int)offset, (int)count));
        }
        return items;
    }

    private static Dictionary<int, (int Offset, int Count)> PatchedFields(ReadOnlySpan<byte> bytes, (int Start, int End) range,
        (int Start, int End) data, List<(int Type, uint Flags, int Offset, int Count)> items, string[] names,
        CancellationToken cancellationToken)
    {
        var fields = new Dictionary<int, (int Offset, int Count)>();
        for (var at = range.Start; at < range.End;)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (range.End - at < 8)
            {
                throw new InvalidDataException("A Havok tag patch list is cut off.");
            }
            var type = BinaryPrimitives.ReadUInt32LittleEndian(bytes[at..]);
            var count = BinaryPrimitives.ReadUInt32LittleEndian(bytes[(at + 4)..]);
            at += 8;
            if (type >= (uint)names.Length || count > (uint)(range.End - at) / 4)
            {
                throw new InvalidDataException("A Havok tag patch list names an unknown type or overruns its section.");
            }
            // A relative array (of the physics shapes) holds its item in four bytes; it is checked and left out, as no
            // class read here has one. Every other patched field holds its item in eight.
            var relative = names[type] == "hkRelArray";
            var width = relative ? 4 : 8;
            for (var index = 0; index < count; index++, at += 4)
            {
                var field = BinaryPrimitives.ReadUInt32LittleEndian(bytes[at..]);
                if (field > (uint)(data.End - data.Start - width))
                {
                    throw new InvalidDataException("A patched Havok tag field lies outside the data.");
                }
                var place = bytes[(data.Start + (int)field)..];
                var value = relative ? BinaryPrimitives.ReadUInt32LittleEndian(place) : BinaryPrimitives.ReadUInt64LittleEndian(place);
                if (value >= (ulong)items.Count)
                {
                    throw new InvalidDataException("A patched Havok tag field names an unknown item.");
                }
                if (!relative && value != 0 && !fields.TryAdd((int)field, (items[(int)value].Offset, items[(int)value].Count)))
                {
                    throw new InvalidDataException("A Havok tag field is patched twice.");
                }
            }
        }
        return fields;
    }

    /// <summary>Reads one packed number: 0xxxxxxx, 10xxxxxx +1, 110xxxxx +2, 11100xxx +3, 11101xxx +4, 11110xxx +5, 11111000 +8.</summary>
    private static ulong Packed(ReadOnlySpan<byte> bytes, ref int at, int end)
    {
        if (at >= end)
        {
            throw new InvalidDataException("A packed Havok tag number is cut off.");
        }
        var lead = bytes[at];
        var (more, bits) = lead switch
        {
            < 0x80 => (0, 0x7f),
            < 0xc0 => (1, 0x3f),
            < 0xe0 => (2, 0x1f),
            < 0xe8 => (3, 0x07),
            < 0xf0 => (4, 0x07),
            < 0xf8 => (5, 0x07),
            0xf8 => (8, 0),
            _ => throw new InvalidDataException($"A packed Havok tag number starts with the unknown byte 0x{lead:x2}.")
        };
        if (end - at <= more)
        {
            throw new InvalidDataException("A packed Havok tag number is cut off.");
        }
        var value = (ulong)(lead & bits);
        for (var index = 1; index <= more; index++)
        {
            value = (value << 8) | bytes[at + index];
        }
        at += more + 1;
        return value;
    }

    private static int Count(ulong value, int limit, string what) => value <= (ulong)limit
        ? (int)value : throw new InvalidDataException($"A Havok tag {what} count or index is too large.");

    private static string String(string[] strings, ulong index) => index < (ulong)strings.Length
        ? strings[index] : throw new InvalidDataException("A Havok tag string index is out of range.");

    private static void RequirePadding(ReadOnlySpan<byte> bytes, int at, int end)
    {
        if (end - at >= 4 || bytes[at..end].ContainsAnyExcept((byte)0))
        {
            throw new InvalidDataException("A Havok tag type table does not end where its section does.");
        }
    }
}
