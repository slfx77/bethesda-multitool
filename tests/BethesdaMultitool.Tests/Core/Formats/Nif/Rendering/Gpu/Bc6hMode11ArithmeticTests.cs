// SPDX-License-Identifier: 0BSD

using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Gpu;

/// <summary>Pins hand-packed wire fields and independently derived finite HDR/signed half anchors for BC6H mode 11.</summary>
public sealed class Bc6hMode11ArithmeticTests
{
    /// <summary>Independent bit placement must reproduce each literal block before it becomes a GPU oracle input.</summary>
    /// <param name="index">One of seven separately declared compressed fixtures.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public void LiteralBlockMatchesExplicitSourceFields(int index)
    {
        var vector = Bc6hMode11Vectors.Get(index);
        Assert.Equal(Convert.FromHexString(vector.BlockHex), Bc6hMode11Vectors.PackDeclaration(vector));
        if (vector.ConstantHalfBits is { } constant)
        {
            for (var pixel = 0; pixel < 16; pixel++)
            {
                for (var channel = 0; channel < 3; channel++)
                {
                    Assert.Equal(constant[channel], Bc6hMode11Vectors.ExpectedHalf(vector, pixel, channel));
                }
            }
        }
        else
        {
            Assert.Equal(Enumerable.Range(0, 16), vector.Indices);
        }
    }

    /// <summary>Ramps have different signed/HDR endpoints and a literal midpoint unaffected by any GPU output.</summary>
    /// <param name="index">Unsigned or signed ramp.</param>
    /// <param name="pixel">Declared raster index and interpolation weight.</param>
    /// <param name="red">Expected half bit pattern for red.</param>
    /// <param name="green">Expected half bit pattern for green.</param>
    /// <param name="blue">Expected half bit pattern for blue.</param>
    [Theory]
    [InlineData(4, 0, 0x0000, 0x3e0f, 0x7bff)]
    [InlineData(4, 8, 0x41df, 0x1d17, 0x5b18)]
    [InlineData(4, 15, 0x7bff, 0x0000, 0x3e0f)]
    [InlineData(5, 0, 0xbe1f, 0x1f1f, 0xfbff)]
    [InlineData(5, 8, 0x24c0, 0xb348, 0xba51)]
    [InlineData(5, 15, 0x7bff, 0xfbff, 0x805d)]
    public void RampEndpointsHaveIndependentLiteralHalfAnchors(int index, int pixel, int red, int green, int blue)
    {
        var vector = Bc6hMode11Vectors.Get(index);
        Assert.Equal((ushort)red, Bc6hMode11Vectors.ExpectedHalf(vector, pixel, 0));
        Assert.Equal((ushort)green, Bc6hMode11Vectors.ExpectedHalf(vector, pixel, 1));
        Assert.Equal((ushort)blue, Bc6hMode11Vectors.ExpectedHalf(vector, pixel, 2));
    }
}
