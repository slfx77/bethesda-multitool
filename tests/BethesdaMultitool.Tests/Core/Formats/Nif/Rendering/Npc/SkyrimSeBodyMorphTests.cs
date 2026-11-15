// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Assembly;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>Literal controls for the SSE static partition kernel, independent of actor-weight and scene admission.</summary>
public sealed class SkyrimSeBodyMorphTests
{
    private static readonly float[] Primary = [4, 8, 12];
    private static readonly float[] Companion = [20, 40, 60, 100, 200, 300];
    private static readonly ushort[][] FirstVertex = [[0]];

    /// <summary>Asymmetric coefficients and permuted maps distinguish primary weight and shared vertex indexing.</summary>
    /// <param name="primaryFactor">The explicit coefficient of the primary source.</param>
    [Theory]
    [InlineData(0.25f)]
    [InlineData(0.75f)]
    public void ExplicitPrimaryCoefficientUsesMappedShapeVertices(float primaryFactor)
    {
        float[] primary = [4, 8, 12, 20, 24, 28, -4, -8, -12];
        float[] companion = [40, 80, 120, 100, 200, 300, -40, -80, -120];
        ushort[][] first = [[1, 0]];
        ushort[][] second = [[0, 2]];
        float[] expected = primaryFactor == 0.25f
            ? [-29, -58, -87, 35, 66, 97, -4, -8, -12]
            : [-7, -14, -21, 25, 38, 51, -4, -8, -12];

        Assert.Equal(expected, SkyrimSeBodyMorph.BlendPositions(primary, companion, primaryFactor, first, second));
    }

    /// <summary>Each repeated write reads the original primary; reversing the pairs selects a different final value.</summary>
    /// <param name="separatePartitions">Whether the repeated destination occurs across two partitions.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RepeatedDestinationUsesTheLastPairWithoutRecurrence(bool separatePartitions)
    {
        ushort[][] first = separatePartitions ? [[0], [0]] : [[0, 0]];
        ushort[][] second = separatePartitions ? [[0], [1]] : [[0, 1]];
        ushort[][] reversed = separatePartitions ? [[1], [0]] : [[1, 0]];
        float[] lastHigh = [76, 152, 228];
        float[] lastLow = [16, 32, 48];

        Assert.Equal(lastHigh, SkyrimSeBodyMorph.BlendPositions(Primary, Companion, 0.25f, first, second));
        Assert.Equal(lastLow, SkyrimSeBodyMorph.BlendPositions(Primary, Companion, 0.25f, first, reversed));
    }

    /// <summary>Bit31 participates while the thirty-third partition cannot write or trigger map validation.</summary>
    [Fact]
    public void ThirtyTwoBitSelectionIncludesPartition31AndIgnoresPartition32()
    {
        var first = new ushort[33][];
        var second = new ushort[33][];
        for (var index = 0; index < 31; index++)
        {
            first[index] = [];
            second[index] = [];
        }
        first[31] = [0];
        second[31] = [0];
        first[32] = [ushort.MaxValue];
        second[32] = [ushort.MaxValue];
        float[] expected = [16, 32, 48];

        Assert.Equal(expected, SkyrimSeBodyMorph.BlendPositions(Primary, Companion, 0.25f, first, second));
    }

    /// <summary>A noncommon trailing partition is not read from either endpoint.</summary>
    /// <param name="primaryLonger">Whether only the primary supplies the unreachable second partition.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OnlyCommonPartitionsAreReached(bool primaryLonger)
    {
        ushort[][] longer = [[0], [ushort.MaxValue]];
        var first = primaryLonger ? longer : FirstVertex;
        var second = primaryLonger ? FirstVertex : longer;
        float[] expected = [16, 32, 48];

        Assert.Equal(expected, SkyrimSeBodyMorph.BlendPositions(Primary, Companion, 0.25f, first, second));
    }

    /// <summary>The primary map controls the loop; an unused companion entry is not dereferenced.</summary>
    [Fact]
    public void LongerCompanionMapDoesNotAddWrites()
    {
        ushort[][] second = [[1, ushort.MaxValue]];
        float[] expected = [76, 152, 228];

        Assert.Equal(expected, SkyrimSeBodyMorph.BlendPositions(Primary, Companion, 0.25f, FirstVertex, second));
    }

    /// <summary>The admitted unit coefficient still executes multiplication and addition, changing negative zero.</summary>
    [Fact]
    public void UnitPrimaryCoefficientDoesNotSkipArithmetic()
    {
        float[] primary = [-0f, 4f, -8f];
        float[] companion = [1f, 2f, 3f];
        var actual = SkyrimSeBodyMorph.BlendPositions(primary, companion, 1f, FirstVertex, FirstVertex);

        Assert.Equal(0u, BitConverter.SingleToUInt32Bits(actual[0]));
        Assert.Equal(4f, actual[1]);
        Assert.Equal(-8f, actual[2]);
        Assert.Equal(0x80000000u, BitConverter.SingleToUInt32Bits(primary[0]));
    }

    /// <summary>The companion coefficient is one float32 subtraction from the supplied primary coefficient.</summary>
    [Fact]
    public void CompanionCoefficientUsesOneRoundedSubtraction()
    {
        float[] primary = [0, 0, 0];
        float[] companion = [1, 0, 0];
        var actual = SkyrimSeBodyMorph.BlendPositions(primary, companion, 0.1f, FirstVertex, FirstVertex);

        Assert.Equal(0x3F666666u, BitConverter.SingleToUInt32Bits(actual[0]));
    }

    /// <summary>Independent product rounding cancels exactly where a fused primary product and sum would not.</summary>
    [Fact]
    public void ProductsRoundBeforeAddition()
    {
        float[] primary = [BitConverter.UInt32BitsToSingle(0x3F800001u), 0, 0];
        float[] companion = [-1, 0, 0];
        var factor = BitConverter.UInt32BitsToSingle(0x3EFFFFFFu);
        var actual = SkyrimSeBodyMorph.BlendPositions(primary, companion, factor, FirstVertex, FirstVertex);

        // (1 + 2^-23) * (1/2 - 2^-25) rounds to 1/2; the other product is exactly -1/2.
        Assert.Equal(0u, BitConverter.SingleToUInt32Bits(actual[0]));
    }

    /// <summary>Nonfinite and out-of-range coefficients are refused rather than silently treated as an endpoint.</summary>
    /// <param name="factor">The unsupported primary coefficient.</param>
    [Theory]
    [InlineData(-0.1f)]
    [InlineData(0f)]
    [InlineData(1.1f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity)]
    public void InvalidPrimaryCoefficientIsRejected(float factor)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            SkyrimSeBodyMorph.BlendPositions(Primary, Companion, factor, FirstVertex, FirstVertex));
    }

    /// <summary>Both endpoint domains must contain complete triples, including components unused by maps.</summary>
    /// <param name="primaryIncomplete">Whether the primary contains the incomplete triple.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void IncompletePositionDomainIsRejected(bool primaryIncomplete)
    {
        float[] incomplete = [1, 2];
        var primary = primaryIncomplete ? incomplete : Primary;
        var companion = primaryIncomplete ? Companion : incomplete;

        Assert.Throws<InvalidDataException>(() =>
            SkyrimSeBodyMorph.BlendPositions(primary, companion, 0.25f, FirstVertex, FirstVertex));
    }

    /// <summary>A nonfinite component in either original source cannot become a supposedly valid body.</summary>
    /// <param name="primaryInvalid">Whether to corrupt the primary source.</param>
    /// <param name="value">The nonfinite source component.</param>
    [Theory]
    [InlineData(false, float.NaN)]
    [InlineData(false, float.PositiveInfinity)]
    [InlineData(false, float.NegativeInfinity)]
    [InlineData(true, float.NaN)]
    [InlineData(true, float.PositiveInfinity)]
    [InlineData(true, float.NegativeInfinity)]
    public void NonfiniteSourceIsRejected(bool primaryInvalid, float value)
    {
        var primary = (float[])Primary.Clone();
        var companion = (float[])Companion.Clone();
        if (primaryInvalid)
        {
            primary[2] = value;
        }
        else
        {
            companion[2] = value;
        }

        Assert.Throws<InvalidDataException>(() =>
            SkyrimSeBodyMorph.BlendPositions(primary, companion, 0.25f, FirstVertex, FirstVertex));
    }

    /// <summary>An invalid later map cannot publish a partial result or change either borrowed position array.</summary>
    /// <param name="failure">Null primary, null companion, short companion, or either out-of-range vertex.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void MalformedLaterMapIsRejectedWithoutInputMutation(int failure)
    {
        var primary = (float[])Primary.Clone();
        var companion = (float[])Companion.Clone();
        ushort[][] first = [[0], [0]];
        ushort[][] second = [[0], [0]];
        switch (failure)
        {
            case 0:
                first[1] = null!;
                break;
            case 1:
                second[1] = null!;
                break;
            case 2:
                second[1] = [];
                break;
            case 3:
                first[1] = [1];
                break;
            case 4:
                second[1] = [2];
                break;
        }

        Assert.Throws<InvalidDataException>(() =>
            SkyrimSeBodyMorph.BlendPositions(primary, companion, 0.25f, first, second));
        Assert.Equal(Primary, primary);
        Assert.Equal(Companion, companion);
    }

    /// <summary>The returned array owns its mapped and unmapped positions without borrowing any mutable input.</summary>
    [Fact]
    public void OutputOwnsCopiedPositionsAndPreservesInputsAndMaps()
    {
        float[] primary = [4, 8, 12, 7, 11, 13];
        var companion = (float[])Companion.Clone();
        var before = (float[])primary.Clone();
        ushort[][] first = [[0]];
        ushort[][] second = [[1]];
        float[] expected = [76, 152, 228, 7, 11, 13];
        var actual = SkyrimSeBodyMorph.BlendPositions(primary, companion, 0.25f, first, second);

        Assert.Equal(expected, actual);
        Assert.NotSame(primary, actual);
        Assert.NotSame(companion, actual);
        actual[0] = -123;
        actual[3] = -456;
        Assert.Equal(before, primary);
        Assert.Equal(Companion, companion);
        Assert.Equal((ushort)0, Assert.Single(Assert.Single(first)));
        Assert.Equal((ushort)1, Assert.Single(Assert.Single(second)));
    }
}
