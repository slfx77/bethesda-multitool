using System.Buffers.Binary;
using System.Globalization;

namespace BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

/// <summary>One entry of a PS2 object mesh's variant table (spec 15.2): the submeshes it shows and the ones it hides.</summary>
/// <param name="Index">The entry's position in the table (0 to 31), the variant bit that selects it.</param>
/// <param name="Show">The u64 mask of submeshes the variant shows.</param>
/// <param name="Hide">The u64 mask of submeshes the variant hides.</param>
internal readonly record struct BosPs2MeshVariant(int Index, ulong Show, ulong Hide);

/// <summary>One batch of a PS2 object submesh: the VU input as read, its strip replay and its skin-weight walk.</summary>
internal sealed class BosPs2MeshBatch
{
    /// <summary>The batch as <see cref="BosVifBatch" /> read it (object layout).</summary>
    public required BosVifBatch Batch { get; init; }

    /// <summary>The slot replay (<see cref="BosStripAssembler" />).</summary>
    public required BosStripAssembly Strip { get; init; }

    /// <summary>The skin-weight walk (<see cref="BosPs2MeshSkin" />).</summary>
    public required BosPs2SkinWalk Skin { get; init; }
}

/// <summary>One submesh of a PS2 object mesh: the VIF span between two offsets of the table at <c>+0x28</c>.</summary>
internal sealed class BosPs2MeshSubmesh
{
    /// <summary>The submesh index k (its bit in the hidden and variant masks).</summary>
    public required int Index { get; init; }

    /// <summary>Byte offset of the span in the section (offset k).</summary>
    public required int Offset { get; init; }

    /// <summary>Byte length of the span (offset k + 1 minus offset k).</summary>
    public required int Length { get; init; }

    /// <summary>The span's batches, one per MSCAL.</summary>
    public required IReadOnlyList<BosPs2MeshBatch> Batches { get; init; }

    /// <summary>DIRECT transfers in the span (none on retail).</summary>
    public required int Directs { get; init; }
}

/// <summary>
///     A type-1 (mesh) section of a PS2 <see cref="BosClumpFile" /> from Fallout: Brotherhood of Steel: an object mesh
///     made of VIF submesh spans (docs/formats/bos-level-worlds.md section 15.2). The Xbox stores the same meshes as
///     <see cref="BosXboxMesh" />. Everything is little-endian.
///     <para>
///         Header (spec 15.2): u64 <c>+0x00</c> a mask of the WEARER's submeshes this mesh hides; u64 <c>+0x08</c> the
///         default hidden-submesh mask (visible = its complement); u16 <c>+0x10</c> flags (0x02 variant table, 0x10 a
///         second pass with program 68, 0x20 shell normals, 0x40 an extra table at <c>+0x23</c> x 16); s8
///         <c>+0x12</c> the submesh count; u8 <c>+0x13</c> an attachment hardpoint index into the wearer's 52-byte
///         table; u64 <c>+0x18</c> ALPHA_1; u8 <c>+0x20</c> ALPHA_2 FIX; u8 <c>+0x21</c> the variant table's qword
///         index (32 entries of u64 show, u64 hide); u8 <c>+0x22</c> the qword index of this mesh's own hardpoint table;
///         u8 <c>+0x23</c> the extra table's qword index; then (count + 1) u32 offsets at <c>+0x28</c>, submesh k
///         spanning offsets k to k + 1 and the last equal to the section size.
///     </para>
///     <para>
///         Each span is a VIF1 stream of object batches (<see cref="BosVifLayout.Object" />, or
///         <see cref="BosVifLayout.ObjectWithShellNormals" /> when flag 0x20 is set): programs 66 and 68, positions
///         absolute (no STMOD), V4-8 skin weights after the strip triples (<see cref="BosPs2MeshSkin" />). Positions are
///         stored / 16 in model space, which equals world units (spec 15.4).
///     </para>
///     <para>
///         ⚑ Measured on the PS2 disc (scripts/census_ps2_population.py, census_ps2_batches.py, explore_ps2_header.py,
///         2026-10-12): over the 21,092 sections of the 227 clumps, 2,356 have this shape, 648 distinct tags and 615
///         distinct contents; every span of every one reads as object batches (10,209 batches), every batch fills every
///         slot with UV count = NLOOP, and the last offset equals the section size by construction of the gate. Of the
///         823 distinct tags the 55 level and global <c>.DDF</c> files name in a type-1 slot (spec 15.1), 646 resolve to
///         such a section and 177 to no section of any clump; 0 resolve to a section of another shape. The two shaped
///         tags no <c>.DDF</c> names are in SFX.CLP (one is <c>loading.vif</c>). ⛔ Controls: of the 737 type-2
///         (texture) tags, the 625 that resolve all resolve to sections this gate refuses; the offset table read at
///         <c>+0x24</c> or <c>+0x2C</c> shapes 0 sections. ⚠ The count read unsigned shapes the same 2,356 (no count is
///         128 or more), so the s8 reading is the spec's, not the data's.
///     </para>
///     <para>
///         ⚑ Shell normals iff flag 0x20, both ways: a second V3-8 UNPACK lands at triple 0's y on all 5,183 batches of the
///         202 flag-0x20 meshes and on none of the 5,026 batches of the 413 others; requesting shell normals on a
///         flag-0x20-clear span is refused on all 875 such spans (triple 0's y is the fill entry's 0, the positions).
///         Program 68 runs only in flag-0x10 meshes (2,898 batches; 0 elsewhere), which also run 66 on 100 batches.
///         The variant table (flag 0x02, 55 meshes) lies between the offset table and the first span on 55 of 55; the
///         extra table (flag 0x40) is set on none.
///     </para>
///     <para>
///         ⚑ The default hidden mask hides submeshes of their own on only 3 distinct meshes (19 retail occurrences, the
///         same three tags on the Xbox); 53 others set every bit from the count upward, which hides nothing that exists.
///         No variant table shows what another hides and no entry shows what is visible by default (163 live entries),
///         so the order <see cref="VisibleMask" /> applies variants in (ascending bit, Assumed) cannot be told from the
///         data.
///     </para>
/// </summary>
internal sealed class BosPs2Mesh
{
    /// <summary>Offset of the u64 mask of the wearer's submeshes this mesh hides.</summary>
    public const int WearerMaskOffset = 0x00;

    /// <summary>Offset of the u64 default hidden-submesh mask.</summary>
    public const int HiddenMaskOffset = 0x08;

    /// <summary>Offset of the u16 flags.</summary>
    public const int FlagsOffset = 0x10;

    /// <summary>Offset of the s8 submesh count.</summary>
    public const int SubmeshCountOffset = 0x12;

    /// <summary>Offset of the u8 attachment hardpoint index (into the wearer's table).</summary>
    public const int HardpointOffset = 0x13;

    /// <summary>Offset of the u32 at <c>+0x14</c> (zero on all 615 distinct retail contents).</summary>
    public const int Word14Offset = 0x14;

    /// <summary>Offset of the u64 ALPHA_1 register value.</summary>
    public const int Alpha1Offset = 0x18;

    /// <summary>Offset of the u8 ALPHA_2 FIX value.</summary>
    public const int Alpha2FixOffset = 0x20;

    /// <summary>Offset of the u8 qword index of the variant table.</summary>
    public const int VariantTableQwordOffset = 0x21;

    /// <summary>Offset of the u8 qword index of this mesh's own hardpoint table.</summary>
    public const int HardpointTableQwordOffset = 0x22;

    /// <summary>Offset of the u8 qword index of the extra table.</summary>
    public const int ExtraTableQwordOffset = 0x23;

    /// <summary>Offset of the u32 at <c>+0x24</c> (not decoded; kept raw).</summary>
    public const int Word24Offset = 0x24;

    /// <summary>Offset of the submesh offset table.</summary>
    public const int SubmeshTableOffset = 0x28;

    /// <summary>Flag: the mesh carries a variant table.</summary>
    public const ushort VariantFlag = 0x02;

    /// <summary>Flag: the mesh runs a second pass with program 68.</summary>
    public const ushort SecondPassFlag = 0x10;

    /// <summary>Flag: every batch carries a V3-8 shell-normal set at triple 0's y.</summary>
    public const ushort ShellNormalsFlag = 0x20;

    /// <summary>Flag: the mesh carries an extra table at <c>+0x23</c> x 16 (set on no retail mesh).</summary>
    public const ushort ExtraTableFlag = 0x40;

    /// <summary>Entries in a variant table.</summary>
    public const int VariantCount = 32;

    /// <summary>Bytes per variant entry (u64 show, u64 hide).</summary>
    public const int VariantEntryLength = 16;

    /// <summary>Bytes of a variant table.</summary>
    public const int VariantTableLength = VariantCount * VariantEntryLength;

    /// <summary>The most submeshes the u64 masks can address.</summary>
    public const int MaximumSubmeshes = 64;

    /// <summary>Bytes per qword (the unit of the table indices).</summary>
    public const int QwordLength = 16;

    private BosPs2Mesh(string name, int length, ReadOnlySpan<byte> section, IReadOnlyList<int> offsets,
        IReadOnlyList<BosPs2MeshVariant> variants, IReadOnlyList<BosPs2MeshSubmesh> submeshes)
    {
        Name = name;
        Length = length;
        WearerMask = BinaryPrimitives.ReadUInt64LittleEndian(section[WearerMaskOffset..]);
        HiddenMask = BinaryPrimitives.ReadUInt64LittleEndian(section[HiddenMaskOffset..]);
        Flags = BinaryPrimitives.ReadUInt16LittleEndian(section[FlagsOffset..]);
        Hardpoint = section[HardpointOffset];
        Word14 = BinaryPrimitives.ReadUInt32LittleEndian(section[Word14Offset..]);
        Alpha1 = BinaryPrimitives.ReadUInt64LittleEndian(section[Alpha1Offset..]);
        Alpha2Fix = section[Alpha2FixOffset];
        VariantTableQword = section[VariantTableQwordOffset];
        HardpointTableQword = section[HardpointTableQwordOffset];
        ExtraTableQword = section[ExtraTableQwordOffset];
        Word24 = BinaryPrimitives.ReadUInt32LittleEndian(section[Word24Offset..]);
        SubmeshOffsets = offsets;
        Variants = variants;
        Submeshes = submeshes;
    }

    /// <summary>Source name, for messages.</summary>
    public string Name { get; }

    /// <summary>Bytes of the section.</summary>
    public int Length { get; }

    /// <summary>The u64 at <c>+0x00</c>: the wearer's submeshes this mesh hides.</summary>
    public ulong WearerMask { get; }

    /// <summary>The u64 at <c>+0x08</c>: the submeshes hidden by default.</summary>
    public ulong HiddenMask { get; }

    /// <summary>The u16 flags at <c>+0x10</c>.</summary>
    public ushort Flags { get; }

    /// <summary>The submesh count (s8 at <c>+0x12</c>).</summary>
    public int SubmeshCount => Submeshes.Count;

    /// <summary>The attachment hardpoint index at <c>+0x13</c> (0xFF on 528 of 615 distinct contents).</summary>
    public byte Hardpoint { get; }

    /// <summary>The u32 at <c>+0x14</c>, raw.</summary>
    public uint Word14 { get; }

    /// <summary>The ALPHA_1 register value at <c>+0x18</c>, raw (spec 17).</summary>
    public ulong Alpha1 { get; }

    /// <summary>The ALPHA_2 FIX byte at <c>+0x20</c>, raw.</summary>
    public byte Alpha2Fix { get; }

    /// <summary>The variant table's qword index at <c>+0x21</c>.</summary>
    public byte VariantTableQword { get; }

    /// <summary>This mesh's own hardpoint table's qword index at <c>+0x22</c>, raw.</summary>
    public byte HardpointTableQword { get; }

    /// <summary>The extra table's qword index at <c>+0x23</c>, raw.</summary>
    public byte ExtraTableQword { get; }

    /// <summary>The u32 at <c>+0x24</c>, raw.</summary>
    public uint Word24 { get; }

    /// <summary>The count + 1 offsets of the table at <c>+0x28</c>.</summary>
    public IReadOnlyList<int> SubmeshOffsets { get; }

    /// <summary>Byte offset just past the offset table.</summary>
    public int TableEnd => SubmeshTableOffset + 4 * SubmeshOffsets.Count;

    /// <summary>The 32 variant entries when <see cref="HasVariants" />, else empty.</summary>
    public IReadOnlyList<BosPs2MeshVariant> Variants { get; }

    /// <summary>The submeshes, in table order.</summary>
    public IReadOnlyList<BosPs2MeshSubmesh> Submeshes { get; }

    /// <summary>Flag 0x02.</summary>
    public bool HasVariants => (Flags & VariantFlag) != 0;

    /// <summary>Flag 0x10.</summary>
    public bool HasSecondPass => (Flags & SecondPassFlag) != 0;

    /// <summary>Flag 0x20.</summary>
    public bool HasShellNormals => (Flags & ShellNormalsFlag) != 0;

    /// <summary>The mask with one bit per existing submesh.</summary>
    public ulong SubmeshMask => SubmeshCount == MaximumSubmeshes ? ulong.MaxValue : (1UL << SubmeshCount) - 1;

    /// <summary>The submeshes visible by default: the complement of <see cref="HiddenMask" />, existing submeshes only.</summary>
    public ulong DefaultVisibleMask => ~HiddenMask & SubmeshMask;

    /// <summary>Whether submesh <paramref name="index" /> is visible by default.</summary>
    public bool IsVisibleByDefault(int index)
    {
        return ((DefaultVisibleMask >> index) & 1) != 0;
    }

    /// <summary>
    ///     The visible submeshes with the variants <paramref name="variantBits" /> set: starting from the default, for each
    ///     set bit in ascending order, visible = (visible OR show) AND NOT hide (spec 15.2; the order is Assumed, see the
    ///     type remarks). Without a variant table the default.
    /// </summary>
    public ulong VisibleMask(uint variantBits)
    {
        var visible = DefaultVisibleMask;
        foreach (var variant in Variants)
        {
            if (((variantBits >> variant.Index) & 1) != 0)
            {
                visible = (visible | variant.Show) & ~variant.Hide;
            }
        }

        return visible & SubmeshMask;
    }

    /// <summary>Content probe: does this section parse as an object mesh?</summary>
    public static bool IsMesh(ReadOnlySpan<byte> section)
    {
        return TryParse(section, "probe", out _, out _);
    }

    /// <summary>Parses an object mesh section, throwing <see cref="InvalidDataException" /> when it does not fit.</summary>
    public static BosPs2Mesh Parse(ReadOnlySpan<byte> section, string name)
    {
        if (!TryParse(section, name, out var mesh, out var error))
        {
            throw new InvalidDataException(error);
        }

        return mesh;
    }

    /// <summary>
    ///     The header gates on a prefix (all the bytes they read sit in the first <c>0x28 + 4 (count + 1)</c>): a count of
    ///     1 to <see cref="MaximumSubmeshes" />, an offset table inside <paramref name="head" />, offsets non-decreasing from
    ///     the table's end, the last equal to <paramref name="length" /> when it is known, and a variant table (flag 0x02)
    ///     between the offset table and the first span. Shared by <see cref="TryParse" /> and the model probe.
    /// </summary>
    /// <param name="head">The section, or a prefix of it.</param>
    /// <param name="length">The section's length, or null when unknown.</param>
    /// <param name="offsets">The offsets, on success.</param>
    /// <param name="error">Why not, on failure.</param>
    /// <returns>Whether the header fits.</returns>
    public static bool TryReadLayout(ReadOnlySpan<byte> head, long? length, out int[] offsets, out string error)
    {
        offsets = [];
        if (head.Length < SubmeshTableOffset + 8)
        {
            error = string.Create(CultureInfo.InvariantCulture,
                $"{head.Length} bytes is shorter than the smallest object mesh header ({SubmeshTableOffset + 8}).");
            return false;
        }

        var count = (sbyte)head[SubmeshCountOffset];
        if (count < 1 || count > MaximumSubmeshes)
        {
            error = string.Create(CultureInfo.InvariantCulture,
                $"the submesh count {count} at +0x12 is not 1 to {MaximumSubmeshes}.");
            return false;
        }

        var tableEnd = SubmeshTableOffset + 4 * (count + 1);
        if (tableEnd > head.Length)
        {
            error = string.Create(CultureInfo.InvariantCulture,
                $"the {count + 1}-entry offset table ends at {tableEnd}, past the {head.Length} bytes read.");
            return false;
        }

        var table = new int[count + 1];
        for (var k = 0; k <= count; k++)
        {
            var value = BinaryPrimitives.ReadUInt32LittleEndian(head[(SubmeshTableOffset + 4 * k)..]);
            if (value > int.MaxValue || value < (k == 0 ? (uint)tableEnd : (uint)table[k - 1]))
            {
                error = string.Create(CultureInfo.InvariantCulture,
                    $"offset {k} ({value}) does not follow the offset table end ({tableEnd}) and the offset before it.");
                return false;
            }

            table[k] = (int)value;
        }

        if (length is { } total && table[count] != total)
        {
            error = string.Create(CultureInfo.InvariantCulture,
                $"the last offset is {table[count]}, not the section size {total}.");
            return false;
        }

        var flags = BinaryPrimitives.ReadUInt16LittleEndian(head[FlagsOffset..]);
        if ((flags & VariantFlag) != 0)
        {
            var at = QwordLength * head[VariantTableQwordOffset];
            if (at < tableEnd || at + VariantTableLength > table[0])
            {
                error = string.Create(CultureInfo.InvariantCulture,
                    $"the variant table at {at} (qword {head[VariantTableQwordOffset]}) does not lie between the offset table end ({tableEnd}) and the first submesh ({table[0]}).");
                return false;
            }
        }

        offsets = table;
        error = string.Empty;
        return true;
    }

    /// <summary>Parses an object mesh section, reporting why rather than throwing (see the type remarks).</summary>
    public static bool TryParse(ReadOnlySpan<byte> section, string name, out BosPs2Mesh mesh, out string error)
    {
        mesh = null!;
        if (!TryReadLayout(section, section.Length, out var offsets, out error))
        {
            error = name + ": " + error;
            return false;
        }

        var flags = BinaryPrimitives.ReadUInt16LittleEndian(section[FlagsOffset..]);
        var layout = (flags & ShellNormalsFlag) != 0 ? BosVifLayout.ObjectWithShellNormals : BosVifLayout.Object;
        var submeshes = new List<BosPs2MeshSubmesh>(offsets.Length - 1);
        for (var k = 0; k + 1 < offsets.Length; k++)
        {
            if (!TryReadSubmesh(section, offsets, k, layout, out var submesh, out error))
            {
                error = string.Create(CultureInfo.InvariantCulture, $"{name}: submesh {k}: {error}");
                return false;
            }

            submeshes.Add(submesh);
        }

        var variants = new List<BosPs2MeshVariant>();
        if ((flags & VariantFlag) != 0)
        {
            var at = QwordLength * section[VariantTableQwordOffset];
            for (var v = 0; v < VariantCount; v++)
            {
                var entry = section[(at + VariantEntryLength * v)..];
                variants.Add(new BosPs2MeshVariant(v, BinaryPrimitives.ReadUInt64LittleEndian(entry),
                    BinaryPrimitives.ReadUInt64LittleEndian(entry[8..])));
            }
        }

        mesh = new BosPs2Mesh(name, section.Length, section, offsets, variants, submeshes);
        error = string.Empty;
        return true;
    }

    /// <summary>
    ///     Reads span k: whole qwords, walked as VIF1 (<see cref="BosVifStream" /> with the row zero, which an object
    ///     batch never adds), read as object batches with absolute positions, each replayed and its weights walked.
    /// </summary>
    internal static bool TryReadSubmesh(ReadOnlySpan<byte> section, IReadOnlyList<int> offsets, int index,
        BosVifLayout layout, out BosPs2MeshSubmesh submesh, out string error)
    {
        submesh = null!;
        var start = offsets[index];
        var length = offsets[index + 1] - start;
        if (length % BosVifStream.QwordLength != 0)
        {
            error = string.Create(CultureInfo.InvariantCulture,
                $"the {length}-byte span at {start} is not whole qwords.");
            return false;
        }

        if (!BosVifStream.TryRead(section.Slice(start, length), BosVifRow.Zero, out var stream, out error) ||
            !BosVifBatch.TryRead(stream, layout, out var read, out error))
        {
            return false;
        }

        var batches = new List<BosPs2MeshBatch>(read.Count);
        foreach (var batch in read)
        {
            // Spec 15.2: an object batch sends no STMOD, so its positions are absolute (0 STMOD in 10,209 batches).
            if (batch.PositionsOffsetMode)
            {
                error = string.Create(CultureInfo.InvariantCulture,
                    $"batch {batch.Index} writes its positions in offset mode, which no object mesh does (spec 15.2).");
                return false;
            }

            batches.Add(new BosPs2MeshBatch
            {
                Batch = batch,
                Strip = BosStripAssembler.Assemble(batch),
                Skin = BosPs2MeshSkin.Walk(batch.Weights, batch.PoolCount)
            });
        }

        submesh = new BosPs2MeshSubmesh
        {
            Index = index,
            Offset = start,
            Length = length,
            Batches = batches,
            Directs = stream.Directs.Count
        };
        error = string.Empty;
        return true;
    }
}
