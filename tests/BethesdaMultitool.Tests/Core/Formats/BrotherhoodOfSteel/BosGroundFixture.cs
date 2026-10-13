using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

namespace BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     Appends hand-made ground tables to a world section and points its header at them (docs/formats/bos-level-worlds.md
///     sections 3 and 12): header <c>+0x08, +0x0C</c> the grid origin in 160-unit cells, <c>+0x10, +0x14</c> columns and
///     rows, <c>+0x18</c> the cell table, <c>+0x1C</c> the record count, <c>+0x20</c> the records. Laid out after the
///     section's last byte, 4-byte aligned: each patch (s32 X0, Y0, width, height, s16 <c>+0x10</c>, s16 <c>+0x12</c>, then
///     the s16 samples row-major), the 28-byte records, one s16 list per cell ended by -1, then the columns x rows table of
///     list offsets (cell index row x columns + column). Every offset is computed here from the spec's lengths, never read
///     back from the code under test.
/// </summary>
internal static class BosGroundFixture
{
    /// <summary>
    ///     A stored sample: the height in its upper twelve bits and the flag bits (bit 0 obstruction, bit 1 skip) below.
    /// </summary>
    /// <param name="height">The height (sample &gt;&gt; 4), -2,048 to 2,047.</param>
    /// <param name="flags">The low four bits.</param>
    /// <returns>The s16 sample.</returns>
    public static short Sample(int height, int flags = 0)
    {
        return (short)((height << 4) | (flags & 0xF));
    }

    /// <summary>Appends <paramref name="ground" /> to <paramref name="world" /> (see the type summary).</summary>
    /// <param name="world">The world section; it is not changed.</param>
    /// <param name="ground">The tables.</param>
    /// <returns>The new section and where each patch landed.</returns>
    public static Appended Append(byte[] world, Ground ground)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(ground);
        var at = Align(world.Length);
        var patchOffsets = new int[ground.Patches.Count];
        for (var i = 0; i < ground.Patches.Count; i++)
        {
            patchOffsets[i] = at;
            at = Align(at + BosGroundPatch.HeaderLength + 2 * ground.Patches[i].Samples.Count);
        }

        var records = at;
        at += BosGroundRecord.Length * ground.Records.Count;
        var listOffsets = new int[ground.CellLists.Count];
        for (var c = 0; c < ground.CellLists.Count; c++)
        {
            listOffsets[c] = at;
            at += 2 * (ground.CellLists[c].Count + 1);
        }

        at = Align(at);
        var table = at;
        at += 4 * ground.Columns * ground.Rows;
        if (ground.CellLists.Count != ground.Columns * ground.Rows)
        {
            throw new ArgumentException("one list per cell", nameof(ground));
        }

        var b = new byte[at];
        world.CopyTo(b, 0);
        for (var i = 0; i < ground.Patches.Count; i++)
        {
            var patch = ground.Patches[i];
            var p = patchOffsets[i];
            BosWorldFixture.WriteI32(b, p, patch.X0);
            BosWorldFixture.WriteI32(b, p + 4, patch.Y0);
            BosWorldFixture.WriteI32(b, p + 8, patch.Width);
            BosWorldFixture.WriteI32(b, p + 12, patch.Height);
            BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(p + 0x12),
                patch.Samples.Count == 0 ? (short)0 : patch.Samples.Max(static s => (short)(s >> 4)));
            for (var k = 0; k < patch.Samples.Count; k++)
            {
                BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(p + BosGroundPatch.HeaderLength + 2 * k),
                    patch.Samples[k]);
            }
        }

        for (var r = 0; r < ground.Records.Count; r++)
        {
            var record = ground.Records[r];
            var at28 = records + BosGroundRecord.Length * r;
            BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(at28), record.X0);
            BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(at28 + 2), record.Y0);
            BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(at28 + 4), record.X1);
            BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(at28 + 6), record.Y1);
            BosWorldFixture.WriteI32(b, at28 + 0x0C, patchOffsets[record.Patch]);
            BosWorldFixture.WriteU16(b, at28 + 0x10, record.Flags);
            BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(at28 + 0x12), record.OriginX);
            BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(at28 + 0x14), record.OriginY);
            BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(at28 + 0x16), record.Base);
            BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(at28 + 0x18), record.Cosine);
            BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(at28 + 0x1A), record.Sine);
        }

        for (var c = 0; c < ground.CellLists.Count; c++)
        {
            var list = ground.CellLists[c];
            for (var k = 0; k < list.Count; k++)
            {
                BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(listOffsets[c] + 2 * k), (short)list[k]);
            }

            BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(listOffsets[c] + 2 * list.Count), -1);
            BosWorldFixture.WriteI32(b, table + 4 * c, listOffsets[c]);
        }

        BosWorldFixture.WriteI32(b, 0x08, ground.OriginX);
        BosWorldFixture.WriteI32(b, 0x0C, ground.OriginY);
        BosWorldFixture.WriteI32(b, 0x10, ground.Columns);
        BosWorldFixture.WriteI32(b, 0x14, ground.Rows);
        BosWorldFixture.WriteI32(b, 0x18, table);
        BosWorldFixture.WriteI32(b, 0x1C, ground.Records.Count);
        BosWorldFixture.WriteI32(b, 0x20, records);
        return new Appended(b, patchOffsets);
    }

    private static int Align(int value)
    {
        return (value + 3) / 4 * 4;
    }

    /// <summary>One patch: its first sample column and row, its size, and its samples row-major.</summary>
    internal sealed record Patch(int X0, int Y0, int Width, int Height, IReadOnlyList<short> Samples);

    /// <summary>
    ///     One record: its rectangle, the index of its patch in <see cref="Ground.Patches" />, its flags, origin, base and
    ///     stored cosine and sine (x 32767).
    /// </summary>
    internal sealed record Record(
        short X0,
        short Y0,
        short X1,
        short Y1,
        int Patch,
        ushort Flags,
        short OriginX,
        short OriginY,
        short Base,
        short Cosine = 32767,
        short Sine = 0);

    /// <summary>The tables: grid origin and size, patches, records and one list of record indices per cell.</summary>
    internal sealed record Ground(
        int OriginX,
        int OriginY,
        int Columns,
        int Rows,
        IReadOnlyList<Patch> Patches,
        IReadOnlyList<Record> Records,
        IReadOnlyList<IReadOnlyList<int>> CellLists);

    /// <summary>The section with the tables, and each patch's offset in it.</summary>
    internal sealed record Appended(byte[] Section, IReadOnlyList<int> PatchOffsets);
}
