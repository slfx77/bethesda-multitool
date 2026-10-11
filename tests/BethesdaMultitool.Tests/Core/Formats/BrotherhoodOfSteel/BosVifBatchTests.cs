using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     Synthetic vectors for <see cref="BosVifBatch" /> (implementation plan S2): batches read by VU address from the
///     double buffer (docs/formats/bos-level-worlds.md 6.3), the two-tag NREG 4 program, a mid-stream FLUSH and DIRECT,
///     the object layout of spec 15.2, and every refusal. Each test carries the rival reading it rules out.
/// </summary>
public sealed class BosVifBatchTests
{
    private static readonly int[][] Positions = [[10, -20, 30], [-40, 50, -60], [70, 80, -90]];

    [Fact]
    public void TryRead_ReadsAWorldBatchByAddress()
    {
        var packet = new BosVifPacketBuilder().Prologue().WorldBatch(FourSlotBatch(70)).Build();

        var batch = Assert.Single(ReadWorld(packet, BosVifRow.Zero));

        Assert.Equal((0, 70, 3), (batch.Index, batch.Program, batch.PoolCount));
        Assert.True(batch.PositionsOffsetMode);
        Assert.Equal([new BosVifInt3(10, -20, 30), new BosVifInt3(-40, 50, -60), new BosVifInt3(70, 80, -90)],
            batch.Positions);
        Assert.Equal(Enumerable.Repeat(new BosVifInt3(0, 0, 127), 3), batch.Normals);

        // n + 2 triples, the program's two fill entries first; one extra copy; no weights or shell normals.
        Assert.Equal(
            [new BosStripTriple(3, 0, 3), new BosStripTriple(3, 0, 3), new BosStripTriple(0, 0, 0),
                new BosStripTriple(3, 3, 3), new BosStripTriple(6, 6, 6)], batch.Triples);
        Assert.Equal([new BosStripCopyPair(0, 9, 6, 6)], batch.ExtraCopies);
        Assert.Empty(batch.Weights);
        Assert.Empty(batch.ShellNormals);

        // The one GIF tag: NLOOP 4, NREG 3 (UV, RGBAQ, XYZF2), PRIM 0x15C, PACKED, EOP and PRE set.
        var tag = Assert.Single(batch.GifTags);
        Assert.Equal((4, 3, 0x15C, 0, true, true), (tag.LoopCount, tag.RegisterCount, tag.Prim, tag.DataFormat,
            tag.EndOfPacket, tag.HasPrim));
        Assert.Equal([3, 1, 4], Enumerable.Range(0, 3).Select(tag.Register));
        Assert.Equal((4, 3), (batch.LoopCount, batch.RegisterCount));

        // Slot s's UV is the write landing on its first register: (16 s + 1, 32 s + 2), four writes, all on slots.
        Assert.Equal(Enumerable.Range(0, 4).Select(s => (BosVifUv?)new BosVifUv(16 * s + 1, 32 * s + 2)),
            batch.SlotUvs);
        Assert.Equal((4, 0), (batch.UvWrites, batch.UvWritesOutsideSlots));
    }

    [Fact]
    public void TryRead_PutsEachUvOnTheSlotItsWriteLandsOn()
    {
        // STCYCL 3, 1 strides the UV writes over the NREG 3 slots, so UV j is slot j's.
        var strided = Assert.Single(ReadWorld(SixSlotPacket(3), BosVifRow.Zero));
        Assert.Equal(Enumerable.Range(0, 6).Select(s => (BosVifUv?)new BosVifUv(s, 100 + s)), strided.SlotUvs);
        Assert.Equal((6, 0), (strided.UvWrites, strided.UvWritesOutsideSlots));

        // ⛔ Counterfactual: the same UVs unpacked with STCYCL 1, 1 land on consecutive qwords, so only writes 0 and 3
        // reach a slot's first register (slots 0 and 1) and the other four are counted, not assigned by order.
        var packed = Assert.Single(ReadWorld(SixSlotPacket(1), BosVifRow.Zero));
        Assert.Equal([new BosVifUv(0, 100), new BosVifUv(3, 103), null, null, null, null], packed.SlotUvs);
        Assert.Equal((6, 4), (packed.UvWrites, packed.UvWritesOutsideSlots));
    }

    [Fact]
    public void TryRead_TwoTagBatchUsesNreg4AddressingWithControlValues4kPlus1()
    {
        // Program 72: two NREG 4 tags; control values are 4 x slot + 1 and the UVs are written with STCYCL 4, 1.
        var packet = new BosVifPacketBuilder().WorldBatch(new BosVifTestBatch
        {
            Positions = [[0, 0, 0], [16, 0, 0], [0, 16, 0], [16, 16, 0]],
            Triples = [[1, 1, 1], [5, 5, 5], [9, 9, 9], [13, 13, 13]],
            Program = 72,
            Nloop = 4
        }).Build();

        var batch = Assert.Single(ReadWorld(packet, BosVifRow.Zero));

        Assert.Equal(2, batch.GifTags.Count);
        var (first, second) = (batch.GifTags[0], batch.GifTags[1]);
        Assert.Equal((4, 0x15C, 4), (first.RegisterCount, first.Prim, first.LoopCount));
        Assert.Equal([3, 0xF, 1, 4], Enumerable.Range(0, 4).Select(first.Register));
        Assert.Equal((4, 0x35C, 4), (second.RegisterCount, second.Prim, second.LoopCount));
        Assert.Equal([0xF, 3, 1, 4], Enumerable.Range(0, 4).Select(second.Register));
        Assert.Equal(new BosStripTriple(5, 0, 5), batch.Triples[0]);
        Assert.Equal((4, 0), (batch.UvWrites, batch.UvWritesOutsideSlots));

        var strip = BosStripAssembler.Assemble(batch);
        Assert.True(strip.FillsEverySlot);
        Assert.Equal([0, 1, 2, 3], strip.Slots.Select(s => s.PoolIndex));
        Assert.Equal(Enumerable.Range(0, 4).Select(s => (BosVifUv?)new BosVifUv(16 * s + 1, 32 * s + 2)),
            strip.Slots.Select(s => s.Uv));
        Assert.Equal([new BosStripTriangle(0, 1, 2), new BosStripTriangle(1, 2, 3)], strip.Triangles);

        // ⛔ Counterfactual: the same values read with NREG 3 name slots 0, 1, 3 and 4 (past NLOOP), leaving slot 2
        // undefined: the first tag's NREG, not the program's habit of 3, is what divides.
        var asThree = BosStripAssembler.Assemble(4, 3, batch.Triples, batch.ExtraCopies, batch.SlotUvs);
        Assert.False(asThree.FillsEverySlot);
        Assert.Equal([0, 1, BosStripSlot.Undefined, 2], asThree.Slots.Select(s => s.PoolIndex));
        Assert.Equal(3, asThree.OutOfRangeValues);
    }

    [Fact]
    public void TryRead_ReadsBothBatchesAcrossAMidStreamFlushAndDirect()
    {
        // Spec 6.2: a flag-0x10 packet ends a program-72 batch, then FLUSH, NOPs and a second DIRECT resetting the
        // render state, then program-70 batches.
        var second = new BosVifTestBatch
        {
            Positions = [[1, 2, 3], [4, 5, 6], [7, 8, 9]],
            Triples = [[0, 0, 0], [3, 3, 3], [6, 6, 6]],
            Nloop = 3,
            Uvs = [[7, 8], [9, 10], [11, 12]]
        };
        var resetState = BosVifPacketBuilder.AddressDataPayload(0x42, 2, 0x47, 0x587F4);
        var builder = new BosVifPacketBuilder().Prologue().WorldBatch(FourSlotBatch(72));
        var flushAt = builder.Position;
        var packet = builder.Flush().Direct(resetState).WorldBatch(second).Build();

        Assert.True(BosVifStream.TryRead(packet, BosVifRow.Zero, out var stream, out var error), error);
        Assert.True(BosVifBatch.TryRead(stream, BosVifLayout.World, out var batches, out error), error);

        Assert.Equal(2, batches.Count);
        Assert.Equal((72, 2), (batches[0].Program, batches[0].GifTags.Count));
        Assert.Equal((70, 1), (batches[1].Program, batches[1].GifTags.Count));
        Assert.Equal([new BosVifInt3(1, 2, 3), new BosVifInt3(4, 5, 6), new BosVifInt3(7, 8, 9)], batches[1].Positions);
        Assert.Equal([new BosVifUv(7, 8), new BosVifUv(9, 10), new BosVifUv(11, 12)], batches[1].SlotUvs);

        // The first batch keeps its own UVs: they were written after its MSCAL, before the FLUSH.
        Assert.Equal(Enumerable.Range(0, 4).Select(s => (BosVifUv?)new BosVifUv(16 * s + 1, 32 * s + 2)),
            batches[0].SlotUvs);
        Assert.Contains(stream.Commands, c => c.Offset == flushAt && c.Command == 0x11);
        Assert.Equal(2, stream.Directs.Count);
        var reset = stream.Directs[1];
        Assert.Equal((3, 12), (reset.Qwords, reset.Offset % 16));

        // ⛔ Counterfactual: the DIRECT's data is not VIF commands (walked as such it is refused at its second word),
        // and the same two batches without the FLUSH and DIRECT read the same, so neither carries VU data.
        Assert.False(BosVifStream.TryRead(packet.AsSpan(reset.DataOffset, reset.Length), BosVifRow.Zero, out _, out _));
        var bare = new BosVifPacketBuilder().Prologue().WorldBatch(FourSlotBatch(72)).WorldBatch(second).Build();
        var bareBatches = ReadWorld(bare, BosVifRow.Zero);
        Assert.Equal(batches[1].Triples, bareBatches[1].Triples);
        Assert.Equal(batches[1].SlotUvs, bareBatches[1].SlotUvs);
        Assert.Equal(batches[0].SlotUvs, bareBatches[0].SlotUvs);
    }

    [Fact]
    public void TryRead_ObjectLayoutShiftsExtrasAndTagsPastTheWeightsAndReadsShellNormalsAtTriple0Y()
    {
        var packet = ObjectPacket(66, 16);

        Assert.True(BosVifBatch.TryReadPacket(packet, BosVifRow.Zero, BosVifLayout.ObjectWithShellNormals,
            out var shelled, out var error), error);
        var batch = Assert.Single(shelled);

        // Spec 15.2: no STMOD (positions as stored), m = 2 weights at 3n + 2 = 11, the extra-copy head at 13 (k = 1),
        // the copy at 14, the tag at 15, and the shell normals at triple 0's y = 16.
        Assert.False(batch.PositionsOffsetMode);
        Assert.Equal([new BosVifWeightEntry(4, 200, 8, 55), new BosVifWeightEntry(255, 0, 255, 1)], batch.Weights);
        Assert.Equal([new BosStripCopyPair(0, 9, 6, 6)], batch.ExtraCopies);
        Assert.Equal((4, 3), (batch.LoopCount, batch.RegisterCount));
        Assert.Equal([new BosVifInt3(0, 0, 100), new BosVifInt3(0, 100, 0), new BosVifInt3(100, 0, 0)],
            batch.ShellNormals);
        Assert.True(BosStripAssembler.Assemble(batch).FillsEverySlot);

        // Without flag 0x20 the shell normals are not read; the rest is the same.
        Assert.True(BosVifBatch.TryReadPacket(packet, BosVifRow.Zero, BosVifLayout.Object, out var plain, out error),
            error);
        Assert.Empty(Assert.Single(plain).ShellNormals);
        Assert.Equal(batch.ExtraCopies, plain[0].ExtraCopies);

        // ⛔ Counterfactuals: the world layout (no weights) finds a weight where the extra-copy head should be; and
        // asking for shell normals where triple 0's y is 0 finds the positions there.
        Assert.False(BosVifBatch.TryReadPacket(ObjectPacket(70, 16), BosVifRow.Zero, BosVifLayout.World, out _,
            out var world));
        Assert.Contains("extra-copy head at VU 11 were written by an unsigned V4-8 UNPACK", world,
            StringComparison.Ordinal);
        Assert.False(BosVifBatch.TryReadPacket(ObjectPacket(66, 0), BosVifRow.Zero,
            BosVifLayout.ObjectWithShellNormals, out _, out var noShell));
        Assert.Contains("shell normals at VU 0 were written by a signed V3-16 UNPACK", noShell,
            StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("input past the area", "the UNPACK at packet offset 0x4 writes VU 0x80, past the 128-qword input area")]
    [InlineData("never written", "positions at VU 2 were never written in this batch")]
    [InlineData("wrong format", "normals at VU 3 were written by a signed V3-16 UNPACK")]
    [InlineData("program", "a world batch runs program 70 or 72")]
    [InlineData("output first", "writes the output area (VU 0x81) before any MSCAL")]
    [InlineData("input last", "writes input after the last MSCAL")]
    [InlineData("past the half", "84 output slots of 3 registers run past the 379-qword output half")]
    [InlineData("output format", "is V4-16; a batch's only output write is its unsigned V2-16 UVs")]
    [InlineData("uv outside", "lands at VU 0x180, outside the output slots")]
    public void TryRead_RefusesABatchNoProgramCouldRun(string fault, string expected)
    {
        var b = new BosVifPacketBuilder();
        switch (fault)
        {
            case "input past the area":
                b.ITop(3)
                    .Unpack(BosVifFormat.V4By32, true, 0x7E, [[1, 2, 3, 4], [1, 2, 3, 4], [1, 2, 3, 4], [1, 2, 3, 4]])
                    .MsCal(70);
                break;
            case "never written":
                b.ITop(3).StMod(1).Unpack(BosVifFormat.V3By16, false, 0, Positions[..2]).MsCal(70);
                break;
            case "wrong format":
                b.ITop(3)
                    .Unpack(BosVifFormat.V3By16, false, 0, Positions)
                    .Unpack(BosVifFormat.V3By16, false, 3, Positions)
                    .MsCal(70);
                break;
            case "program":
                b.WorldBatch(FourSlotBatch(66));
                break;
            case "output first":
                b.Unpack(BosVifFormat.V2By16, true, 0x81, [[1, 2]]).WorldBatch(FourSlotBatch(70));
                break;
            case "input last":
                b.WorldBatch(FourSlotBatch(70)).Unpack(BosVifFormat.V3By16, false, 0, Positions[..1]);
                break;
            case "past the half":
                b.WorldBatch(ThreeVertexBatch(84));
                break;
            case "output format":
                b.WorldBatch(FourSlotBatch(70)).Unpack(BosVifFormat.V4By16, true, 0x81, [[1, 2, 3, 4]]);
                break;
            default:
                b.WorldBatch(FourSlotBatch(70)).StCycl(255, 1)
                    .Unpack(BosVifFormat.V2By16, true, 0x81, [[1, 2], [3, 4]]);
                break;
        }

        Assert.False(BosVifBatch.TryReadPacket(b.Build(), BosVifRow.Zero, BosVifLayout.World, out _, out var error));
        Assert.Contains(expected, error, StringComparison.Ordinal);

        // Control: the well-formed batch, and NLOOP 83 (whose last slot ends at 0x17A, inside the half), are read.
        Assert.Single(ReadWorld(new BosVifPacketBuilder().WorldBatch(FourSlotBatch(70)).Build(), BosVifRow.Zero));
        var widest = new BosVifPacketBuilder().WorldBatch(ThreeVertexBatch(83)).Build();
        Assert.Equal(83, Assert.Single(ReadWorld(widest, BosVifRow.Zero)).SlotUvs.Count);
    }

    /// <summary>
    ///     n = 3, NLOOP 4, an extra copy putting pool vertex 0 into slot 3: (0, 9, 6, 6) under NREG 3, and the program-72
    ///     form with values 4 x slot + 1 under NREG 4.
    /// </summary>
    private static BosVifTestBatch FourSlotBatch(int program)
    {
        return new BosVifTestBatch
        {
            Positions = Positions,
            Triples = program == 72 ? [[1, 1, 1], [5, 5, 5], [9, 9, 9]] : [[0, 0, 0], [3, 3, 3], [6, 6, 6]],
            ExtraCopies = program == 72 ? [[1, 13, 9, 9]] : [[0, 9, 6, 6]],
            Program = program,
            Nloop = 4
        };
    }

    /// <summary>n = 3 placed in slots 0, 1 and 2, with <paramref name="loops" /> output slots.</summary>
    private static BosVifTestBatch ThreeVertexBatch(int loops)
    {
        return new BosVifTestBatch { Positions = Positions, Triples = [[0, 0, 0], [3, 3, 3], [6, 6, 6]], Nloop = loops };
    }

    /// <summary>A three-vertex, six-slot world batch, its UVs unpacked under STCYCL <paramref name="stride" />, 1.</summary>
    private static byte[] SixSlotPacket(int stride)
    {
        int[][] uvs = [[0, 100], [1, 101], [2, 102], [3, 103], [4, 104], [5, 105]];
        var b = new BosVifPacketBuilder()
            .ITop(3).StMod(1)
            .Unpack(BosVifFormat.V3By16, false, 0, Positions)
            .StMod(0)
            .Unpack(BosVifFormat.V3By8, false, 3, [[0, 0, 127], [0, 0, 127], [0, 0, 127]])
            .Unpack(BosVifFormat.V3By16, true, 6, [[3, 0, 3], [3, 0, 3], [0, 0, 0], [3, 3, 3], [6, 6, 6]])
            .Unpack(BosVifFormat.V4By16, true, 11, [[2, 0, 0, 0], [0, 9, 3, 12], [6, 15, 6, 6]])
            .Unpack(BosVifFormat.V4By32, true, 14, [BosVifPacketBuilder.GifTag(6, 3, 0x15C, 0x413)])
            .MsCal(70)
            .StCycl(stride, 1)
            .Unpack(BosVifFormat.V2By16, true, BosVifBatch.OutputBase, uvs)
            .StCycl(1, 1);
        return b.Build();
    }

    /// <summary>
    ///     A spec 15.2 object batch: n = 3 at 0, normals at 3, triples at 6 (triple 0's y = <paramref name="shellAt" />),
    ///     two V4-8 weights at 11, the extra-copy head (k = 1) at 13 and its copy at 14, the tag at 15, three V3-8 shell
    ///     normals at 16, then MSCAL <paramref name="program" /> and four UVs.
    /// </summary>
    private static byte[] ObjectPacket(int program, int shellAt)
    {
        return new BosVifPacketBuilder()
            .ITop(3)
            .Unpack(BosVifFormat.V3By16, false, 0, Positions)
            .Unpack(BosVifFormat.V3By8, false, 3, [[0, 0, 127], [0, 0, 127], [0, 0, 127]])
            .Unpack(BosVifFormat.V3By16, true, 6, [[3, shellAt, 3], [3, 0, 3], [0, 0, 0], [3, 3, 3], [6, 6, 6]])
            .Unpack(BosVifFormat.V4By8, true, 11, [[4, 200, 8, 55], [255, 0, 255, 1]])
            .Unpack(BosVifFormat.V4By16, true, 13, [[1, 0, 0, 0], [0, 9, 6, 6]])
            .Unpack(BosVifFormat.V4By32, true, 15, [BosVifPacketBuilder.GifTag(4, 3, 0x15C, 0x413)])
            .Unpack(BosVifFormat.V3By8, false, 16, [[0, 0, 100], [0, 100, 0], [100, 0, 0]])
            .MsCal(program)
            .StCycl(3, 1)
            .Unpack(BosVifFormat.V2By16, true, BosVifBatch.OutputBase, [[0, 0], [1, 1], [2, 2], [3, 3]])
            .StCycl(1, 1)
            .Build();
    }

    private static IReadOnlyList<BosVifBatch> ReadWorld(byte[] packet, BosVifRow row)
    {
        Assert.True(BosVifBatch.TryReadPacket(packet, row, BosVifLayout.World, out var batches, out var error), error);
        return batches;
    }
}
