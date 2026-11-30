using System.Buffers.Binary;
using System.Text;

namespace BethesdaMultitool.Tests.Core.Formats.VanBuren;

/// <summary>
///     Synthetic Van Buren bytes and install trees shaped after the Dec 9 2003 build as measured 2026-11-29 (VB-OPEN):
///     an <c>EEN2</c> template is <c>EEN2</c>, a zero dword, the <c>GENT</c> offset, three u16-length strings, five
///     bytes (<c>01</c> and a dword of 1), then <c>EEOV</c> (47 bytes), <c>GENT</c> (44) and one more chunk, each
///     length counted from its tag. No game data is copied.
/// </summary>
internal static class VanBurenSyntheticInstall
{
    /// <summary>The eight template groups, with the <c>resource.rht</c> type id the build gives each.</summary>
    internal static readonly (string Stem, uint TypeId)[] Groups =
    [
        ("_AMO", 3500),
        ("_ARM", 2500),
        ("_CON", 3600),
        ("_CRT", 1400),
        ("_DOR", 2600),
        ("_ITM", 1800),
        ("_USE", 2700),
        ("_WEA", 2400)
    ];

    /// <summary>
    ///     One template. <paramref name="stringChunkOffsetDelta" /> moves the dword at +8 off the <c>GENT</c> offset,
    ///     <paramref name="lengthCountsBodyOnly" /> stores each chunk length without its 12-byte header, and
    ///     <paramref name="trailingBytes" /> appends zero bytes after the last chunk, <paramref name="firstChunk" />
    ///     replaces the leading <c>EEOV</c> and <paramref name="stringChunkBodyLength" /> sizes the <c>GENT</c> body
    ///     (32 on every retail record): the near misses. A <paramref name="lastChunk" /> of <c>GENT</c> gives two.
    /// </summary>
    internal static byte[] Template(
        string model,
        string texture,
        string secondTexture,
        uint[] stringIds,
        string lastChunk = "GITM",
        int stringChunkOffsetDelta = 0,
        bool lengthCountsBodyOnly = false,
        int trailingBytes = 0,
        string firstChunk = "EEOV",
        int stringChunkBodyLength = 32)
    {
        var bytes = new List<byte>();
        bytes.AddRange("EEN2"u8.ToArray());
        bytes.AddRange(new byte[4]);
        var offsetAt = bytes.Count;
        bytes.AddRange(new byte[4]);
        foreach (var text in new[] { model, texture, secondTexture })
        {
            bytes.AddRange(BitConverter.GetBytes((ushort)text.Length));
            bytes.AddRange(Encoding.ASCII.GetBytes(text));
        }

        bytes.Add(1);
        bytes.AddRange(BitConverter.GetBytes(1u));
        AddChunk(bytes, firstChunk, 2, new byte[35], lengthCountsBodyOnly);

        var stringChunkAt = bytes.Count;
        var body = new byte[Math.Max(stringChunkBodyLength, 32)];
        for (var i = 0; i < stringIds.Length; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(4 * i), stringIds[i]);
        }

        BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(24), 1);
        BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(28), 1);
        AddChunk(bytes, "GENT", 1, body, lengthCountsBodyOnly);
        AddChunk(bytes, lastChunk, 1, new byte[80], lengthCountsBodyOnly);
        bytes.AddRange(new byte[trailingBytes]);

        var record = bytes.ToArray();
        var declared = (uint)(stringChunkAt + stringChunkOffsetDelta);
        BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(offsetAt), declared);
        return record;
    }

    /// <summary>A string table: the 3, 1, count header, 16-byte directory records, the strings back to back.</summary>
    internal static byte[] StringTable(IReadOnlyList<string> strings)
    {
        var directory = 12 + strings.Count * 16;
        var b = new byte[directory + strings.Sum(s => s.Length)];
        BinaryPrimitives.WriteUInt32LittleEndian(b, 3);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(4), 1);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(8), (uint)strings.Count);
        var cursor = directory;
        for (var i = 0; i < strings.Count; i++)
        {
            var at = 12 + i * 16;
            BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(at), (uint)cursor);
            BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(at + 4), (uint)strings[i].Length);
            BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(at + 8), (uint)b.Length);
            Encoding.ASCII.GetBytes(strings[i]).CopyTo(b.AsSpan(cursor));
            cursor += strings[i].Length;
        }

        return b;
    }

    /// <summary>A <c>.grp</c>: the 2, 1, count header, (offset, size) pairs, the payloads tiling the rest.</summary>
    internal static byte[] Archive(IReadOnlyList<byte[]> payloads)
    {
        var directory = 12 + payloads.Count * 8;
        var b = new byte[directory + payloads.Sum(p => p.Length)];
        BinaryPrimitives.WriteUInt32LittleEndian(b, 2);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(4), 1);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(8), (uint)payloads.Count);
        var cursor = directory;
        for (var i = 0; i < payloads.Count; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(12 + i * 8), (uint)cursor);
            BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(16 + i * 8), (uint)payloads[i].Length);
            payloads[i].CopyTo(b.AsSpan(cursor));
            cursor += payloads[i].Length;
        }

        return b;
    }

    /// <summary>
    ///     A <c>resource.rht</c>: the 1, 1, count, group-table and name-table header, 20-byte records keyed by the
    ///     offset of the group's name, then the two NUL-separated tables.
    /// </summary>
    internal static byte[] ResourceIndex(IReadOnlyList<(string Group, uint Index, uint Type, string Name)> records)
    {
        var groupTable = new List<byte>();
        var groupOffsets = new Dictionary<string, uint>(StringComparer.Ordinal);
        var nameTable = new List<byte>();
        var nameOffsets = new Dictionary<string, uint>(StringComparer.Ordinal);
        foreach (var record in records)
        {
            if (!groupOffsets.ContainsKey(record.Group))
            {
                groupOffsets[record.Group] = (uint)groupTable.Count;
                groupTable.AddRange(Encoding.ASCII.GetBytes(record.Group));
                groupTable.Add(0);
            }

            if (!nameOffsets.ContainsKey(record.Name))
            {
                nameOffsets[record.Name] = (uint)nameTable.Count;
                nameTable.AddRange(Encoding.ASCII.GetBytes(record.Name));
                nameTable.Add(0);
            }
        }

        var recordArea = 20 + records.Count * 20;
        var b = new byte[recordArea + groupTable.Count + nameTable.Count];
        BinaryPrimitives.WriteUInt32LittleEndian(b, 1);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(4), 1);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(8), (uint)records.Count);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(12), (uint)recordArea);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(16), (uint)(recordArea + groupTable.Count));
        for (var i = 0; i < records.Count; i++)
        {
            var at = 20 + i * 20;
            BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(at), 1);
            BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(at + 4), records[i].Index);
            BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(at + 8), records[i].Type);
            BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(at + 12), nameOffsets[records[i].Name]);
            BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(at + 16), groupOffsets[records[i].Group]);
        }

        groupTable.CopyTo(b, recordArea);
        nameTable.CopyTo(b, recordArea + groupTable.Count);
        return b;
    }

    /// <summary>
    ///     Writes an install under <paramref name="root" />: <c>English.stf</c>, every one of the eight group archives
    ///     (an empty one for a group with no entry, as the build's empty <c>.grp</c> files are 12 bytes), an empty
    ///     <c>data\Maps.grp</c>, <c>resource.rht</c> naming each entry that has a name, and an <c>F3.exe</c> that is
    ///     only its MZ magic.
    /// </summary>
    /// <param name="root">The install root, created if absent.</param>
    /// <param name="strings">The string table's strings, id 1 first.</param>
    /// <param name="entries">The templates: their group, the index's name (null for none) and the bytes.</param>
    /// <returns><paramref name="root" />.</returns>
    internal static string Write(
        string root,
        IReadOnlyList<string> strings,
        IReadOnlyList<(string Group, string? Name, byte[] Payload)> entries)
    {
        var data = Directory.CreateDirectory(Path.Combine(root, "data")).FullName;
        File.WriteAllBytes(Path.Combine(root, "English.stf"), StringTable(strings));
        File.WriteAllBytes(Path.Combine(data, "Maps.grp"), Archive([]));

        var named = new List<(string Group, uint Index, uint Type, string Name)>();
        foreach (var (stem, typeId) in Groups)
        {
            var members = entries.Where(e => string.Equals(e.Group, stem, StringComparison.Ordinal)).ToList();
            File.WriteAllBytes(Path.Combine(data, stem + ".grp"), Archive(members.Select(m => m.Payload).ToList()));
            for (var i = 0; i < members.Count; i++)
            {
                if (members[i].Name is { } name)
                {
                    named.Add((stem, (uint)i, typeId, name));
                }
            }
        }

        File.WriteAllBytes(Path.Combine(root, "resource.rht"), ResourceIndex(named));
        var program = new byte[64];
        program[0] = (byte)'M';
        program[1] = (byte)'Z';
        File.WriteAllBytes(Path.Combine(root, "F3.exe"), program);
        return root;
    }

    private static void AddChunk(List<byte> bytes, string tag, uint version, byte[] body, bool lengthCountsBodyOnly)
    {
        bytes.AddRange(Encoding.ASCII.GetBytes(tag));
        bytes.AddRange(BitConverter.GetBytes(version));
        bytes.AddRange(BitConverter.GetBytes((uint)(body.Length + (lengthCountsBodyOnly ? 0 : 12))));
        bytes.AddRange(body);
    }
}
