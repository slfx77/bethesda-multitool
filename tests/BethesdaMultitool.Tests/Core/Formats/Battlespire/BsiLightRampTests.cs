using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.Battlespire;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Battlespire;

/// <summary>
///     The <c>HTBL</c> light ramp on a synthetic BSI whose table is built the way the retail ones are (GAME.EXE reverse
///     engineering and its verification, 2026-10-08): 32 rows of 128 x555 words, row <c>r</c> channel <c>c</c> =
///     <c>floor(H_c x (r + 1) / 32)</c> with <c>H = HICL &gt;&gt; 1</c>, so row 31 is the HICL shifted right one bit.
///     The 2026-09-06 "16 tables of 256 colours" reading of the same bytes is scored as the near miss, and so are the
///     ramp formulas and the light shift the verifier ruled out.
/// </summary>
public class BsiLightRampTests
{
    /// <summary>The fixture's 128 distinct x555 colours: red k mod 32, green (7k + 3) mod 32, blue (k / 4 + 5) mod 32.</summary>
    private static ushort Colour(int k)
    {
        return (ushort)(((k & 31) << 10) | (((k * 7 + 3) & 31) << 5) | ((k / 4 + 5) & 31));
    }

    /// <summary>Row <paramref name="row" /> of the true rule: each channel times (row + 1), divided by 32, floored.</summary>
    private static ushort RampOf(ushort colour, int row)
    {
        return Channels(colour, c => c * (row + 1) / 32);
    }

    private static ushort Channels(ushort colour, Func<int, int> map)
    {
        return (ushort)((map((colour >> 10) & 31) << 10) | (map((colour >> 5) & 31) << 5) | map(colour & 31));
    }

    /// <summary>The HICL as stored: each x555 colour shifted left one bit, little-endian.</summary>
    private static byte[] HighColorChunk()
    {
        var chunk = new byte[BsiFile.HighColorLength];
        for (var k = 0; k < 128; k++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(chunk.AsSpan(k * 2), (ushort)(Colour(k) << 1));
        }

        return chunk;
    }

    /// <summary>The HTBL as GAME.EXE reads it: 32 rows x 128 words, row-major, little-endian.</summary>
    private static byte[] LightRampChunk()
    {
        var chunk = new byte[8192];
        for (var row = 0; row < 32; row++)
        {
            for (var k = 0; k < 128; k++)
            {
                BinaryPrimitives.WriteUInt16LittleEndian(chunk.AsSpan((row * 128 + k) * 2), RampOf(Colour(k), row));
            }
        }

        return chunk;
    }

    private static byte[] Chunk(string tag, params byte[] payload)
    {
        var header = new byte[8];
        Encoding.ASCII.GetBytes(tag.PadRight(4)).CopyTo(header, 0);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(4), (uint)payload.Length);
        return [.. header, .. payload];
    }

    private static byte[] BuildBsi(byte[]? lightRamp)
    {
        var header = new byte[26];
        BinaryPrimitives.WriteInt16LittleEndian(header.AsSpan(4), 4);
        BinaryPrimitives.WriteInt16LittleEndian(header.AsSpan(6), 1);
        BinaryPrimitives.WriteInt16LittleEndian(header.AsSpan(14), 1);
        byte[] ramp = lightRamp is null ? [] : Chunk("HTBL", lightRamp);
        return
        [
            .. Chunk("BSIF"),
            .. Chunk("IFHD", new byte[44]),
            .. Chunk("BHDR", header),
            .. Chunk("HICL", HighColorChunk()),
            .. ramp,
            .. Chunk("CMAP", new byte[768]),
            .. Chunk("DATA", 0, 2, 128, 254),
            .. Chunk("END ")
        ];
    }

    private static BsiLightRamp ReadRamp()
    {
        var image = Assert.Single(BsiFile.Parse(BuildBsi(LightRampChunk()), "WALL35.BSI").Images);
        var ramp = image.ReadLightRamp();
        Assert.NotNull(ramp);
        return ramp;
    }

    [Fact]
    public void ReadLightRamp_Exposes32RowsOf128Words_WhoseLastRowIsTheHiclShiftedRight()
    {
        Assert.Equal((32, 128, 8192), (BsiLightRamp.Rows, BsiLightRamp.RowWords, BsiLightRamp.Length));
        var ramp = ReadRamp();

        var highColor = HighColorChunk();
        for (var k = 0; k < 128; k++)
        {
            var stored = BinaryPrimitives.ReadUInt16LittleEndian(highColor.AsSpan(k * 2));
            Assert.Equal((ushort)(stored >> 1), ramp.Word(31, k));
            Assert.Equal(Colour(k), ramp.Row(31)[k]);
        }

        for (var row = 0; row < 32; row++)
        {
            for (var k = 0; k < 128; k++)
            {
                Assert.Equal(RampOf(Colour(k), row), ramp.Word(row, k));
            }
        }

        // Row 30 is the nearest row and matches none: floor(c x 31 / 32) is c - 1 for every channel from 1 to 31.
        Assert.Equal(0, Enumerable.Range(0, 128).Count(k => ramp.Word(30, k) == Colour(k)));
    }

    [Fact]
    public void TheSixteenTablesOf256Reading_IsANearMissOverTheSameBytes()
    {
        var table = LightRampChunk();
        var ramp = ReadRamp();

        // Full brightness for texel t (always even): the true reading takes row 31, word t / 2, the HICL colour itself.
        // The old reading took table 15 (words 3840..4095), entry t. It draws none of the 128 even texels right.
        var trueReading = 0;
        var sixteenBy256 = 0;
        for (var texel = 0; texel < 256; texel += 2)
        {
            trueReading += ramp.ColorOfTexel(31, texel) == Colour(texel / 2) ? 1 : 0;
            var old = BinaryPrimitives.ReadUInt16LittleEndian(table.AsSpan((15 * 256 + texel) * 2));
            sixteenBy256 += old == Colour(texel / 2) ? 1 : 0;
        }

        Assert.Equal(128, trueReading);
        Assert.Equal(0, sixteenBy256);

        // Why the old reading survived: each of its tables is rows 2T and 2T + 1 side by side, so its mean luminance
        // rises table by table exactly as the true rows do. Monotonicity holds for both and discriminates nothing.
        for (var t = 0; t < 16; t++)
        {
            for (var i = 0; i < 128; i++)
            {
                Assert.Equal(ramp.Word(2 * t, i), BinaryPrimitives.ReadUInt16LittleEndian(table.AsSpan((t * 256 + i) * 2)));
                Assert.Equal(ramp.Word(2 * t + 1, i),
                    BinaryPrimitives.ReadUInt16LittleEndian(table.AsSpan((t * 256 + 128 + i) * 2)));
            }
        }

        Assert.True(Rises(16, 256, table));
        Assert.True(Rises(32, 128, table));
    }

    [Fact]
    public void TheRampRule_IsFloorOfChannelTimesRowPlusOneOver32_AndItsNearMissesFail()
    {
        var ramp = ReadRamp();
        var rules = new (string Name, Func<int, int, int> Rule, int Expected)[]
        {
            ("floor(c (r + 1) / 32)", static (c, r) => c * (r + 1) / 32, 4096),
            ("floor(c r / 31)", static (c, r) => c * r / 31, 2001),
            ("round(c r / 31)", static (c, r) => (2 * c * r + 31) / 62, 2005),
            ("floor(c r / 32)", static (c, r) => c * r / 32, 662)
        };

        foreach (var (name, rule, expected) in rules)
        {
            var hits = 0;
            for (var row = 0; row < 32; row++)
            {
                for (var k = 0; k < 128; k++)
                {
                    hits += ramp.Word(row, k) == Channels(Colour(k), c => rule(c, row)) ? 1 : 0;
                }
            }

            Assert.True(expected == hits, $"{name}: {hits} of 4,096, expected {expected}");
        }
    }

    [Theory]
    [InlineData(-5, 0)]
    [InlineData(0, 0)]
    [InlineData(511, 0)]
    [InlineData(512, 1)]
    [InlineData(1024, 2)]
    [InlineData(3500, 6)]
    [InlineData(4000, 7)]
    [InlineData(6144, 12)]
    [InlineData(16127, 31)]
    [InlineData(0x3F00, 31)]
    [InlineData(31000, 31)]
    public void RowForLight_ClampsTo0x3F00_AndShiftsRightNine(int light, int expected)
    {
        // The retail ambients (Lv1 1,024; Lv4 and Lv6 3,500; Lv2 and Lv3 4,000; underwater 6,144; Lv5 and Lv8 31,000)
        // land on rows 2, 6, 7, 12 and 31 in the verifier's emulation. The near miss L >> 8 puts 3,500 on row 13.
        Assert.Equal(expected, BsiLightRamp.RowForLight(light));
    }

    [Fact]
    public void ColorOfTexel_ReadsWordTexelOverTwo_AndRefusesAnOddTexel()
    {
        var ramp = ReadRamp();

        Assert.Equal(Colour(127), ramp.ColorOfTexel(31, 254));
        Assert.Equal(RampOf(Colour(1), 0), ramp.ColorOfTexel(0, 2));
        Assert.Equal(RampOf(Colour(64), 12), ramp.ColorOfTexel(12, 128));
        Assert.Throws<ArgumentException>(() => ramp.ColorOfTexel(31, 3));
        Assert.Throws<ArgumentOutOfRangeException>(() => ramp.ColorOfTexel(31, 256));
        Assert.Throws<ArgumentOutOfRangeException>(() => ramp.ColorOfTexel(32, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => ramp.Word(0, 128));
    }

    [Fact]
    public void ReadLightRamp_IsNullUnlessTheChunkIs8192Bytes()
    {
        Assert.Null(Assert.Single(BsiFile.Parse(BuildBsi(null), "LAVA.BSI").Images).ReadLightRamp());
        Assert.Null(Assert.Single(BsiFile.Parse(BuildBsi(new byte[64]), "LAVA.BSI").Images).ReadLightRamp());
        Assert.Null(BsiLightRamp.TryRead(new byte[8190]));
        Assert.NotNull(BsiLightRamp.TryRead(new byte[8192]));
    }

    /// <summary>Whether the mean channel sum of <paramref name="tables" /> tables of <paramref name="width" /> words never falls.</summary>
    private static bool Rises(int tables, int width, byte[] bytes)
    {
        var previous = -1L;
        for (var t = 0; t < tables; t++)
        {
            var sum = 0L;
            for (var i = 0; i < width; i++)
            {
                var word = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan((t * width + i) * 2));
                sum += ((word >> 10) & 31) + ((word >> 5) & 31) + (word & 31);
            }

            if (sum < previous)
            {
                return false;
            }

            previous = sum;
        }

        return true;
    }
}
