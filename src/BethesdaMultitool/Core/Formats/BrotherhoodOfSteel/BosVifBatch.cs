using System.Globalization;

namespace BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

/// <summary>Which batch grammar a VIF stream follows (docs/formats/bos-level-worlds.md sections 6.3 and 15.2).</summary>
internal enum BosVifLayout
{
    /// <summary>A world element's packet: programs 70 (one GIF tag) and 72 (two); positions in offset mode.</summary>
    World,

    /// <summary>
    ///     An object mesh's submesh span: programs 66 (one tag) and 68 (two); positions absolute; skin weights (V4-8)
    ///     between the triples and the extra copies.
    /// </summary>
    Object,

    /// <summary>
    ///     An object mesh whose u16 <c>+0x10</c> has flag 0x20: as <see cref="Object" />, plus a V3-8 shell-normal set of
    ///     n vectors at the VU address in triple 0's y.
    /// </summary>
    ObjectWithShellNormals
}

/// <summary>Three components of a VU qword as an UNPACK wrote them (positions, normals).</summary>
/// <param name="X">Component x.</param>
/// <param name="Y">Component y.</param>
/// <param name="Z">Component z.</param>
internal readonly record struct BosVifInt3(int X, int Y, int Z);

/// <summary>
///     One output slot's UV as the batch's V2-16 UNPACK wrote it: GS texel coordinates with 4 fractional bits, so
///     u = U / (16 x width) and v = V / (16 x height) of the bound texture (spec 6.5; texture binding is slice S3).
/// </summary>
/// <param name="U">The u word.</param>
/// <param name="V">The v word.</param>
internal readonly record struct BosVifUv(int U, int V);

/// <summary>
///     One object skin-weight entry, raw (spec 15.2: bone A VU address, weight A, bone B or 0xFF, weight B or run
///     length). Decoding the weights belongs to the object mesh reader (slice S8).
/// </summary>
/// <param name="X">Byte 0.</param>
/// <param name="Y">Byte 1.</param>
/// <param name="Z">Byte 2.</param>
/// <param name="W">Byte 3.</param>
internal readonly record struct BosVifWeightEntry(int X, int Y, int Z, int W);

/// <summary>
///     A 128-bit GIF tag (public GS layout): NLOOP bits 0..14, EOP 15, PRE 46, PRIM 47..57, FLG 58..59, NREG 60..63
///     (0 reads as 16), REGS 64..127 four bits per register. Spec 6.3: program 70's tag is NREG 3 (UV, RGBAQ, XYZF2);
///     program 72's two are NREG 4 (UV, NOP, RGBAQ, XYZF2) and (NOP, UV, RGBAQ, XYZF2).
/// </summary>
/// <param name="Low">Bits 0..63.</param>
/// <param name="High">Bits 64..127 (REGS).</param>
internal readonly record struct BosVifGifTag(ulong Low, ulong High)
{
    /// <summary>NLOOP: the output slots the program writes.</summary>
    public int LoopCount => (int)(Low & 0x7FFF);

    /// <summary>EOP.</summary>
    public bool EndOfPacket => ((Low >> 15) & 1) != 0;

    /// <summary>PRE: <see cref="Prim" /> is written to the GS PRIM register.</summary>
    public bool HasPrim => ((Low >> 46) & 1) != 0;

    /// <summary>PRIM (spec 6.3: 0x15C a blended textured Gouraud strip, 0x11C unblended, 0x35C in GS context 2).</summary>
    public int Prim => (int)((Low >> 47) & 0x7FF);

    /// <summary>FLG: 0 PACKED.</summary>
    public int DataFormat => (int)((Low >> 58) & 3);

    /// <summary>NREG, with 0 read as 16: registers per output slot.</summary>
    public int RegisterCount
    {
        get
        {
            var count = (int)(Low >> 60);
            return count == 0 ? 16 : count;
        }
    }

    /// <summary>REGS entry <paramref name="index" /> (0 PRIM, 1 RGBAQ, 3 UV, 4 XYZF2, 0xF NOP, ...).</summary>
    public int Register(int index)
    {
        return (int)((High >> (4 * index)) & 0xF);
    }

    /// <summary>The tag a V4-32 UNPACK wrote: x and y the low 64 bits, z and w the high.</summary>
    public static BosVifGifTag FromVector(BosVifVector vector)
    {
        return new BosVifGifTag((uint)vector.X | ((ulong)(uint)vector.Y << 32),
            (uint)vector.Z | ((ulong)(uint)vector.W << 32));
    }
}

/// <summary>
///     One batch of a VIF stream: the input one VU1 program run reads, and the UVs of the output slots it fills
///     (docs/formats/bos-level-worlds.md section 6.3; object meshes 15.2). <see cref="BosStripAssembler" /> replays
///     the strip.
///     <para>
///         Read from a model of the VU1 double buffer, by ADDRESS, as the program reads it. Every MSCAL starts a
///         program and flips the buffer, so batch <c>i</c>'s input is what the UNPACKs of generation <c>i</c> wrote
///         below <see cref="InputLength" />, and its UVs are what generation <c>i + 1</c> wrote at
///         <see cref="OutputBase" /> and above (spec 6.3: the program writes its output to the other half at base +
///         0x81, where TOPS points after MSCAL, and the UV unpack after the MSCAL belongs to the batch whose program just
///         started). With n the ITOP value: positions (V3-16 signed) at 0, normals (V3-8 signed) at n, n + 2 strip
///         triples (V3-16 unsigned) at 2n; object layouts then hold m skin weights (V4-8 unsigned) from 3n + 2; then the
///         extra-copy head (V4-16 unsigned, x = k) at e = 3n + 2 + m, k extra-copy qwords after it, and one or two GIF
///         tags (V4-32 unsigned, as many as the program reads) at e + 1 + k. With shell normals, n V3-8 signed vectors
///         at triple 0's y. Output slot s's registers sit at 0x81 + NREG x s, its UV in the first: the UV write landing
///         there is the slot's UV.
///     </para>
///     <para>
///         Refused, with the offset: a program the layout does not run; input that is never written in the batch,
///         written in another format, or written past the 128-qword input area; NLOOP x NREG past the output half
///         (0x17B qwords, the spec's VIF OFFSET); an output write that is not the unsigned V2-16 UVs or lands outside
///         the slots' qwords; output before any program; input after the last program.
///     </para>
///     <para>
///         ⚑ Measured on every distinct PS2 world batch (scripts/census_strips.py, 2026-10-11): 64,919 batches
///         (456,879 counting element references) read with 0 refusals; program 70 with one NREG 3 tag on 51,189 and 72
///         with two NREG 4 tags on 13,730; positions in offset mode on all; the input reaches at most 128 qwords and the
///         output at most 0x17A; the UV writes equal NLOOP on all and every one lands on a slot's first register. The
///         object layout reads all 10,209 batches of the 615 distinct PS2 object meshes, shell normals exactly on the
///         5,183 batches of the 202 flag-0x20 meshes (scripts/explore_object_batches.py; S8 owns those numbers).
///     </para>
/// </summary>
internal sealed class BosVifBatch
{
    /// <summary>Qwords of the input area: a batch's input never exceeds 128 qwords (spec 6.3).</summary>
    public const int InputLength = 0x80;

    /// <summary>VU address (relative to TOPS) of output slot 0's first register (spec 6.3: base + 0x81).</summary>
    public const int OutputBase = 0x81;

    /// <summary>Qwords of one half of the double buffer (the VIF OFFSET 0x17B the <c>.vutext</c> chain sets, spec 6.3).</summary>
    public const int HalfLength = 0x17B;

    /// <summary>The fill entries opening every strip-triple list, which carry no vertex (spec 6.4).</summary>
    public const int FillTriples = 2;

    /// <summary>Position among the stream's batches.</summary>
    public required int Index { get; init; }

    /// <summary>Byte offset of the batch's MSCAL in the packet.</summary>
    public required int ProgramOffset { get; init; }

    /// <summary>The program (MSCAL address): 70 or 72 world, 66 or 68 object.</summary>
    public required int Program { get; init; }

    /// <summary>n, the pool vertex count (ITOP).</summary>
    public required int PoolCount { get; init; }

    /// <summary>The n pool positions as written: the stored values plus the row when <see cref="PositionsOffsetMode" />.</summary>
    public required IReadOnlyList<BosVifInt3> Positions { get; init; }

    /// <summary>
    ///     True when the positions were unpacked in offset mode, so the VIF added the row: on a world element the
    ///     engine's STROW is the element position (spec 6.1), which the caller passes as <see cref="BosVifRow" />.
    /// </summary>
    public required bool PositionsOffsetMode { get; init; }

    /// <summary>The n pool normals as written (divide by 127, spec 6.5).</summary>
    public required IReadOnlyList<BosVifInt3> Normals { get; init; }

    /// <summary>The n + 2 strip triples, the two fill entries first.</summary>
    public required IReadOnlyList<BosStripTriple> Triples { get; init; }

    /// <summary>Object layouts: the m skin-weight entries, raw; empty on world batches.</summary>
    public required IReadOnlyList<BosVifWeightEntry> Weights { get; init; }

    /// <summary>The k extra-copy qwords.</summary>
    public required IReadOnlyList<BosStripCopyPair> ExtraCopies { get; init; }

    /// <summary>The program's GIF tags: one (programs 70, 66) or two (72, 68).</summary>
    public required IReadOnlyList<BosVifGifTag> GifTags { get; init; }

    /// <summary><see cref="BosVifLayout.ObjectWithShellNormals" />: the n shell normals; otherwise empty.</summary>
    public required IReadOnlyList<BosVifInt3> ShellNormals { get; init; }

    /// <summary>Each output slot's UV, null where no UV write landed on the slot's first register.</summary>
    public required IReadOnlyList<BosVifUv?> SlotUvs { get; init; }

    /// <summary>UV writes the batch's output UNPACKs made (NLOOP on every retail batch).</summary>
    public required int UvWrites { get; init; }

    /// <summary>UV writes that landed off a slot's first register or past slot NLOOP - 1 (0 on every retail batch).</summary>
    public required int UvWritesOutsideSlots { get; init; }

    /// <summary>NLOOP of the first GIF tag: the output slot count.</summary>
    public int LoopCount => GifTags[0].LoopCount;

    /// <summary>NREG of the first GIF tag: the registers per output slot, which control values divide by.</summary>
    public int RegisterCount => GifTags[0].RegisterCount;

    /// <summary>Walks <paramref name="packet" /> (see <see cref="BosVifStream" />) and reads its batches.</summary>
    public static bool TryReadPacket(ReadOnlySpan<byte> packet, BosVifRow row, BosVifLayout layout,
        out IReadOnlyList<BosVifBatch> batches, out string error)
    {
        batches = [];
        return BosVifStream.TryRead(packet, row, out var stream, out error) &&
               TryRead(stream, layout, out batches, out error);
    }

    /// <summary>Reads every batch of a walked stream, one per MSCAL, refusing as the class remarks list.</summary>
    public static bool TryRead(BosVifStream stream, BosVifLayout layout, out IReadOnlyList<BosVifBatch> batches,
        out string error)
    {
        ArgumentNullException.ThrowIfNull(stream);
        batches = [];
        var generations = new List<BosVifUnpack>[stream.Programs.Count + 1];
        for (var g = 0; g < generations.Length; g++)
        {
            generations[g] = [];
        }

        foreach (var unpack in stream.Unpacks)
        {
            generations[unpack.Generation].Add(unpack);
        }

        if (!TryCheckUnclaimed(generations, out error))
        {
            return false;
        }

        var list = new List<BosVifBatch>(stream.Programs.Count);
        for (var i = 0; i < stream.Programs.Count; i++)
        {
            if (!TryReadOne(stream.Programs[i], i, generations[i], generations[i + 1], layout, out var batch,
                    out error))
            {
                return false;
            }

            list.Add(batch);
        }

        batches = list;
        error = string.Empty;
        return true;
    }

    /// <summary>Output written before any program, and input written after the last, which no program reads.</summary>
    private static bool TryCheckUnclaimed(List<BosVifUnpack>[] generations, out string error)
    {
        foreach (var unpack in generations[0])
        {
            if (unpack.Address >= InputLength)
            {
                error = string.Create(CultureInfo.InvariantCulture,
                    $"VIF packet offset 0x{unpack.Offset:X}: an UNPACK writes the output area (VU 0x{unpack.Address:X}) before any MSCAL started a program.");
                return false;
            }
        }

        foreach (var unpack in generations[^1])
        {
            if (unpack.Address < InputLength)
            {
                error = string.Create(CultureInfo.InvariantCulture,
                    $"VIF packet offset 0x{unpack.Offset:X}: an UNPACK writes input after the last MSCAL, so no program reads it.");
                return false;
            }
        }

        error = string.Empty;
        return true;
    }

    private static bool TryReadOne(BosVifProgramStart program, int index, List<BosVifUnpack> input,
        List<BosVifUnpack> output, BosVifLayout layout, out BosVifBatch batch, out string error)
    {
        batch = null!;
        var label = string.Create(CultureInfo.InvariantCulture,
            $"VIF batch {index} (MSCAL {program.Address} at packet offset 0x{program.Offset:X})");
        if (!TryTagCount(layout, program, label, out var tagCount, out error))
        {
            return false;
        }

        var area = new InputArea(label);
        foreach (var unpack in input)
        {
            if (unpack.Address < InputLength && !area.TryWrite(unpack, out error))
            {
                return false;
            }
        }

        var n = program.PoolCount;
        if (!area.TryTake(new Region("positions", 0, n, BosVifFormat.V3By16, true), out var positions, out error) ||
            !area.TryTake(new Region("normals", n, n, BosVifFormat.V3By8, true), out var normals, out error) ||
            !area.TryTake(new Region("strip triples", 2 * n, n + FillTriples, BosVifFormat.V3By16, false),
                out var triples, out error) ||
            !area.TryPositionsMode(n, out var offsetMode, out error))
        {
            return false;
        }

        var weights = new List<BosVifWeightEntry>();
        var next = 3 * n + FillTriples;
        while (layout != BosVifLayout.World && area.TryValue(next, BosVifFormat.V4By8, false, out var entry))
        {
            weights.Add(new BosVifWeightEntry(entry.X, entry.Y, entry.Z, entry.W));
            next++;
        }

        if (!area.TryTake(new Region("extra-copy head", next, 1, BosVifFormat.V4By16, false), out var head,
                out error))
        {
            return false;
        }

        var k = head[0].X;
        var shell = Array.Empty<BosVifVector>();
        if (!area.TryTake(new Region("extra copies", next + 1, k, BosVifFormat.V4By16, false), out var extras,
                out error) ||
            !area.TryTake(new Region("GIF tags", next + 1 + k, tagCount, BosVifFormat.V4By32, false), out var tags,
                out error) ||
            (layout == BosVifLayout.ObjectWithShellNormals &&
             !area.TryTake(new Region("shell normals", triples[0].Y, n, BosVifFormat.V3By8, true), out shell,
                 out error)))
        {
            return false;
        }

        var gifTags = Array.ConvertAll(tags, BosVifGifTag.FromVector);
        if (!TryReadUvs(output, gifTags[0], label, out var uvs, out error))
        {
            return false;
        }

        batch = new BosVifBatch
        {
            Index = index,
            ProgramOffset = program.Offset,
            Program = program.Address,
            PoolCount = n,
            Positions = Array.ConvertAll(positions, ToInt3),
            PositionsOffsetMode = offsetMode,
            Normals = Array.ConvertAll(normals, ToInt3),
            Triples = Array.ConvertAll(triples, v => new BosStripTriple(v.X, v.Y, v.Z)),
            Weights = weights,
            ExtraCopies = Array.ConvertAll(extras, v => new BosStripCopyPair(v.X, v.Y, v.Z, v.W)),
            GifTags = gifTags,
            ShellNormals = Array.ConvertAll(shell, ToInt3),
            SlotUvs = uvs.Slots,
            UvWrites = uvs.Writes,
            UvWritesOutsideSlots = uvs.Outside
        };
        error = string.Empty;
        return true;
    }

    private static BosVifInt3 ToInt3(BosVifVector vector)
    {
        return new BosVifInt3(vector.X, vector.Y, vector.Z);
    }

    /// <summary>The GIF tags the program reads: 70 and 66 one, 72 and 68 two; any other program is refused.</summary>
    private static bool TryTagCount(BosVifLayout layout, BosVifProgramStart program, string label, out int tagCount,
        out string error)
    {
        var world = layout == BosVifLayout.World;
        tagCount = (world, program.Address) switch
        {
            (true, 70) or (false, 66) => 1,
            (true, 72) or (false, 68) => 2,
            _ => 0
        };
        if (tagCount == 0)
        {
            error = world
                ? string.Create(CultureInfo.InvariantCulture,
                    $"{label}: a world batch runs program 70 or 72 (spec 6.3).")
                : string.Create(CultureInfo.InvariantCulture,
                    $"{label}: an object batch runs program 66 or 68 (spec 15.2).");
            return false;
        }

        error = string.Empty;
        return true;
    }

    /// <summary>The output slots' UVs from the UNPACKs that wrote the output half after this batch's MSCAL.</summary>
    private static bool TryReadUvs(List<BosVifUnpack> output, BosVifGifTag tag, string label, out UvOutput uvs,
        out string error)
    {
        uvs = null!;
        var loops = tag.LoopCount;
        var registers = tag.RegisterCount;
        if (OutputBase + (long)registers * loops > HalfLength)
        {
            error = string.Create(CultureInfo.InvariantCulture,
                $"{label}: {loops} output slots of {registers} registers run past the {HalfLength}-qword output half.");
            return false;
        }

        var slots = new BosVifUv?[loops];
        var writes = 0;
        var outside = 0;
        foreach (var unpack in output)
        {
            if (unpack.Address < InputLength)
            {
                continue;
            }

            if (unpack.Format != BosVifFormat.V2By16 || unpack.IsSigned)
            {
                error = string.Create(CultureInfo.InvariantCulture,
                    $"{label}: the output UNPACK at packet offset 0x{unpack.Offset:X} is {BosVifFormats.Name(unpack.Format)}; a batch's only output write is its unsigned V2-16 UVs.");
                return false;
            }

            for (var k = 0; k < unpack.Count; k++)
            {
                var address = unpack.WriteAddress(k);
                if (address < OutputBase || address >= HalfLength)
                {
                    error = string.Create(CultureInfo.InvariantCulture,
                        $"{label}: UV write {k} of the UNPACK at packet offset 0x{unpack.Offset:X} lands at VU 0x{address:X}, outside the output slots [0x{OutputBase:X}, 0x{HalfLength:X}).");
                    return false;
                }

                writes++;
                var offset = address - OutputBase;
                var slot = offset / registers;
                if (offset % registers != 0 || slot >= loops)
                {
                    outside++;
                    continue;
                }

                slots[slot] = new BosVifUv(unpack.Vectors[k].X, unpack.Vectors[k].Y);
            }
        }

        uvs = new UvOutput(slots, writes, outside);
        error = string.Empty;
        return true;
    }

    /// <summary>A run of input qwords a layout reads, and the format and signedness it needs them written in.</summary>
    private readonly record struct Region(string Name, int Start, int Count, BosVifFormat Format, bool Signed);

    /// <summary>The output slots' UVs and the UV write census.</summary>
    private sealed record UvOutput(BosVifUv?[] Slots, int Writes, int Outside);

    /// <summary>The 128-qword input area of one batch: each qword's last writer and value.</summary>
    private sealed class InputArea(string label)
    {
        private readonly BosVifUnpack?[] _writers = new BosVifUnpack?[InputLength];
        private readonly BosVifVector[] _values = new BosVifVector[InputLength];

        public bool TryWrite(BosVifUnpack unpack, out string error)
        {
            for (var k = 0; k < unpack.Count; k++)
            {
                var address = unpack.WriteAddress(k);
                if (address >= InputLength)
                {
                    error = string.Create(CultureInfo.InvariantCulture,
                        $"{label}: the UNPACK at packet offset 0x{unpack.Offset:X} writes VU 0x{address:X}, past the {InputLength}-qword input area (spec 6.3).");
                    return false;
                }

                _writers[address] = unpack;
                _values[address] = unpack.Vectors[k];
            }

            error = string.Empty;
            return true;
        }

        /// <summary>The value at <paramref name="address" /> when it was written in this batch as the given format.</summary>
        public bool TryValue(int address, BosVifFormat format, bool signed, out BosVifVector value)
        {
            value = default;
            if (address < 0 || address >= InputLength)
            {
                return false;
            }

            if (_writers[address] is not { } writer || writer.Format != format || writer.IsSigned != signed)
            {
                return false;
            }

            value = _values[address];
            return true;
        }

        /// <summary>
        ///     The region's qwords, refused when the region does not fit the area or any of its qwords was never written in
        ///     this batch or was written in another format or signedness.
        /// </summary>
        public bool TryTake(Region region, out BosVifVector[] values, out string error)
        {
            values = [];
            if (region.Start < 0 || region.Count < 0 || (long)region.Start + region.Count > InputLength)
            {
                error = string.Create(CultureInfo.InvariantCulture,
                    $"{label}: {region.Count} {region.Name} from VU {region.Start} do not fit the {InputLength}-qword input area (spec 6.3).");
                return false;
            }

            var taken = new BosVifVector[region.Count];
            for (var i = 0; i < region.Count; i++)
            {
                var address = region.Start + i;
                if (_writers[address] is not { } writer)
                {
                    error = string.Create(CultureInfo.InvariantCulture,
                        $"{label}: {region.Name} at VU {address} were never written in this batch.");
                    return false;
                }

                if (writer.Format != region.Format || writer.IsSigned != region.Signed)
                {
                    var found = Describe(writer.Format, writer.IsSigned);
                    var wanted = Describe(region.Format, region.Signed);
                    error = string.Create(CultureInfo.InvariantCulture,
                        $"{label}: {region.Name} at VU {address} were written by {found} UNPACK at packet offset 0x{writer.Offset:X}; the layout needs {wanted} there.");
                    return false;
                }

                taken[i] = _values[address];
            }

            values = taken;
            error = string.Empty;
            return true;
        }

        /// <summary>Whether the n positions were written in offset mode; refused when they mix the two modes.</summary>
        public bool TryPositionsMode(int count, out bool offsetMode, out string error)
        {
            var offset = 0;
            for (var address = 0; address < count; address++)
            {
                offset += _writers[address]!.OffsetMode ? 1 : 0;
            }

            offsetMode = count > 0 && offset == count;
            if (offset != 0 && offset != count)
            {
                error = string.Create(CultureInfo.InvariantCulture,
                    $"{label}: {offset} of {count} positions were written in offset mode and the rest in normal mode.");
                return false;
            }

            error = string.Empty;
            return true;
        }

        /// <summary>"a signed V3-16" or "an unsigned V4-8".</summary>
        private static string Describe(BosVifFormat format, bool signed)
        {
            var kind = signed ? "a signed" : "an unsigned";
            return string.Create(CultureInfo.InvariantCulture, $"{kind} {BosVifFormats.Name(format)}");
        }
    }
}
