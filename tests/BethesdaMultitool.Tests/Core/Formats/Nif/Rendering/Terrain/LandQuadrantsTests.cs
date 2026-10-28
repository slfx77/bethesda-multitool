using BethesdaMultitool.Core.Formats.Esm.Terrain;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Terrain;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Terrain;

/// <summary>
///     The 4-bit hidden-quadrant mask (<c>CellRecord.HiddenLandQuadrants</c>): bit q hides quadrant q, bit 0 of q
///     picking the east half and bit 1 the north half, as TESObjectLAND::Attach3D places quad q at
///     x + (q &amp; 1) * 2048, y + (q &gt;&gt; 1) * 2048 (TestOutput/pnam-parent-terrain-20261022).
/// </summary>
public sealed class LandQuadrantsTests
{
    private const int Grid = 33;

    private static readonly byte[] FillColor = [1, 2, 3, 4];

    [Fact]
    public void VisibleIndexRanges_DrawExactlyTheVisibleQuadrantsOfTheSharedIndexBuffer()
    {
        // For every mask, the ranges cover every triangle of a visible quadrant and none of a hidden one, judged by
        // where each triangle's vertices sit. Near miss: an index buffer holding the quadrants in another order draws
        // the wrong halves. IsHidden judges both sides here, so a mask read in another quadrant order (bit q for
        // quadrant 3 - q) passes this case; VisibleIndexRanges_SplitAtMostIntoTwoRuns and Describe catch it.
        var indices = TerrainMeshBuilder.BuildSharedIndexBufferData();
        for (var mask = 0; mask < 16; mask++)
        {
            var hidden = (byte)mask;
            var drawn = new bool[indices.Length / 3];
            var ranges = LandQuadrants.VisibleIndexRanges(hidden, indices.Length, out var first, out var second);
            Assert.InRange(ranges, 0, 2);
            MarkDrawn(drawn, ranges > 0 ? first : (0, 0));
            MarkDrawn(drawn, ranges > 1 ? second : (0, 0));
            for (var triangle = 0; triangle < drawn.Length; triangle++)
            {
                var quadrant = QuadrantOfTriangle(indices, triangle);
                Assert.True(drawn[triangle] != LandQuadrants.IsHidden(hidden, quadrant),
                    $"mask 0x{mask:X}: triangle {triangle} of quadrant {quadrant} drawn={drawn[triangle]}");
            }
        }
    }

    [Fact]
    public void VisibleIndexRanges_SplitAtMostIntoTwoRuns()
    {
        Assert.Equal(1, LandQuadrants.VisibleIndexRanges(0x0, 6144, out var whole, out _));
        Assert.Equal((0, 6144), whole);
        Assert.Equal(0, LandQuadrants.VisibleIndexRanges(LandQuadrants.All, 6144, out _, out _));
        Assert.Equal(2, LandQuadrants.VisibleIndexRanges(0x5, 6144, out var southEast, out var northEast));
        Assert.Equal((1536, 1536), southEast);
        Assert.Equal((4608, 1536), northEast);
        Assert.Equal(1, LandQuadrants.VisibleIndexRanges(0x9, 6144, out var middle, out _));
        Assert.Equal((1536, 3072), middle);
    }

    [Fact]
    public void IsVertexHidden_SharesTheMiddleRowAndColumnBetweenQuadrants()
    {
        // South-west hidden: its corner and inner vertices are hidden, the shared row and column (16) are not.
        Assert.True(LandQuadrants.IsVertexHidden(0x1, 0, 0, Grid));
        Assert.True(LandQuadrants.IsVertexHidden(0x1, 15, 15, Grid));
        Assert.False(LandQuadrants.IsVertexHidden(0x1, 16, 0, Grid));
        Assert.False(LandQuadrants.IsVertexHidden(0x1, 0, 16, Grid));
        Assert.False(LandQuadrants.IsVertexHidden(0x1, 32, 32, Grid));

        // Only the south-west quadrant drawn: the centre vertex is still drawn, one step east of it is not.
        Assert.False(LandQuadrants.IsVertexHidden(0xE, 16, 16, Grid));
        Assert.True(LandQuadrants.IsVertexHidden(0xE, 17, 16, Grid));
        Assert.True(LandQuadrants.IsVertexHidden(LandQuadrants.All, 16, 16, Grid));
        Assert.False(LandQuadrants.IsVertexHidden(0x0, 0, 0, Grid));

        // South-east hidden: its corner (32, 0) is hidden, the north-west corner (0, 32) is not. Near miss: x and y
        // transposed, which every mask above passes (each is symmetric about the diagonal).
        Assert.True(LandQuadrants.IsVertexHidden(0x2, 32, 0, Grid));
        Assert.False(LandQuadrants.IsVertexHidden(0x2, 0, 32, Grid));
    }

    [Fact]
    public void IsPixelHidden_ReadsTileRowsFromTheNorthEdge()
    {
        // North-west hidden on a 132-pixel tile (row 0 at the north edge): the top-left pixel is hidden, the
        // bottom-left (south-west) and top-right (north-east) are not.
        Assert.True(LandQuadrants.IsPixelHidden(0x4, 0, 0, 132));
        Assert.False(LandQuadrants.IsPixelHidden(0x4, 0, 131, 132));
        Assert.False(LandQuadrants.IsPixelHidden(0x4, 131, 0, 132));
        Assert.True(LandQuadrants.IsPixelHidden(0x4, 65, 65, 132));
        Assert.False(LandQuadrants.IsPixelHidden(0x4, 66, 66, 132));

        // A 33-pixel tile follows the vertices: its centre pixel is drawn while any quadrant is.
        Assert.False(LandQuadrants.IsPixelHidden(0x7, 16, 16, Grid));
        Assert.True(LandQuadrants.IsPixelHidden(0x7, 0, 32, Grid));
    }

    [Fact]
    public void FillHiddenPixels_PaintsOnlyTheHiddenQuadrant()
    {
        // A 2x2 tile at (1, 1) inside a 4x4 buffer; south-east hidden is the tile's bottom-right pixel.
        var rgba = new byte[4 * 4 * 4];
        LandQuadrants.FillHiddenPixels(rgba, 4, 1, 1, 2, 0x2, FillColor);

        for (var pixel = 0; pixel < 16; pixel++)
        {
            var expected = pixel == 2 * 4 + 2 ? (byte)1 : (byte)0;
            Assert.Equal(expected, rgba[pixel * 4]);
        }

        Assert.Equal(FillColor, rgba[40..44]);
    }

    [Fact]
    public void ClearHiddenPixels_ZeroesOnlyHiddenMaskEntries()
    {
        var mask = Enumerable.Repeat((byte)180, Grid * Grid).ToArray();
        LandQuadrants.ClearHiddenPixels(mask, Grid, 0x8); // north-east: top-right of the tile

        Assert.Equal(0, mask[32]);
        Assert.Equal(180, mask[16]); // the shared column stays wet
        Assert.Equal(180, mask[32 * Grid + 32]); // south-east
    }

    [Fact]
    public void SetHiddenPixels_WritesOnlyHiddenMaskEntries()
    {
        // A kept cell's water over its hidden north-east quadrant: only those entries take the value (near miss:
        // writing the whole tile, which wets the drawn quadrants' shoreline too).
        var mask = new byte[Grid * Grid];
        LandQuadrants.SetHiddenPixels(mask, Grid, 0x8, 180);

        Assert.Equal(180, mask[32]); // north-east
        Assert.Equal(0, mask[16]); // the shared column stays as it was
        Assert.Equal(0, mask[32 * Grid + 32]); // south-east
        Assert.Equal(16 * 16, mask.Count(static value => value == 180)); // the shared row and column stay drawn
    }

    [Fact]
    public void CopyHiddenPixels_CopiesOnlyHiddenPixels()
    {
        // A 2x2 tile with its south-west quadrant hidden: only the bottom-left pixel's four bytes copy.
        var source = Enumerable.Range(1, 16).Select(static value => (byte)value).ToArray();
        var destination = new byte[16];
        LandQuadrants.CopyHiddenPixels(source, destination, 2, 0x1);

        Assert.Equal(new byte[] { 0, 0, 0, 0, 0, 0, 0, 0, 9, 10, 11, 12, 0, 0, 0, 0 }, destination);
    }

    [Fact]
    public void Describe_NamesTheHiddenQuadrants()
    {
        Assert.Equal("none", LandQuadrants.Describe(0x00));
        Assert.Equal("all", LandQuadrants.Describe(LandQuadrants.All));
        Assert.Equal("SW, NE", LandQuadrants.Describe(0x09));
        Assert.Equal("NW", LandQuadrants.Describe(0x04));
    }

    private static void MarkDrawn(bool[] drawn, (int Start, int Count) range)
    {
        for (var index = range.Start; index < range.Start + range.Count; index += 3)
        {
            drawn[index / 3] = true;
        }
    }

    private static int QuadrantOfTriangle(ushort[] indices, int triangle)
    {
        var minX = int.MaxValue;
        var minY = int.MaxValue;
        for (var corner = 0; corner < 3; corner++)
        {
            var vertex = indices[triangle * 3 + corner];
            minX = Math.Min(minX, vertex % Grid);
            minY = Math.Min(minY, vertex / Grid);
        }

        return LandQuadrants.OfSquare(minX, minY, Grid);
    }
}
