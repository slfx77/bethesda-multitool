using System.Numerics;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     Synthetic vectors for <see cref="BosElementPlacement" /> and <see cref="BosElementRotation" /> (implementation
///     plan S2; docs/formats/bos-level-worlds.md sections 5.1 to 5.3): the eight rotation codes, the cosine/sine form and
///     its unused mirror variant, the add-then-rotate-then-divide order, and the non-unit vector applied as stored.
/// </summary>
public sealed class BosElementPlacementTests
{
    [Theory]
    [InlineData(0, 1, 2, 1)]
    [InlineData(1, -1, 2, -1)]
    [InlineData(2, 1, -2, -1)]
    [InlineData(3, -1, -2, 1)]
    [InlineData(4, 2, 1, -1)]
    [InlineData(5, 2, -1, 1)]
    [InlineData(6, -2, 1, 1)]
    [InlineData(7, -2, -1, -1)]
    public void Of_AxisAlignedCodeMapsXyAsSpec53(int code, int x, int y, int determinant)
    {
        // Bits 3..15 of +0x3E and all of +0x40 are leftover data the draw does not read: set them all.
        var rotation = BosElementRotation.Of(Element(0x0001, (ushort)(code | 0xFFF8), 0xBEEF));

        Assert.Equal((x, y), Round(rotation.Apply(1, 2)));
        Assert.Equal(determinant, (int)rotation.Determinant);
        Assert.Equal(1.0, rotation.Scale);
    }

    [Fact]
    public void Of_CodeBit2SwapsTheAxesWithS1OnXAndS0OnY()
    {
        // Code 5: s0 = -1 (bit 0), s1 = 1, bit 2 set: (x, y) -> (s1 y, s0 x) = (2, -1).
        var rotation = BosElementRotation.Of(Element(0x0001, 5, 0));
        Assert.Equal((2, -1), Round(rotation.Apply(1, 2)));

        // ⛔ Counterfactual: the swap with the signs the other way round, (s0 y, s1 x), gives (-2, 1).
        Assert.NotEqual((-2, 1), Round(rotation.Apply(1, 2)));
    }

    [Fact]
    public void Of_CosineSineFormRotatesAndItsMirrorVariantReflectsTheInputY()
    {
        // A quarter turn: c = 0, s = 1. (1, 2) -> (c x - s y, s x + c y) = (-2, 1).
        var turn = BosElementRotation.Of(Element(0x0002, 0, 32767));
        Assert.Equal((-2, 1), Round(turn.Apply(1, 2)));
        Assert.Equal(1, (int)Math.Round(turn.Determinant));

        // Flag 0x0040 (unused on both discs): (c x + s y, s x - c y) = (2, 1), the rotation applied to (x, -y).
        var mirrored = BosElementRotation.Of(Element(0x0042, 0, 32767));
        Assert.Equal((2, 1), Round(mirrored.Apply(1, 2)));
        Assert.Equal(-1, (int)Math.Round(mirrored.Determinant));
    }

    [Fact]
    public void WorldPosition_AddsThePositionFirstThenRotatesThenDividesBy4()
    {
        // Code 4 swaps x and y. p = (8, 4, 12) and v = (4, 0, 8) quarter units: q = v + p = (12, 4, 20), R q = (4, 12),
        // and q / 4 puts the vertex at (1, 3, 5).
        var element = Element(0x0001, 4, 0, 8, 4, 12);
        var q = new BosVifInt3(12, 4, 20);

        Assert.Equal(new BosWorldPoint(1, 3, 5), BosElementPlacement.WorldPosition(element, q));
        Assert.Equal(new BosWorldPoint(1, 3, 5),
            BosElementPlacement.WorldPositionOfStored(element, new BosVifInt3(4, 0, 8)));

        // ⛔ Counterfactuals: rotating before adding, (R v + p) / 4 = ((0, 4) + (8, 4)) / 4 = (2, 2, 5); and the /16
        // scale R (v + p) / 16 = (0.25, 0.75, 1.25).
        var (rx, ry) = BosElementRotation.Of(element).Apply(4, 0);
        Assert.NotEqual(new BosWorldPoint(1, 3, 5), new BosWorldPoint((rx + 8) / 4, (ry + 4) / 4, (8 + 12) / 4.0));
        Assert.Equal((2.0, 2.0), ((rx + 8) / 4, (ry + 4) / 4));
    }

    [Fact]
    public void Of_AppliesANonUnitStoredVectorAsStored()
    {
        // BAR's element 22 on the PS2 stores cosine 20298 and sine -28988: length 1.08, not normalized (spec 5.4).
        var rotation = BosElementRotation.Of(Element(0x0002, 20298, unchecked((ushort)-28988)));

        Assert.Equal(1.08, Math.Round(rotation.Scale, 2));
        Assert.Equal((20298, -28988), Round(rotation.Apply(32767, 0)));

        // ⛔ Counterfactual: a normalized rotation would map (32767, 0) to about (18795, -26841).
        var length = rotation.Scale;
        Assert.Equal((18795, -26841), Round((20298 / length, -28988 / length)));
    }

    [Fact]
    public void IsRotated_ReadsTheStoredWordsNotTheMatrix()
    {
        Assert.False(BosElementPlacement.IsRotated(Element(0x0001, 0xFFF8, 7)));
        Assert.True(BosElementPlacement.IsRotated(Element(0x0001, 3, 0)));
        Assert.False(BosElementPlacement.IsRotated(Element(0x0002, 32767, 0)));
        Assert.True(BosElementPlacement.IsRotated(Element(0x0002, 32766, 0)));
        Assert.True(BosElementPlacement.IsRotated(Element(0x0002, 32767, 1)));

        // The mirror variant of the identity cosine/sine maps (x, y) to (x, -y): rotated.
        Assert.True(BosElementPlacement.IsRotated(Element(0x0042, 32767, 0)));
    }

    private static (int X, int Y) Round((double X, double Y) point)
    {
        return ((int)Math.Round(point.X), (int)Math.Round(point.Y));
    }

    private static BosWorldElement Element(ushort flags, ushort word3E, ushort word40, short x = 0, short y = 0,
        short z = 0)
    {
        return new BosWorldElement
        {
            Index = 0,
            PayloadOffset = 0,
            EmbeddedTextureOffset = 0,
            Word08 = 2,
            BoundsMin = Vector3.Zero,
            BoundsMax = Vector3.One,
            DescriptorOffset = 0,
            TextureCell = 0,
            PositionX = x,
            PositionY = y,
            PositionZ = z,
            Flags = flags,
            Word3E = word3E,
            Word40 = word40,
            ReservedBytesZero = true
        };
    }
}
