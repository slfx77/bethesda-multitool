using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

namespace BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     Adds a hardpoint table (TestOutput/bos-anm-re-20261013 section 4, the verifier's section 5) to a synthetic PS2 mesh
///     (<see cref="BosPs2MeshFixture.Section" />): the table at the first qword after the submesh offset table, its
///     qword index at <c>+0x22</c>, 0x34-byte entries {i32 bone, f32 X[3], Y[3], Z[3], T[3]}, the spans moved to the next
///     qword after it and the offsets rewritten (a mesh without a variant table). Builds the head of a synthetic Xbox
///     wearer (TestOutput/bos-xbox-hardpoints-re-20261013 and its verification): N = 1 at <c>+0x12</c>, the segment table
///     T = (0, 3, 3, 3) at <c>+0xAC</c> (ending at 0xBC), the 32-entry table at <c>16 x +0xA5</c>, the shadow slot at
///     <c>+0xA7</c> and the index buffer offset at <c>+0x1C</c>. Every byte is written here, never read back from the
///     code under test.
/// </summary>
internal static class BosMeshHardpointFixture
{
    /// <summary>The Xbox head's default table qword: the table at 256, past the segment table's end at 0xBC.</summary>
    public const byte XboxTableQword = 0x10;

    /// <summary>The Xbox head's segment table end: +0xAC plus four u32 (N = 1).</summary>
    public const int XboxSegmentTableEnd = 0xAC + 4 * 4;

    /// <summary>
    ///     The asymmetric entry the tests use: bone 1, X = (0, 1, 0), Y = (-1, 0, 0), Z = (0, 0, 1), T = (2, 3, 4), so
    ///     H = [X | Y | Z | T] maps (1, 0, 0) to (2, 4, 4) and its transpose to (2, 2, 4).
    /// </summary>
    public static byte[] Turned { get; } = Entry(1, (0, 1, 0), (-1, 0, 0), (0, 0, 1), (2, 3, 4));

    /// <summary>An all-zero entry (bone 0, every float 0), as 3,106 retail entries are.</summary>
    public static byte[] Empty { get; } = new byte[BosMeshHardpoint.EntryLength];

    /// <summary>One entry's 0x34 bytes.</summary>
    public static byte[] Entry(int bone, (float X, float Y, float Z) x, (float X, float Y, float Z) y,
        (float X, float Y, float Z) z, (float X, float Y, float Z) t)
    {
        var entry = new byte[BosMeshHardpoint.EntryLength];
        BinaryPrimitives.WriteInt32LittleEndian(entry, bone);
        float[] floats = [x.X, x.Y, x.Z, y.X, y.Y, y.Z, z.X, z.Y, z.Z, t.X, t.Y, t.Z];
        for (var i = 0; i < floats.Length; i++)
        {
            BinaryPrimitives.WriteSingleLittleEndian(entry.AsSpan(4 + 4 * i), floats[i]);
        }

        return entry;
    }

    /// <summary>The section with a table of <paramref name="entries" /> inserted (see the type summary).</summary>
    public static byte[] WithHardpoints(byte[] section, IReadOnlyList<byte[]> entries)
    {
        ArgumentNullException.ThrowIfNull(section);
        ArgumentNullException.ThrowIfNull(entries);
        var count = (sbyte)section[BosPs2Mesh.SubmeshCountOffset];
        var tableEnd = BosPs2Mesh.SubmeshTableOffset + 4 * (count + 1);
        var oldFirst = BinaryPrimitives.ReadInt32LittleEndian(section.AsSpan(BosPs2Mesh.SubmeshTableOffset));
        var table = (tableEnd + 15) / 16 * 16;
        var newFirst = (table + BosMeshHardpoint.EntryLength * entries.Count + 15) / 16 * 16;
        var shift = newFirst - oldFirst;
        var result = new byte[section.Length + shift];
        section.AsSpan(0, Math.Min(oldFirst, tableEnd)).CopyTo(result);
        section.AsSpan(oldFirst).CopyTo(result.AsSpan(newFirst));
        for (var k = 0; k <= count; k++)
        {
            var at = BosPs2Mesh.SubmeshTableOffset + 4 * k;
            BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(at),
                BinaryPrimitives.ReadInt32LittleEndian(section.AsSpan(at)) + shift);
        }

        result[BosPs2Mesh.HardpointTableQwordOffset] = (byte)(table / 16);
        for (var e = 0; e < entries.Count; e++)
        {
            entries[e].CopyTo(result, table + BosMeshHardpoint.EntryLength * e);
        }

        return result;
    }

    /// <summary>The section with its <c>+0x13</c> (the hardpoint it hangs from, when it is a held weapon) set.</summary>
    public static byte[] WithHardpointIndex(byte[] section, byte index)
    {
        var copy = section.ToArray();
        copy[BosMeshHardpoint.IndexOffset] = index;
        return copy;
    }

    /// <summary>
    ///     A synthetic Xbox wearer head (see the type summary): <paramref name="entries" /> at <c>16 x
    ///     <paramref name="tableQword" /></c>, the index buffer at the first 16-byte boundary at or past both the 32-entry
    ///     table's end and <paramref name="minimumIndexBuffer" />, the section 16 bytes longer than that.
    /// </summary>
    public static byte[] XboxWearer(IReadOnlyList<byte[]> entries, byte tableQword = XboxTableQword,
        byte shadowSlot = 0, int minimumIndexBuffer = 0)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var table = 16 * tableQword;
        var tableEnd = table + BosMeshHardpoint.EntryLength * BosMeshHardpoint.TableEntries;
        var indexBuffer = (Math.Max(tableEnd, minimumIndexBuffer) + 15) / 16 * 16;
        var section = new byte[indexBuffer + 16];
        section[BosXboxMesh.SegmentCountOffset] = 1;
        int[] segments = [0, 3, 3, 3];
        for (var i = 0; i < segments.Length; i++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(section.AsSpan(BosXboxMesh.SegmentTableOffset + 4 * i), segments[i]);
        }

        BinaryPrimitives.WriteInt32LittleEndian(section.AsSpan(BosXboxMesh.IndexBufferPointerOffset), indexBuffer);
        section[BosXboxMesh.ShadowSlotOffset] = shadowSlot;
        return WithXboxTable(section, BosXboxMesh.HardpointTableQwordOffset, tableQword, entries);
    }

    /// <summary>
    ///     Writes <paramref name="entries" /> at <c>16 x <paramref name="qword" /></c> and <paramref name="qword" /> into
    ///     the header byte <paramref name="qwordOffset" /> (the real <c>+0xA5</c>, or a decoy byte such as <c>+0xA4</c>).
    /// </summary>
    public static byte[] WithXboxTable(byte[] section, int qwordOffset, byte qword, IReadOnlyList<byte[]> entries)
    {
        ArgumentNullException.ThrowIfNull(section);
        ArgumentNullException.ThrowIfNull(entries);
        var copy = section.ToArray();
        copy[qwordOffset] = qword;
        for (var e = 0; e < entries.Count; e++)
        {
            entries[e].CopyTo(copy, 16 * qword + BosMeshHardpoint.EntryLength * e);
        }

        return copy;
    }

    /// <summary>The section with one header byte replaced.</summary>
    public static byte[] WithByte(byte[] section, int offset, byte value)
    {
        var copy = section.ToArray();
        copy[offset] = value;
        return copy;
    }
}
