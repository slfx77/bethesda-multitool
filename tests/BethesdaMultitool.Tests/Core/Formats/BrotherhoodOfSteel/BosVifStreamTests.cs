using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     Synthetic vectors for <see cref="BosVifStream" /> (implementation plan S2): the VIF1 walk, offset mode, the
///     skipping write, USN, NUM 0, DIRECT and every refusal with its offset. Each packet is built by
///     <see cref="BosVifPacketBuilder" /> from the public VIF1 layout; each test carries the rival reading it rules out.
/// </summary>
public sealed class BosVifStreamTests
{
    private static readonly BosVifRow ElementRow = new(100, -200, 300, 7);

    private static readonly int[][] StoredPositions = [[10, -20, 30], [-40, 50, -60], [70, 80, -90]];

    private static readonly int[][] StoredNormals = [[0, 0, 127], [127, 0, 0], [0, -127, 0]];

    private static readonly int[] RepeatedV4By8 = [1, 2, 3, 4];

    [Fact]
    public void TryRead_WalksTheSpecsPrologueAndBatchKeepingEveryOffset()
    {
        var packet = new BosVifPacketBuilder().Prologue().WorldBatch(ThreeVertexBatch()).Build();

        Assert.True(BosVifStream.TryRead(packet, BosVifRow.Zero, out var stream, out var error), error);

        // Spec 6.2: three NOPs, then a DIRECT in the last word of the first qword moving one A+D packet (3 qwords).
        Assert.Equal([0x00, 0x00, 0x00, 0x50], stream.Commands.Take(4).Select(c => c.Command));
        var direct = Assert.Single(stream.Directs);
        Assert.Equal(new BosVifDirect(12, 16, 3), direct);

        // The batch follows at 64: ITOP 3, STMOD 1, then the positions UNPACK (V3-16, 3 x 6 = 18 bytes, padded to 20).
        Assert.Equal(new BosVifCommand(64, 0x04, 0, 3), stream.Commands[4]);
        Assert.Equal(new BosVifCommand(68, 0x05, 0, 1), stream.Commands[5]);
        var positions = stream.Unpacks[0];
        Assert.Equal((72, 76, 20), (positions.Offset, positions.DataOffset, positions.DataLength));
        Assert.Equal((BosVifFormat.V3By16, true, 0, 3), (positions.Format, positions.IsSigned, positions.Address,
            positions.Count));

        // Six UNPACKs, one MSCAL (70, handing the program n = 3), and the walk ends exactly at the packet's end.
        Assert.Equal(6, stream.Unpacks.Count);
        Assert.Equal([new BosVifProgramStart(stream.Programs[0].Offset, 70, 3)], stream.Programs);
        Assert.Equal(packet.Length, stream.Length);
    }

    [Fact]
    public void TryRead_AddsTheRowToThePositionsOnlyBecauseOnlyTheyRunInOffsetMode()
    {
        var packet = new BosVifPacketBuilder().WorldBatch(ThreeVertexBatch()).Build();

        Assert.True(BosVifStream.TryRead(packet, ElementRow, out var stream, out var error), error);

        // STMOD 1 before the positions: v + p on x, y, z (the row's w is never added to three-component data).
        var positions = stream.Unpacks[0];
        Assert.True(positions.OffsetMode);
        Assert.Equal(
            [
                new BosVifVector(110, -220, 330, 0), new BosVifVector(60, -150, 240, 0),
                new BosVifVector(170, -120, 210, 0)
            ],
            positions.Vectors);

        // STMOD 0 before the normals, so they and everything after them are as stored.
        var normals = stream.Unpacks[1];
        Assert.False(normals.OffsetMode);
        Assert.Equal(StoredNormals.Select(n => new BosVifVector(n[0], n[1], n[2], 0)), normals.Vectors);
        Assert.All(stream.Unpacks.Skip(1), u => Assert.False(u.OffsetMode));

        // ⛔ Counterfactual: the same packet read with a zero row gives the stored positions, so the row is the only
        // difference; and a packet whose STMOD 0 comes AFTER the normals adds the row to the normals too, so the reader
        // follows the mode register at each UNPACK rather than adding the row to "the positions" by role.
        Assert.True(BosVifStream.TryRead(packet, BosVifRow.Zero, out var stored, out _));
        Assert.Equal(StoredPositions.Select(v => new BosVifVector(v[0], v[1], v[2], 0)), stored.Unpacks[0].Vectors);
        var late = new BosVifPacketBuilder()
            .ITop(3).StMod(1)
            .Unpack(BosVifFormat.V3By16, false, 0, StoredPositions)
            .Unpack(BosVifFormat.V3By8, false, 3, StoredNormals)
            .StMod(0)
            .Build();
        Assert.True(BosVifStream.TryRead(late, ElementRow, out var lateStream, out _));
        Assert.Equal(new BosVifVector(100, -200, 427, 0), lateStream.Unpacks[1].Vectors[0]);
    }

    [Fact]
    public void WriteAddress_SkipsCyclePositionsAsStcyclSays()
    {
        // Spec 6.3 step h: STCYCL NREG, 1 puts UV j at 129 + NREG x j, one per output slot.
        var packet = new BosVifPacketBuilder()
            .StCycl(3, 1).Unpack(BosVifFormat.V2By16, true, 0x81, [[1, 2], [3, 4], [5, 6]])
            .StCycl(4, 2).Unpack(BosVifFormat.V2By16, true, 0x81, [[1, 2], [3, 4], [5, 6]])
            .Build();

        Assert.True(BosVifStream.TryRead(packet, BosVifRow.Zero, out var stream, out var error), error);

        Assert.Equal([129, 132, 135], Enumerable.Range(0, 3).Select(stream.Unpacks[0].WriteAddress));
        Assert.Equal((3, 1, 136), (stream.Unpacks[0].CycleLength, stream.Unpacks[0].WriteLength,
            stream.Unpacks[0].EndAddress));

        // WL 2 of CL 4 writes two, skips two: 129, 130, then 133.
        Assert.Equal([129, 130, 133], Enumerable.Range(0, 3).Select(stream.Unpacks[1].WriteAddress));

        // ⛔ Counterfactual: a reader that ignores STCYCL writes 129, 130, 131 for the first UNPACK.
        Assert.NotEqual([129, 130, 131], Enumerable.Range(0, 3).Select(stream.Unpacks[0].WriteAddress));
    }

    [Fact]
    public void TryRead_ExtendsByUsnAndReadsNumZeroAs256()
    {
        var packet = new BosVifPacketBuilder()
            .Unpack(BosVifFormat.V3By8, false, 0, [[-1, 127, -128]])
            .Unpack(BosVifFormat.V3By8, true, 0, [[-1, 127, -128]])
            .Unpack(BosVifFormat.V2By16, false, 0, [[-1, 0x7FFF]])
            .Unpack(BosVifFormat.V2By16, true, 0, [[-1, 0x7FFF]])
            .Unpack(BosVifFormat.V4By8, true, 0, Enumerable.Repeat(RepeatedV4By8, 256).ToList())
            .Build();

        Assert.True(BosVifStream.TryRead(packet, BosVifRow.Zero, out var stream, out var error), error);

        // USN clear sign-extends, set zero-extends: the same bytes 0xFF 0x7F 0x80 and 0xFFFF 0x7FFF.
        Assert.Equal(new BosVifVector(-1, 127, -128, 0), stream.Unpacks[0].Vectors[0]);
        Assert.Equal(new BosVifVector(255, 127, 128, 0), stream.Unpacks[1].Vectors[0]);
        Assert.Equal(new BosVifVector(-1, 0x7FFF, 0, 0), stream.Unpacks[2].Vectors[0]);
        Assert.Equal(new BosVifVector(0xFFFF, 0x7FFF, 0, 0), stream.Unpacks[3].Vectors[0]);

        // NUM 0 is 256 vectors: 1,024 bytes of V4-8, and the walk resumes right after them: the five UNPACKs end at
        // 1,060, so three padding NOPs follow and nothing inside the data is read as a command.
        var many = stream.Unpacks[4];
        Assert.Equal((256, 1024, 36), (many.Count, many.DataLength, many.DataOffset));
        Assert.Equal(8, stream.Commands.Count);
        Assert.Equal([1060, 1064, 1068], stream.Commands.Skip(5).Select(c => c.Offset));
    }

    [Fact]
    public void TryRead_SkipsDirectDataThatWouldNotWalkAsCommands()
    {
        var payload = BosVifPacketBuilder.AddressDataPayload(0x42, 0x2A, 0x47, 0x587F4);
        var packet = new BosVifPacketBuilder().Flush().Direct(payload).Build();

        Assert.True(BosVifStream.TryRead(packet, BosVifRow.Zero, out var stream, out var error), error);

        var direct = Assert.Single(stream.Directs);
        Assert.Equal((12, 16, 3, 48), (direct.Offset, direct.DataOffset, direct.Qwords, direct.Length));
        Assert.Equal([0x11, 0x00, 0x00, 0x50], stream.Commands.Select(c => c.Command));

        // ⛔ Counterfactual: walking the DIRECT data as VIFcodes is refused at its second word (CMD 0x10).
        Assert.False(BosVifStream.TryRead(packet.AsSpan(16, 48), BosVifRow.Zero, out _, out var misread));
        Assert.Contains("offset 0x4: command 0x10", misread, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("unknown", "offset 0x4: command 0x30")]
    [InlineData("interrupt", "offset 0x4: VIFcode 0x80000000 sets the interrupt bit")]
    [InlineData("mask", "offset 0x4: UNPACK 0x79 sets the mask bit")]
    [InlineData("format", "offset 0x4: UNPACK 0x6F has a format")]
    [InlineData("flg", "offset 0x4: UNPACK without FLG")]
    [InlineData("short unpack", "offset 0x4: UNPACK V4-32 of 2 needs 32 bytes")]
    [InlineData("direct alignment", "offset 0x4: DIRECT is not the last word of a qword")]
    [InlineData("direct length", "offset 0xC: DIRECT moves 2 qwords")]
    [InlineData("filling write", "offset 0x4: STCYCL 1, 2 is not a skipping write")]
    [InlineData("cycle zero", "offset 0x4: STCYCL 0, 0 is not a skipping write")]
    [InlineData("difference mode", "offset 0x4: STMOD 2 is not normal (0) or offset (1) mode")]
    [InlineData("mscal first", "offset 0x4: MSCAL 70 starts a program before any ITOP")]
    public void TryRead_RefusesWhatNoPacketDoesNamingItsOffset(string fault, string expected)
    {
        // Every faulty code sits at offset 4, after one NOP (DIRECT length: at 12, its data qword-aligned at 16).
        var b = new BosVifPacketBuilder().Nop();
        switch (fault)
        {
            case "unknown":
                b.Code(0x30, 0, 0);
                break;
            case "interrupt":
                b.Word(0x80000000);
                break;
            case "mask":
                b.Code(0x79, 1, 0x8000).Word(0);
                break;
            case "format":
                b.Code(0x6F, 1, 0x8000).Word(0);
                break;
            case "flg":
                b.Code(0x69, 1, 0).Word(0).Word(0);
                break;
            case "short unpack":
                b.Code(0x6C, 2, 0x8000);
                break;
            case "direct alignment":
                b.Code(0x50, 0, 1);
                break;
            case "direct length":
                b.Nop().Nop().Code(0x50, 0, 2).Word(0).Word(0).Word(0).Word(0);
                break;
            case "filling write":
                b.StCycl(1, 2);
                break;
            case "cycle zero":
                b.StCycl(0, 0);
                break;
            case "difference mode":
                b.StMod(2);
                break;
            default:
                b.MsCal(70);
                break;
        }

        var packet = b.Build();
        Assert.False(BosVifStream.TryRead(packet, BosVifRow.Zero, out _, out var error));
        Assert.Contains(expected, error, StringComparison.Ordinal);

        // Control: the same packet without the faulty code (NOPs only) walks.
        Assert.True(BosVifStream.TryRead(new byte[packet.Length], BosVifRow.Zero, out _, out var none), none);
    }

    [Fact]
    public void TryRead_RefusesAPacketThatIsNotWholeQwordsOrPastTheDmaLimit()
    {
        Assert.False(BosVifStream.TryRead(new byte[20], BosVifRow.Zero, out _, out var ragged));
        Assert.Contains("not whole qwords", ragged, StringComparison.Ordinal);

        Assert.False(BosVifStream.TryRead(new byte[BosVifStream.MaxPacketLength + 16], BosVifRow.Zero, out _,
            out var huge));
        Assert.Contains("DMA REF limit", huge, StringComparison.Ordinal);

        // Control: the largest packet a DMA REF moves walks (65,535 qwords of NOPs).
        Assert.True(BosVifStream.TryRead(new byte[BosVifStream.MaxPacketLength], BosVifRow.Zero, out var largest,
            out var none), none);
        Assert.Equal(BosVifStream.MaxPacketLength / 4, largest.Commands.Count);
    }

    [Fact]
    public void TryRead_IgnoresFieldsTheHardwareIgnores()
    {
        // NUM on a NOP, ITOP bits 10..15, STMOD bits 2..15 and UNPACK IMMEDIATE bits 10..13 change nothing.
        var packet = new BosVifPacketBuilder()
            .Code(0x00, 0x7F, 0x1234)
            .Code(0x04, 0, 0xFC03)
            .Code(0x05, 0, 0xFFFD)
            .Code(0x6A, 1, 0x8000 | 0x3C00 | 5).Word(0x00030201)
            .Build();

        Assert.True(BosVifStream.TryRead(packet, BosVifRow.Zero, out var stream, out var error), error);

        var unpack = Assert.Single(stream.Unpacks);
        Assert.Equal((5, true, new BosVifVector(1, 2, 3, 0)), (unpack.Address, unpack.OffsetMode, unpack.Vectors[0]));
    }

    private static BosVifTestBatch ThreeVertexBatch()
    {
        return new BosVifTestBatch
        {
            Positions = StoredPositions,
            Normals = StoredNormals,
            Triples = [[0, 0, 0], [3, 3, 3], [6, 6, 6]],
            Nloop = 3
        };
    }
}
