using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

namespace BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     Builds synthetic VIF1 packets from the public VIF1 layout (a VIFcode is IMMEDIATE bits 0..15, NUM bits 16..23,
///     CMD bits 24..30; an UNPACK's CMD is 0x60 | vn &lt;&lt; 2 | vl, its IMMEDIATE ADDR bits 0..9, USN bit 14, FLG bit
///     15) and the batch grammar of docs/formats/bos-level-worlds.md section 6.3. Every byte is written here from those
///     layouts, never read back from the code under test.
/// </summary>
internal sealed class BosVifPacketBuilder
{
    /// <summary>The default vertex normal, straight up (+Z), shared by every vertex a batch leaves unspecified.</summary>
    private static readonly int[] UpNormal = [0, 0, 127];

    private readonly List<byte> _bytes = [];

    /// <summary>Bytes written so far.</summary>
    public int Position => _bytes.Count;

    /// <summary>A raw 32-bit word.</summary>
    public BosVifPacketBuilder Word(uint word)
    {
        _bytes.Add((byte)word);
        _bytes.Add((byte)(word >> 8));
        _bytes.Add((byte)(word >> 16));
        _bytes.Add((byte)(word >> 24));
        return this;
    }

    /// <summary>A VIFcode.</summary>
    public BosVifPacketBuilder Code(int command, int num, int immediate)
    {
        return Word(((uint)command << 24) | ((uint)num << 16) | (uint)(immediate & 0xFFFF));
    }

    /// <summary>NOP.</summary>
    public BosVifPacketBuilder Nop()
    {
        return Code(0x00, 0, 0);
    }

    /// <summary>STCYCL CL, WL.</summary>
    public BosVifPacketBuilder StCycl(int cycleLength, int writeLength)
    {
        return Code(0x01, 0, cycleLength | (writeLength << 8));
    }

    /// <summary>ITOP n.</summary>
    public BosVifPacketBuilder ITop(int poolCount)
    {
        return Code(0x04, 0, poolCount);
    }

    /// <summary>STMOD mode.</summary>
    public BosVifPacketBuilder StMod(int mode)
    {
        return Code(0x05, 0, mode);
    }

    /// <summary>FLUSH.</summary>
    public BosVifPacketBuilder Flush()
    {
        return Code(0x11, 0, 0);
    }

    /// <summary>MSCAL address.</summary>
    public BosVifPacketBuilder MsCal(int address)
    {
        return Code(0x14, 0, address);
    }

    /// <summary>NOPs up to the last word of a qword, then DIRECT with <paramref name="payload" /> (whole qwords).</summary>
    public BosVifPacketBuilder Direct(byte[] payload)
    {
        while (Position % 16 != 12)
        {
            Nop();
        }

        Code(0x50, 0, payload.Length / 16);
        _bytes.AddRange(payload);
        return this;
    }

    /// <summary>An UNPACK with FLG set, its vectors packed at the format's width and padded to a word.</summary>
    public BosVifPacketBuilder Unpack(BosVifFormat format, bool unsigned, int address, IReadOnlyList<int[]> vectors)
    {
        var (shape, components, bits) = format switch
        {
            BosVifFormat.V2By16 => (0x5, 2, 16),
            BosVifFormat.V3By8 => (0xA, 3, 8),
            BosVifFormat.V3By16 => (0x9, 3, 16),
            BosVifFormat.V4By8 => (0xE, 4, 8),
            BosVifFormat.V4By16 => (0xD, 4, 16),
            _ => (0xC, 4, 32)
        };
        Code(0x60 | shape, vectors.Count & 0xFF, address | (unsigned ? 0x4000 : 0) | 0x8000);
        var data = new List<byte>();
        foreach (var vector in vectors)
        {
            for (var c = 0; c < components; c++)
            {
                var value = vector[c];
                if (bits == 8)
                {
                    data.Add(unchecked((byte)value));
                }
                else if (bits == 16)
                {
                    data.Add(unchecked((byte)value));
                    data.Add(unchecked((byte)(value >> 8)));
                }
                else
                {
                    var word = new byte[4];
                    BinaryPrimitives.WriteInt32LittleEndian(word, value);
                    data.AddRange(word);
                }
            }
        }

        while (data.Count % 4 != 0)
        {
            data.Add(0);
        }

        _bytes.AddRange(data);
        return this;
    }

    /// <summary>One world batch in the spec 6.3 grammar, from ITOP to the closing STCYCL 1, 1.</summary>
    public BosVifPacketBuilder WorldBatch(BosVifTestBatch batch)
    {
        var n = batch.Positions.Count;
        var twoTags = batch.Program == 72;
        var nreg = twoTags ? 4 : 3;
        var fill = twoTags ? new[] { 5, 0, 5 } : new[] { 3, 0, 3 };
        var triples = new List<int[]> { fill, fill };
        triples.AddRange(batch.Triples);
        var extras = new List<int[]> { new[] { batch.ExtraCopies.Count, 0, 0, 0 } };
        extras.AddRange(batch.ExtraCopies);
        var tags = twoTags
            ? new List<int[]> { GifTag(batch.Nloop, 4, 0x15C, 0x41F3), GifTag(batch.Nloop, 4, 0x35C, 0x413F) }
            : new List<int[]> { GifTag(batch.Nloop, 3, 0x15C, 0x413) };
        var normals = batch.Normals ?? Enumerable.Repeat(UpNormal, n).ToList();
        var uvs = batch.Uvs ?? Enumerable.Range(0, batch.Nloop).Select(s => new[] { 16 * s + 1, 32 * s + 2 }).ToList();

        ITop(n);
        StMod(1);
        Unpack(BosVifFormat.V3By16, false, 0, batch.Positions);
        StMod(0);
        Unpack(BosVifFormat.V3By8, false, n, normals);
        Unpack(BosVifFormat.V3By16, true, 2 * n, triples);
        Unpack(BosVifFormat.V4By16, true, 3 * n + 2, extras);
        Unpack(BosVifFormat.V4By32, true, 3 * n + 3 + batch.ExtraCopies.Count, tags);
        MsCal(batch.Program);
        StCycl(nreg, 1);
        Unpack(BosVifFormat.V2By16, true, BosVifBatch.OutputBase, uvs);
        return StCycl(1, 1);
    }

    /// <summary>The prologue every retail packet opens with (spec 6.2): three NOPs and a DIRECT of one A+D tag.</summary>
    public BosVifPacketBuilder Prologue()
    {
        return Nop().Nop().Nop().Direct(AddressDataPayload(0x42, 2, 0x47, 0x587F4));
    }

    /// <summary>NOPs to a whole qword, then the packet bytes.</summary>
    public byte[] Build()
    {
        while (Position % 16 != 0)
        {
            Nop();
        }

        return [.. _bytes];
    }

    /// <summary>
    ///     A GIF tag as four u32 words (public GS layout): NLOOP with EOP set, PRE set, PRIM, FLG 0 (PACKED), NREG, and
    ///     REGS in the third word.
    /// </summary>
    public static int[] GifTag(int nloop, int nreg, int prim, int regs)
    {
        return
        [
            nloop | (1 << 15),
            (1 << 14) | (prim << 15) | (nreg << 28),
            regs,
            0
        ];
    }

    /// <summary>
    ///     An A+D GIF packet setting two registers: a tag with NLOOP 2, NREG 1, REGS 0xE, then two (value, register)
    ///     qwords. Walked as VIFcodes it does not survive: its first word (0x00008002) reads as a NOP, but its second
    ///     (0x10000000, the tag's NREG 1) reads as CMD 0x10, which no packet uses, so DIRECT data must be skipped.
    /// </summary>
    public static byte[] AddressDataPayload(int firstRegister, long firstValue, int secondRegister, long secondValue)
    {
        var payload = new byte[48];
        BinaryPrimitives.WriteUInt64LittleEndian(payload, 2 | (1UL << 15) | (1UL << 60));
        BinaryPrimitives.WriteUInt64LittleEndian(payload.AsSpan(8), 0xE);
        BinaryPrimitives.WriteInt64LittleEndian(payload.AsSpan(16), firstValue);
        BinaryPrimitives.WriteInt64LittleEndian(payload.AsSpan(24), firstRegister);
        BinaryPrimitives.WriteInt64LittleEndian(payload.AsSpan(32), secondValue);
        BinaryPrimitives.WriteInt64LittleEndian(payload.AsSpan(40), secondRegister);
        return payload;
    }
}

/// <summary>One world batch for <see cref="BosVifPacketBuilder.WorldBatch" />: the parts spec 6.3 lists.</summary>
internal sealed class BosVifTestBatch
{
    /// <summary>The n pool positions (stored, quarter units).</summary>
    public required IReadOnlyList<int[]> Positions { get; init; }

    /// <summary>The n normals; (0, 0, 127) each when null.</summary>
    public IReadOnlyList<int[]>? Normals { get; init; }

    /// <summary>The n real triples; the builder writes the program's two fill entries before them.</summary>
    public required IReadOnlyList<int[]> Triples { get; init; }

    /// <summary>The extra-copy qwords.</summary>
    public IReadOnlyList<int[]> ExtraCopies { get; init; } = [];

    /// <summary>70 (one NREG 3 tag) or 72 (two NREG 4 tags).</summary>
    public int Program { get; init; } = 70;

    /// <summary>NLOOP, the output slots.</summary>
    public required int Nloop { get; init; }

    /// <summary>The NLOOP UVs; (16 s + 1, 32 s + 2) for slot s when null.</summary>
    public IReadOnlyList<int[]>? Uvs { get; init; }
}
