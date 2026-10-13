using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

namespace BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     Builds synthetic PS2 object mesh sections (docs/formats/bos-level-worlds.md section 15.2) from the spec's layout
///     and the public VIF1 encoding (<see cref="BosVifPacketBuilder" />): the header, the (count + 1) offsets at
///     <c>+0x28</c>, an optional variant table, and one VIF span per submesh of object batches. Every byte is written here
///     from the spec, never read back from the code under test.
/// </summary>
internal static class BosPs2MeshFixture
{
    /// <summary>The one normal every pool vertex stores (V3-8 signed).</summary>
    private static readonly int[] PoolNormal = [0, 0, 127];

    /// <summary>The extra-copy head with no copies (k = 0).</summary>
    private static readonly int[] ExtraCopyHead = [0, 0, 0, 0];

    /// <summary>
    ///     One object batch, program 66 (one NREG 3 tag) by default: ITOP n, positions (V3-16 signed, absolute, no STMOD)
    ///     at 0, normals (V3-8 signed) at n, n + 2 triples (V3-16 unsigned) at 2n, the m weights (V4-8 unsigned) at
    ///     3n + 2, the extra-copy head (k = 0) at 3n + 2 + m, the GIF tag after it, the shell normals at triple 0's y when
    ///     given, then MSCAL, STCYCL NREG, 1, one UV per slot on its first register from 0x81, and STCYCL 1, 1.
    /// </summary>
    /// <param name="builder">The span being built.</param>
    /// <param name="positions">The n pool positions (stored integers).</param>
    /// <param name="weights">The m weight entries (bone A, weight A, bone B, weight B).</param>
    /// <param name="shellNormals">The n shell normals, or null for none (triple 0 is then (3, 0, 3)).</param>
    /// <param name="program">66 or 68.</param>
    /// <param name="prim">The base (context-1) tag's PRIM: 0x15C blended, 0x11C blending off.</param>
    /// <returns>The builder.</returns>
    public static BosVifPacketBuilder ObjectBatch(BosVifPacketBuilder builder, IReadOnlyList<int[]> positions,
        IReadOnlyList<int[]> weights, IReadOnlyList<int[]>? shellNormals = null, int program = 66, int prim = 0x15C)
    {
        var n = positions.Count;
        var twoTags = program == 68;
        var nreg = twoTags ? 4 : 3;
        var fill = twoTags ? 5 : 3;
        var m = weights.Count;
        var tagsAt = 3 * n + 3 + m;
        var tags = twoTags
            ? new List<int[]> { BosVifPacketBuilder.GifTag(n, 4, prim, 0x41F3), BosVifPacketBuilder.GifTag(n, 4, 0x35C, 0x413F) }
            : new List<int[]> { BosVifPacketBuilder.GifTag(n, 3, prim, 0x413) };
        var shellAt = tagsAt + tags.Count;

        // A plain strip: vertex v into slot v (value NREG x v, plus 1 on NREG 4), every copy a self-copy of that slot.
        var triples = new List<int[]>
        {
            new[] { fill, shellNormals is null ? 0 : shellAt, fill },
            new[] { fill, 0, fill }
        };
        for (var v = 0; v < n; v++)
        {
            var value = nreg * v + (twoTags ? 1 : 0);
            triples.Add([value, value, value]);
        }

        builder.ITop(n)
            .Unpack(BosVifFormat.V3By16, false, 0, positions)
            .Unpack(BosVifFormat.V3By8, false, n, Enumerable.Repeat(PoolNormal, n).ToList())
            .Unpack(BosVifFormat.V3By16, true, 2 * n, triples);
        if (m > 0)
        {
            builder.Unpack(BosVifFormat.V4By8, true, 3 * n + 2, weights);
        }

        builder.Unpack(BosVifFormat.V4By16, true, 3 * n + 2 + m, [ExtraCopyHead])
            .Unpack(BosVifFormat.V4By32, true, tagsAt, tags);
        if (shellNormals is not null)
        {
            builder.Unpack(BosVifFormat.V3By8, false, shellAt, shellNormals);
        }

        var uvs = Enumerable.Range(0, n).Select(static s => new[] { 16 * s, 32 * s }).ToList();
        return builder.MsCal(program)
            .StCycl(nreg, 1)
            .Unpack(BosVifFormat.V2By16, true, BosVifBatch.OutputBase, uvs)
            .StCycl(1, 1);
    }

    /// <summary>
    ///     A whole section: the 0x28-byte header, the offset table padded to a whole qword, the variant table when
    ///     <paramref name="variants" /> is given, then the spans back to back.
    /// </summary>
    /// <param name="spans">One VIF span per submesh (whole qwords).</param>
    /// <param name="flags">The u16 at <c>+0x10</c>.</param>
    /// <param name="hidden">The u64 at <c>+0x08</c>.</param>
    /// <param name="variants">The 32 (show, hide) entries of a variant table, or null for none.</param>
    /// <param name="countOverride">A count to write at <c>+0x12</c> instead of the span count (for refusals).</param>
    /// <param name="alpha1">The u64 ALPHA_1 at <c>+0x18</c> (0 by default, an ALPHA_1 no retail mesh carries).</param>
    /// <param name="alpha2Fix">The ALPHA_2 FIX byte at <c>+0x20</c>.</param>
    /// <returns>The section.</returns>
    public static byte[] Section(IReadOnlyList<byte[]> spans, ushort flags = 0, ulong hidden = 0,
        IReadOnlyList<(ulong Show, ulong Hide)>? variants = null, int? countOverride = null, ulong alpha1 = 0,
        byte alpha2Fix = 0)
    {
        var count = spans.Count;
        var tableEnd = BosPs2Mesh.SubmeshTableOffset + 4 * (count + 1);
        var variantAt = (tableEnd + 15) / 16 * 16;
        var first = variants is null ? variantAt : variantAt + BosPs2Mesh.VariantTableLength;
        var length = first + spans.Sum(static span => span.Length);
        var section = new byte[length];
        BinaryPrimitives.WriteUInt64LittleEndian(section.AsSpan(BosPs2Mesh.HiddenMaskOffset), hidden);
        BinaryPrimitives.WriteUInt16LittleEndian(section.AsSpan(BosPs2Mesh.FlagsOffset), flags);
        section[BosPs2Mesh.SubmeshCountOffset] = (byte)(countOverride ?? count);
        section[BosPs2Mesh.HardpointOffset] = 0xFF;
        BinaryPrimitives.WriteUInt64LittleEndian(section.AsSpan(BosPs2Mesh.Alpha1Offset), alpha1);
        section[BosPs2Mesh.Alpha2FixOffset] = alpha2Fix;
        if (variants is not null)
        {
            section[BosPs2Mesh.VariantTableQwordOffset] = (byte)(variantAt / 16);
            for (var v = 0; v < variants.Count; v++)
            {
                BinaryPrimitives.WriteUInt64LittleEndian(section.AsSpan(variantAt + 16 * v), variants[v].Show);
                BinaryPrimitives.WriteUInt64LittleEndian(section.AsSpan(variantAt + 16 * v + 8), variants[v].Hide);
            }
        }

        var at = first;
        for (var k = 0; k <= count; k++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(section.AsSpan(BosPs2Mesh.SubmeshTableOffset + 4 * k), at);
            if (k < count)
            {
                spans[k].CopyTo(section.AsSpan(at));
                at += spans[k].Length;
            }
        }

        return section;
    }

    /// <summary>Three positions of one triangle (stored integers, x 16 of world units).</summary>
    public static IReadOnlyList<int[]> Triangle(int offset)
    {
        return [[offset, 0, 0], [offset + 32, 0, 0], [offset, 48, 16]];
    }

    /// <summary>One open run that covers every vertex of a batch with bone slot <paramref name="slot" />.</summary>
    public static IReadOnlyList<int[]> OpenRun(int slot)
    {
        return [[4 * slot, 255, 0xFF, 255]];
    }
}
