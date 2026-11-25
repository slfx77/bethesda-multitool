using BethesdaMultitool.Core.Formats.Fallout;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Rendering.Level2D;
using BethesdaMultitool.Tests.Core.Worlds.Fallout;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Rendering.Level2D;

/// <summary>
///     The cover measure the Fallout map's dots follow (<see cref="FalloutMapCover" />). Each case places literal bitmaps
///     in a literal draw order, and each expected count is worked out by hand from the boxes in its doc. The random scenes
///     are checked against a naive painter written here: one dictionary entry per pixel, no bands, no buffer. The objects
///     are walls parsed from a synthetic map (<see cref="FalloutWorldTestData" />), used only as identities. The palette
///     makes index 0 transparent and every other index opaque, as <c>COLOR.PAL</c> is read.
/// </summary>
public sealed class FalloutMapCoverTests
{
    private static readonly Palette IndexZeroTransparent =
        Palette.FromRgb8(new byte[Palette.RgbByteCount]).WithTransparentIndex(0);

    /// <summary>
    ///     Four bitmaps, back to front: E 2 x 2 at (3, 3), A 4 x 4 at (0, 0), B 2 x 2 at (1, 1), C 3 x 1 at (0, 1), all
    ///     opaque. E loses only (3, 3), which A, drawn after it, covers: 3 of 4 show. A loses B's four pixels (1..2, 1..2)
    ///     and C's three (0..2, 1), five distinct: 11 of 16. B loses (1, 1) and (2, 1) to C: 2 of 4. C, drawn last,
    ///     shows all 3. Near misses: summing each later object's overlap without marking a pixel once (A would show 9);
    ///     counting objects drawn BEFORE as cover (E would show all 4, A would lose (3, 3) to E).
    /// </summary>
    [Fact]
    public void Measure_CountsEachCoveredPixelOnce_AndOnlyLaterObjectsCover()
    {
        var objects = Objects(4);
        var cover = FalloutMapCover.Measure(
        [
            Place(objects[0], Solid(2, 2), 3, 3),
            Place(objects[1], Solid(4, 4), 0, 0),
            Place(objects[2], Solid(2, 2), 1, 1),
            Place(objects[3], Solid(3, 1), 0, 1)
        ], IndexZeroTransparent, TestContext.Current.CancellationToken);

        var expected = new[]
        {
            new FalloutMapSpriteCover(4, 3), new FalloutMapSpriteCover(16, 11), new FalloutMapSpriteCover(4, 2),
            new FalloutMapSpriteCover(3, 3)
        };
        Assert.Equal(expected, Enumerable.Range(0, cover.Count).Select(index => cover[index]));
        Assert.Equal(5, cover[1].Covered);
    }

    /// <summary>
    ///     Transparent pixels (index 0) neither count as the object's own nor cover another. A is 3 x 3 at (0, 0) with its
    ///     top-left pixel transparent: 8 opaque. B, drawn after it at the same place, is transparent except its center:
    ///     it covers only (1, 1), so A shows 7 of 8 and B 1 of 1. C, wholly transparent, has no opaque pixel and is not
    ///     shown at any share. Near miss: counting the bitmap's area (A would have 9 pixels, all covered by B's box).
    /// </summary>
    [Fact]
    public void Measure_TransparentPixelsNeitherShowNorCover()
    {
        var objects = Objects(3);
        var a = Solid(3, 3);
        a.Indices[0] = 0;
        var b = new IndexedBitmap(3, 3, new byte[9]);
        b.Indices[4] = 9;
        var cover = FalloutMapCover.Measure(
        [
            Place(objects[0], a, 0, 0),
            Place(objects[1], b, 0, 0),
            Place(objects[2], new IndexedBitmap(2, 2, new byte[4]), 5, 5)
        ], IndexZeroTransparent, TestContext.Current.CancellationToken);

        Assert.Equal(new FalloutMapSpriteCover(8, 7), cover[0]);
        Assert.Equal(new FalloutMapSpriteCover(1, 1), cover[1]);
        Assert.Equal(new FalloutMapSpriteCover(0, 0), cover[2]);
        Assert.False(cover[2].ShowsAtLeast(0));
    }

    /// <summary>
    ///     The owner buffer works in bands of <see cref="FalloutMapCover.BandRows" /> rows, and the counts do not depend
    ///     on them. A is 2 x 300 at (0, -10), rows -10 to 289: 600 pixels. B, 1 x 200 at (1, 50), covers 200 of them in
    ///     column 1, across two band edges. C, 1 x 1 at (0, 289), covers A's last pixel, in the last band. So A shows 399
    ///     of 600, and B and C show all of theirs. A's 600 opaque pixels are themselves summed band by band (rows -10 to
    ///     117, 118 to 245, 246 to 289: 256 + 256 + 88). The band height is checked to make B cross a band edge, so this
    ///     test exercises the banding. Near miss: counting the first band only (A would show 256 - 68 = 188 of 256).
    /// </summary>
    [Fact]
    public void Measure_IsExactAcrossBands()
    {
        Assert.InRange(FalloutMapCover.BandRows, 1, 199);
        var objects = Objects(3);
        var cover = FalloutMapCover.Measure(
        [
            Place(objects[0], Solid(2, 300), 0, -10),
            Place(objects[1], Solid(1, 200), 1, 50),
            Place(objects[2], Solid(1, 1), 0, 289)
        ], IndexZeroTransparent, TestContext.Current.CancellationToken);

        Assert.Equal(new FalloutMapSpriteCover(600, 399), cover[0]);
        Assert.Equal(new FalloutMapSpriteCover(200, 200), cover[1]);
        Assert.Equal(new FalloutMapSpriteCover(1, 1), cover[2]);
    }

    /// <summary>
    ///     Sixty random bitmaps (1 to 40 wide, 1 to 160 tall, about 30 % transparent, spread over several bands and
    ///     overlapping) agree with a naive painter: every opaque pixel written into a dictionary back to front, then each
    ///     bitmap's pixels that still name it counted. The painter shares no code with the measure.
    /// </summary>
    /// <param name="seed">The scene's seed.</param>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void Measure_AgreesWithANaivePainter(int seed)
    {
        const int count = 60;
        var random = new Random(seed);
        var objects = Objects(count);
        var placements = new List<FalloutMapSpritePlacement>(count);
        for (var i = 0; i < count; i++)
        {
            var width = random.Next(1, 41);
            var height = random.Next(1, 161);
            var indices = new byte[width * height];
            for (var p = 0; p < indices.Length; p++)
            {
                indices[p] = random.NextDouble() < 0.3 ? (byte)0 : (byte)random.Next(1, 256);
            }

            placements.Add(Place(objects[i], new IndexedBitmap(width, height, indices), random.Next(-50, 251),
                random.Next(-100, 401)));
        }

        var cover = FalloutMapCover.Measure(placements, IndexZeroTransparent, TestContext.Current.CancellationToken);

        Assert.Equal(Paint(placements), Enumerable.Range(0, cover.Count).Select(index => cover[index]));
        Assert.Contains(Enumerable.Range(0, cover.Count), index => cover[index].Covered > 0);
    }

    /// <summary>
    ///     A frame reaching more than <see cref="FalloutMapCover.LatticeMargin" /> (1,024) pixels past the 100 x 100 floor
    ///     lattice is refused with the object named; one ending exactly on the limit is measured. The lattice's right edge
    ///     is 7,984 (tile (0, 99): -16 + 48 x 99 + 32 x 99, plus its 80-pixel width), so a 1 x 1 frame at x 9,007 ends on
    ///     the limit and one at x 9,008 passes it. The top edge is -1,190 (tile (0, 0): -2 - 12 x 99), so a frame whose top
    ///     is -2,215 passes it. The objects are the walls on hexes 0 to 2. Near misses: no bound (a malformed offset would
    ///     grow the owner buffer without limit), and an off-by-one at the edge (the frame at 9,007 would be refused).
    /// </summary>
    [Fact]
    public void Measure_RefusesAFrameFarPastTheLattice_NamingItsObject()
    {
        Assert.Equal(1024, FalloutMapCover.LatticeMargin);
        var objects = Objects(3);
        var token = TestContext.Current.CancellationToken;

        var edge = FalloutMapCover.Measure([Place(objects[0], Solid(1, 1), 9007, 0)], IndexZeroTransparent, token);
        var right = Assert.Throws<InvalidDataException>(() =>
            FalloutMapCover.Measure([Place(objects[1], Solid(1, 1), 9008, 0)], IndexZeroTransparent, token));
        var above = Assert.Throws<InvalidDataException>(() => FalloutMapCover.Measure(
            [Place(objects[0], Solid(1, 1), 0, 0), Place(objects[2], Solid(1, 1), 0, -2215)], IndexZeroTransparent,
            token));

        Assert.Equal(new FalloutMapSpriteCover(1, 1), edge[0]);
        Assert.Contains("hex 1 ", right.Message, StringComparison.Ordinal);
        Assert.Contains("hex 2 ", above.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Nothing to measure is an empty cover, and a zero-sized bitmap counts nothing. An object is found by reference:
    ///     the same record parsed a second time is a different object, which the cover does not hold. Near miss: a lookup
    ///     by the object's fields, which would find the stranger.
    /// </summary>
    [Fact]
    public void Measure_OfNothing_IsEmpty_AndObjectsAreFoundByReference()
    {
        var objects = Objects(1);
        var stranger = Objects(1)[0];

        var empty = FalloutMapCover.Measure([], IndexZeroTransparent, TestContext.Current.CancellationToken);
        var flat = FalloutMapCover.Measure([Place(objects[0], new IndexedBitmap(0, 0, []), 7, 7)], IndexZeroTransparent,
            TestContext.Current.CancellationToken);

        Assert.Equal(0, empty.Count);
        Assert.Equal(-1, empty.IndexOf(objects[0]));
        Assert.True(flat.TryGet(objects[0], out var measured));
        Assert.Equal(new FalloutMapSpriteCover(0, 0), measured);
        Assert.False(flat.TryGet(stranger, out _));
        Assert.Equal(-1, flat.IndexOf(stranger));
    }

    /// <summary>
    ///     A share is of the opaque pixels, inclusive: 10 of 40 shows a quarter, 9 of 40 does not, and an object with no
    ///     opaque pixel shows no share at all.
    /// </summary>
    [Fact]
    public void ShowsAtLeast_IsAShareOfTheOpaquePixels()
    {
        Assert.True(new FalloutMapSpriteCover(40, 10).ShowsAtLeast(0.25));
        Assert.False(new FalloutMapSpriteCover(40, 9).ShowsAtLeast(0.25));
        Assert.True(new FalloutMapSpriteCover(16, 16).ShowsAtLeast(1));
        Assert.False(new FalloutMapSpriteCover(0, 0).ShowsAtLeast(0));
        Assert.Equal(31, new FalloutMapSpriteCover(40, 9).Covered);
    }

    /// <summary>The naive painter: each opaque pixel names its last writer; each bitmap counts the pixels that name it.</summary>
    private static List<FalloutMapSpriteCover> Paint(List<FalloutMapSpritePlacement> placements)
    {
        var owner = new Dictionary<(int X, int Y), int>();
        for (var i = 0; i < placements.Count; i++)
        {
            foreach (var pixel in OpaquePixels(placements[i]))
            {
                owner[pixel] = i;
            }
        }

        return placements.Select((placed, index) =>
        {
            var opaque = OpaquePixels(placed).ToList();
            return new FalloutMapSpriteCover(opaque.Count, opaque.Count(pixel => owner[pixel] == index));
        }).ToList();
    }

    private static IEnumerable<(int X, int Y)> OpaquePixels(FalloutMapSpritePlacement placed)
    {
        var bitmap = placed.Bitmap;
        for (var y = 0; y < bitmap.Height; y++)
        {
            for (var x = 0; x < bitmap.Width; x++)
            {
                if (bitmap.Indices[y * bitmap.Width + x] != 0)
                {
                    yield return (placed.Left + x, placed.Top + y);
                }
            }
        }
    }

    private static FalloutMapSpritePlacement Place(FalloutMapObject item, IndexedBitmap bitmap, int left, int top)
    {
        return new FalloutMapSpritePlacement(item, bitmap, left, top);
    }

    /// <summary>A bitmap of one opaque index.</summary>
    private static IndexedBitmap Solid(int width, int height)
    {
        var indices = new byte[width * height];
        indices.AsSpan().Fill(5);
        return new IndexedBitmap(width, height, indices);
    }

    /// <summary>Distinct objects: walls on hexes 0 to count - 1 of a synthetic map's elevation 0.</summary>
    private static IReadOnlyList<FalloutMapObject> Objects(int count)
    {
        var map = new FalloutWorldTestData.MapBuilder(19, "COVER.MAP", 0xC, 0, 0, 0);
        map.Objects(0, [.. Enumerable.Range(0, count)
            .Select(static hex => FalloutWorldTestData.Placed(hex, 0x03000000, 0x03000001, 0, extra: new byte[4]))]);
        return FalloutMapFile.Parse(map.Build(true), "COVER.MAP", static _ => null).Elevations[0].Objects;
    }
}
