using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Nif.Decoding;
using BethesdaMultitool.Tests.Core.Modeling.Nif;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Decoding;

/// <summary>
///     The shared BSVertexData value rules and column readers. <see cref="BsVertexColumns.Half" /> is pinned against an
///     independent binary16 decode over all 65,536 patterns (exact for every finite one; NaN keeps its sign) and equals
///     the walker's <see cref="NifHalfFloatValue.ToSingle" /> bit for bit, NaN payloads included;
///     <see cref="BsVertexColumns.Unit" /> equals the K6 fixtures' transcription of nif.xml's normbyte for all 256 bytes;
///     each column reader writes its lane of each element and nothing else, in both byte orders.
/// </summary>
public sealed class BsVertexColumnsTests
{
    /// <summary>Three elements of seven bytes: a float at offset 1 and a half at offset 5 in each.</summary>
    private const int Stride = 7;

    private static readonly float[] Floats = [1.5f, -0.25f, 1024f];

    private static readonly float[] Halves = [0.5f, -2f, 65504f];

    /// <summary>
    ///     Every half pattern widens to the value an independent decode gives (sign, exponent and significand read by
    ///     hand), and to the walker's bits. Control: a decoder off by one bit disagrees with the reference.
    /// </summary>
    [Fact]
    public void Half_IsExact_ForEveryPattern()
    {
        var offByOne = 0;
        for (var pattern = 0; pattern <= ushort.MaxValue; pattern++)
        {
            var bits = (ushort)pattern;
            var widened = BsVertexColumns.Half(bits);
            Assert.Equal(BitConverter.SingleToUInt32Bits(new NifHalfFloatValue("hfloat", bits).ToSingle()),
                BitConverter.SingleToUInt32Bits(widened));

            var reference = Reference(bits);
            if (float.IsNaN(reference))
            {
                Assert.True(float.IsNaN(widened));
                Assert.Equal(float.IsNegative(reference), float.IsNegative(widened));
            }
            else
            {
                Assert.Equal(BitConverter.SingleToUInt32Bits(reference), BitConverter.SingleToUInt32Bits(widened));
            }

            var wrong = BsVertexColumns.Half((ushort)(bits ^ 1));
            if (!float.IsNaN(reference) &&
                BitConverter.SingleToUInt32Bits(wrong) != BitConverter.SingleToUInt32Bits(reference))
            {
                offByOne++;
            }
        }

        Assert.True(offByOne > 0);
    }

    /// <summary>Every byte maps as the K6 fixtures' normbyte transcription does; 0 and 255 are -1 and 1.</summary>
    [Fact]
    public void Unit_IsTheNormbyteMapping()
    {
        for (var value = 0; value <= byte.MaxValue; value++)
        {
            Assert.Equal(BitConverter.SingleToUInt32Bits(NifK6Fallout4Fixtures.Unit((byte)value)),
                BitConverter.SingleToUInt32Bits(BsVertexColumns.Unit((byte)value)));
        }

        Assert.Equal(-1f, BsVertexColumns.Unit(0));
        Assert.Equal(1f, BsVertexColumns.Unit(255));
    }

    /// <summary>
    ///     Each reader fills lane 1 of two lanes per element from its field, in the given byte order, and leaves lane 0
    ///     as it was.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Columns_FillTheirLane_InEitherByteOrder(bool bigEndian)
    {
        var run = new byte[Stride * 3];
        for (var i = 0; i < 3; i++)
        {
            var element = run.AsSpan(i * Stride, Stride);
            element[0] = (byte)(10 + i);
            WriteUInt32(element[1..], BitConverter.SingleToUInt32Bits(Floats[i]), bigEndian);
            WriteUInt16(element[5..], BitConverter.HalfToUInt16Bits((Half)Halves[i]), bigEndian);
        }

        var singles = Filled(6, -9f);
        BsVertexColumns.Singles(run, 1, Stride, 3, bigEndian, singles, 2, 1);
        var halves = Filled(6, -9f);
        BsVertexColumns.Halves(run, 5, Stride, 3, bigEndian, halves, 2, 1);
        var units = Filled(6, -9f);
        BsVertexColumns.UnitBytes(run, 0, Stride, 3, units, 2, 1);
        var bytes = new byte[6];
        BsVertexColumns.Bytes(run, 0, Stride, 3, bytes, 2, 1);

        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(-9f, singles[i * 2]);
            Assert.Equal(Floats[i], singles[i * 2 + 1]);
            Assert.Equal(-9f, halves[i * 2]);
            Assert.Equal(Halves[i], halves[i * 2 + 1]);
            Assert.Equal(-9f, units[i * 2]);
            Assert.Equal(NifK6Fallout4Fixtures.Unit((byte)(10 + i)), units[i * 2 + 1]);
            Assert.Equal(0, bytes[i * 2]);
            Assert.Equal(10 + i, bytes[i * 2 + 1]);
        }
    }

    /// <summary>An independent binary16 decode: (-1)^s x 2^(e - 15) x 1.m, subnormals 2^-14 x 0.m.</summary>
    private static float Reference(ushort bits)
    {
        var negative = (bits & 0x8000) != 0;
        var exponent = (bits >> 10) & 0x1F;
        var significand = bits & 0x3FF;
        double magnitude;
        if (exponent == 0x1F)
        {
            if (significand != 0)
            {
                // float.NaN carries the sign bit; a NaN here keeps the pattern's own sign, as a half does.
                return BitConverter.UInt32BitsToSingle(negative ? 0xFFC00000u : 0x7FC00000u);
            }

            magnitude = double.PositiveInfinity;
        }
        else if (exponent == 0)
        {
            magnitude = significand * Math.Pow(2, -24);
        }
        else
        {
            magnitude = (1024 + significand) * Math.Pow(2, exponent - 25);
        }

        var value = (float)magnitude;
        return negative ? -value : value;
    }

    private static float[] Filled(int length, float value)
    {
        var result = new float[length];
        Array.Fill(result, value);
        return result;
    }

    private static void WriteUInt32(Span<byte> target, uint value, bool bigEndian)
    {
        if (bigEndian)
        {
            BinaryPrimitives.WriteUInt32BigEndian(target, value);
        }
        else
        {
            BinaryPrimitives.WriteUInt32LittleEndian(target, value);
        }
    }

    private static void WriteUInt16(Span<byte> target, ushort value, bool bigEndian)
    {
        if (bigEndian)
        {
            BinaryPrimitives.WriteUInt16BigEndian(target, value);
        }
        else
        {
            BinaryPrimitives.WriteUInt16LittleEndian(target, value);
        }
    }
}
