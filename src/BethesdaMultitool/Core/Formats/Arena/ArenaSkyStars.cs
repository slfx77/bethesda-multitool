using System.Collections.ObjectModel;
using BethesdaMultitool.Core.Formats.Arena.Generation;

namespace BethesdaMultitool.Core.Formats.Arena;

/// <summary>One entry of ACD.EXE's star field: a point and either one STARn.IMG or a cluster of single pixels.</summary>
/// <param name="X">The point's x, +-(0x800 + (r &amp; 0xFFF)).</param>
/// <param name="Y">The point's y.</param>
/// <param name="Z">The point's z.</param>
/// <param name="Image">The image, 0 to 7 for STAR1.IMG to STAR8.IMG, or -1 for a cluster.</param>
/// <param name="Cluster">A cluster's pixels: the offset from the point and the palette index; empty for an image.</param>
internal readonly record struct ArenaSkyStar(
    short X,
    short Y,
    short Z,
    int Image,
    ReadOnlyCollection<(short Dx, short Dy, byte Color)> Cluster)
{
    /// <summary>Whether the entry is a cluster of pixels rather than an image.</summary>
    public bool IsCluster => Image < 0;
}

/// <summary>
///     ACD.EXE's star field (0000:E77A, at the end of the sky objects loader 0000:E5C9; verifier claim re-12, 40 of 40
///     entries and 112 of 112 cluster pixels against the game's own table): 40 entries from the random generator 0000:6E10
///     (<see cref="ArenaRandom" />) seeded with the executable's star seed, the same for every game and place.
/// </summary>
/// <remarks>
///     Each draw is a fresh call of 0000:6E10, in this order (review R-23): x, y and z, each a = (r &amp; 0xFFF) + 0x800,
///     negated when a &amp; 2; then the kind, an image when r &amp; 3 is 0, else a cluster; for an image the number n =
///     r &amp; 7, drawn again while n is 5 to 7 and already used (STAR6 to STAR8 at most once each, STAR1 to STAR5 any
///     number of times); for a cluster the count (r &amp; 3) + 2, then per pixel dx = w16(r) &gt;&gt; 9 and dy = w16(r)
///     &gt;&gt; 9 (arithmetic shifts of the signed word) and the color 0x40 + r % 10. Retail (seed 0x12345679): 9 images
///     (STAR6, STAR7 and STAR8 once each), 31 clusters, 112 pixels; the unsigned shift matches 36 of the 112.
/// </remarks>
internal static class ArenaSkyStars
{
    /// <summary>The field's entries.</summary>
    public const int Count = 40;

    /// <summary>The star images STAR1.IMG to STAR8.IMG.</summary>
    public const int Images = 8;

    /// <summary>The first image number (0-based) that may appear only once (STAR6).</summary>
    public const int FirstSingleImage = 5;

    /// <summary>Builds the field (see the type remarks).</summary>
    /// <param name="seed">The executable's star seed (<see cref="ArenaSkyTables.StarSeed" />).</param>
    /// <returns>The 40 entries in the game's order.</returns>
    public static IReadOnlyList<ArenaSkyStar> Build(uint seed)
    {
        var random = new ArenaRandom(seed);
        var used = new bool[Images];
        var stars = new ArenaSkyStar[Count];
        for (var entry = 0; entry < Count; entry++)
        {
            var x = Coordinate(random);
            var y = Coordinate(random);
            var z = Coordinate(random);
            if ((random.Next() & 3) == 0)
            {
                int image;
                do
                {
                    image = random.Next() & 7;
                } while (image >= FirstSingleImage && used[image]);

                if (image >= FirstSingleImage)
                {
                    used[image] = true;
                }

                stars[entry] = new ArenaSkyStar(x, y, z, image, ReadOnlyCollection<(short Dx, short Dy, byte Color)>.Empty);
                continue;
            }

            var pixels = new (short Dx, short Dy, byte Color)[(random.Next() & 3) + 2];
            for (var pixel = 0; pixel < pixels.Length; pixel++)
            {
                var dx = (short)(unchecked((short)random.Next()) >> 9);
                var dy = (short)(unchecked((short)random.Next()) >> 9);
                pixels[pixel] = (dx, dy, (byte)(0x40 + random.Next() % 10));
            }

            stars[entry] = new ArenaSkyStar(x, y, z, -1, Array.AsReadOnly(pixels));
        }

        return Array.AsReadOnly(stars);
    }

    /// <summary>One coordinate: a = (r &amp; 0xFFF) + 0x800, negated when a &amp; 2 (0000:E83D).</summary>
    private static short Coordinate(ArenaRandom random)
    {
        var a = (random.Next() & 0xFFF) + 0x800;
        return (short)((a & 2) != 0 ? -a : a);
    }
}
