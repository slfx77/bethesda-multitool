using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     An independent writer of Daggerfall MAPS.BSA dungeon records and MAPDITEM region tables for the S3 scene tests,
///     restated from the layout the scene oracle documents, sharing no code with the readers: a record is a u32 door
///     count, six bytes per door, a 112-byte location header (the root serial's low word at +31 and its high word, the
///     location id, at +33, a NUL-terminated name at +71), a
///     17-byte dungeon header (u16 block count at +10) and a fixed 32-slot table of (i8 X, i8 Z, u16 number | start
///     0x400 | family index &lt;&lt; 11); a MAPDITEM table is a u32 count, eight bytes per dungeon (u32 offset after the
///     table, the undecoded u16 written as 0x0A00 + k, u16 exterior id 100 + k) and the records.
/// </summary>
internal static class DaggerfallTestDungeonBuilder
{
    /// <summary>One used slot: grid cell, block family index, block number and the start flag.</summary>
    /// <param name="X">The grid column.</param>
    /// <param name="Z">The grid row.</param>
    /// <param name="Family">The family index into "NWLSBM".</param>
    /// <param name="Number">The block number.</param>
    /// <param name="Start">Whether the slot is the starting block.</param>
    internal sealed record Slot(sbyte X, sbyte Z, byte Family, ushort Number, bool Start = false);

    /// <summary>One dungeon record.</summary>
    /// <param name="name">The dungeon's name.</param>
    /// <param name="slots">The used slots, in table order.</param>
    /// <param name="doors">The number of six-byte door entries (filled with 0xD0 + k).</param>
    /// <param name="locationId">The header's location id (the root serial's high word, the u16 at +33).</param>
    /// <param name="serialLow">The root serial's low word, the u16 at +31 (retail: 1).</param>
    /// <returns>The record's bytes.</returns>
    public static byte[] Record(string name, IReadOnlyList<Slot> slots, int doors = 0, ushort locationId = 7,
        ushort serialLow = 0)
    {
        var header = 4 + doors * 6;
        var bytes = new byte[header + 112 + 17 + 32 * 4];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, (uint)doors);
        for (var door = 0; door < doors; door++)
        {
            bytes.AsSpan(4 + door * 6, 6).Fill((byte)(0xD0 + door));
        }

        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(header + 31), serialLow);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(header + 33), locationId);
        Encoding.ASCII.GetBytes(name, bytes.AsSpan(header + 71, name.Length));
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(header + 112 + 10), (ushort)slots.Count);
        var table = header + 112 + 17;
        for (var k = 0; k < slots.Count; k++)
        {
            var slot = slots[k];
            bytes[table + k * 4] = (byte)slot.X;
            bytes[table + k * 4 + 1] = (byte)slot.Z;
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(table + k * 4 + 2),
                (ushort)(slot.Number | (slot.Start ? 0x400 : 0) | (slot.Family << 11)));
        }

        return bytes;
    }

    /// <summary>
    ///     A MAPDITEM region table holding the records in order; entry k's undecoded word is 0x0A00 + k and its exterior
    ///     location id 100 + k, so a reader that swaps or drops either is visible.
    /// </summary>
    /// <param name="records">The records.</param>
    /// <returns>The table's bytes.</returns>
    public static byte[] Table(params byte[][] records)
    {
        var tableEnd = 4 + 8 * records.Length;
        var bytes = new byte[tableEnd + records.Sum(static record => record.Length)];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, (uint)records.Length);
        var offset = 0;
        for (var k = 0; k < records.Length; k++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4 + 8 * k), (uint)offset);
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(4 + 8 * k + 4), (ushort)(0x0A00 + k));
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(4 + 8 * k + 6), (ushort)(100 + k));
            records[k].CopyTo(bytes.AsSpan(tableEnd + offset));
            offset += records[k].Length;
        }

        return bytes;
    }

    /// <summary>
    ///     The 248 entries of a MAPS.BSA (MAPNAMES, MAPTABLE, MAPPITEM and MAPDITEM for regions 000 to 061), empty but for
    ///     the given MAPDITEM tables, as (name, payload, compressed) triples for <c>ClassicContainerFixture.WriteNamedBsa</c>.
    /// </summary>
    /// <param name="dungeonTables">MAPDITEM payloads by region index.</param>
    /// <returns>The entries.</returns>
    public static (string Name, byte[] Payload, bool Compressed)[] MapsEntries(
        IReadOnlyDictionary<int, byte[]> dungeonTables)
    {
        var entries = new List<(string, byte[], bool)>(248);
        foreach (var prefix in new[] { "MAPNAMES.", "MAPTABLE.", "MAPPITEM.", "MAPDITEM." })
        {
            for (var region = 0; region < 62; region++)
            {
                var payload = prefix == "MAPDITEM." && dungeonTables.TryGetValue(region, out var table) ? table : [];
                entries.Add((prefix + region.ToString("D3", CultureInfo.InvariantCulture), payload, false));
            }
        }

        return [.. entries];
    }
}
