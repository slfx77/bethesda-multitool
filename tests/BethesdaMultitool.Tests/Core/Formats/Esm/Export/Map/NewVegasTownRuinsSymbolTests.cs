using System.Globalization;
using System.Text.RegularExpressions;
using BethesdaMultitool.Core.Formats.Esm.Enums;
using BethesdaMultitool.Core.Formats.Esm.Export.Map;
using BethesdaMultitool.Core.Formats.Png;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Export.Map;

/// <summary>
///     The New Vegas Town ruins symbol is drawing B of the review card of December 7 (a timber frame still
///     standing, one rafter slid off the roof), revised as the owner asked on December 8: its middle post is
///     a door frame. Points are in the 24-unit tile coordinates of NewVegasMarkerSymbols.svg.
/// </summary>
public class NewVegasTownRuinsSymbolTests
{
    private const BethesdaGame Game = BethesdaGame.FalloutNewVegas;
    private const double TileUnits = 24;

    [Fact]
    public void TheDoorFrameIsTwoJambsAndALintelAroundADoorwayOnTheSill()
    {
        var tile = TownRuinsTile();
        Assert.Equal(0, tile.Alpha(11.25, 16.5)); // left jamb
        Assert.Equal(0, tile.Alpha(15.75, 16.5)); // right jamb
        Assert.Equal(0, tile.Alpha(13.5, 12.75)); // lintel

        // The doorway is a closed opening in the marker color, twice as tall as it is wide, standing on the sill.
        var doorway = tile.OpenArea(13.5, 16.5);
        Assert.False(doorway.TouchesTileEdge);
        Assert.InRange(doorway.Width, 2.5, 3.5);
        Assert.InRange(doorway.Height, 5.5, 6.5);
        Assert.InRange(doorway.Bottom, 19.25, 19.75);
    }

    [Fact]
    public void TheLintelStandsClearOfTheTopPlate()
    {
        // An open row runs between the lintel and the top plate and joins the bays on both sides of the door,
        // so the frame reads as a doorway rather than as posts dividing the wall.
        var tile = TownRuinsTile();
        Assert.Equal(byte.MaxValue, tile.Alpha(13.5, 11.25));
        var aboveLintel = tile.OpenArea(13.5, 11.25);
        Assert.False(aboveLintel.Contains(13.5, 16.5));
        Assert.True(aboveLintel.Contains(8.25, 17)); // left bay, beside the brace
        Assert.True(aboveLintel.Contains(17.25, 17)); // right bay
    }

    [Fact]
    public void OneRafterReachesThePeakAndTheOtherHasSlidOffOverTheWall()
    {
        var tile = TownRuinsTile();
        Assert.Equal(0, tile.Alpha(7.75, 7.25)); // left rafter, halfway to the peak
        Assert.Equal(byte.MaxValue, tile.Alpha(13.2, 4.3)); // nothing runs down from the peak on the right
        Assert.Equal(0, tile.Alpha(17.1, 7.45)); // the slid rafter
        Assert.Equal(0, tile.Alpha(20.4, 8.4)); // its end, past the right wall's outer face at 19.5
    }

    [Fact]
    public void TheSheetTileIsTheVectorDrawing()
    {
        // The PNG is rasterized from the SVG. Every pixel clear of an outline matches the path's nonzero fill:
        // cut out inside the drawing, solid outside it.
        var svg = SourceContract.ReadSource(
            "src", "BethesdaMultitool", "Core", "Formats", "Esm", "Export", "Map", "NewVegasMarkerSymbols.svg");
        var block = SourceContract.Extract(svg, "<!-- 10: Town ruins", "<!-- 11: Urban ruins");
        var path = Regex.Match(block, @"<path[^>]*transform=""translate\(240\)""[^>]*\sd=""([^""]+)""");
        Assert.True(path.Success, "Town ruins is one path, placed in tile 10 with translate(240).");
        var outlines = ParseOutlines(path.Groups[1].Value);

        var tile = TownRuinsTile();
        var pixel = TileUnits / tile.Side;
        var inside = 0;
        var outside = 0;
        var mismatches = new List<string>();
        for (var y = 0; y < tile.Side; y++)
        for (var x = 0; x < tile.Side; x++)
        {
            var point = ((x + 0.5) * pixel, (y + 0.5) * pixel);
            if (outlines.Any(outline => DistanceToOutline(outline, point) < pixel)) continue;

            var cutOut = outlines.Sum(outline => Winding(outline, point)) != 0;
            var expected = cutOut ? byte.MinValue : byte.MaxValue;
            if (cutOut) inside++;
            else outside++;
            if (tile.AlphaAt(x, y) != expected && mismatches.Count < 8)
                mismatches.Add($"pixel ({x}, {y}) has alpha {tile.AlphaAt(x, y)}, the drawing gives {expected}");
        }

        Assert.Empty(mismatches);
        Assert.True(inside > tile.Side * tile.Side / 10, $"Only {inside} pixels checked inside the drawing.");
        Assert.True(outside > tile.Side * tile.Side / 2, $"Only {outside} pixels checked outside the drawing.");
    }

    private static TileImage TownRuinsTile()
    {
        var entry = MapMarkerCatalog.Resolve(Game, (int)MapMarkerType.RuinsTown);
        Assert.Equal("Town Ruins", entry.DisplayName);
        using var provider = new ArchiveFirstMapMarkerIconProvider(Game, Array.Empty<string>());
        var icons = provider.LoadMapIcons(icon => icon.Bytes, out var fromArchive);
        Assert.Equal(0, fromArchive);
        var decoded = PngImageDecoder.Decode(icons[entry.BitmapKey(Game)]);
        Assert.Equal(decoded.Width, decoded.Height);
        return new TileImage(decoded.Pixels, decoded.Width);
    }

    // Absolute M, L, H, V and Z only: the Town ruins drawing is made of straight beams.
    private static List<List<(double X, double Y)>> ParseOutlines(string data)
    {
        var tokens = Regex.Matches(data, @"[A-Za-z]|-?(?:\d+\.?\d*|\.\d+)").Select(match => match.Value).ToArray();
        var outlines = new List<List<(double X, double Y)>>();
        List<(double X, double Y)>? outline = null;
        var command = 'M';
        double x = 0, y = 0;
        var index = 0;

        double Next() => double.Parse(tokens[index++], CultureInfo.InvariantCulture);

        while (index < tokens.Length)
        {
            if (char.IsLetter(tokens[index][0]))
            {
                command = tokens[index++][0];
                Assert.True("MLHVZ".Contains(command), $"Unexpected path command {command}.");
                if (command == 'Z') outline = null;
                continue;
            }

            switch (command)
            {
                case 'M':
                    x = Next();
                    y = Next();
                    outline = [(x, y)];
                    outlines.Add(outline);
                    command = 'L';
                    break;
                case 'L':
                    x = Next();
                    y = Next();
                    Assert.NotNull(outline);
                    outline.Add((x, y));
                    break;
                case 'H':
                    x = Next();
                    Assert.NotNull(outline);
                    outline.Add((x, y));
                    break;
                case 'V':
                    y = Next();
                    Assert.NotNull(outline);
                    outline.Add((x, y));
                    break;
                default:
                    Assert.Fail($"Coordinates follow {command}.");
                    break;
            }
        }

        Assert.NotEmpty(outlines);
        return outlines;
    }

    // Winding number of a closed outline around a point (Dan Sunday's crossing test).
    private static int Winding(List<(double X, double Y)> outline, (double X, double Y) point)
    {
        var winding = 0;
        for (var i = 0; i < outline.Count; i++)
        {
            var a = outline[i];
            var b = outline[(i + 1) % outline.Count];
            var side = (b.X - a.X) * (point.Y - a.Y) - (point.X - a.X) * (b.Y - a.Y);
            if (a.Y <= point.Y && b.Y > point.Y && side > 0) winding++;
            else if (a.Y > point.Y && b.Y <= point.Y && side < 0) winding--;
        }

        return winding;
    }

    private static double DistanceToOutline(List<(double X, double Y)> outline, (double X, double Y) point)
    {
        var nearest = double.MaxValue;
        for (var i = 0; i < outline.Count; i++)
        {
            var a = outline[i];
            var b = outline[(i + 1) % outline.Count];
            var dx = b.X - a.X;
            var dy = b.Y - a.Y;
            var length = dx * dx + dy * dy;
            var t = length > 0 ? Math.Clamp(((point.X - a.X) * dx + (point.Y - a.Y) * dy) / length, 0, 1) : 0;
            var ex = point.X - a.X - t * dx;
            var ey = point.Y - a.Y - t * dy;
            nearest = Math.Min(nearest, Math.Sqrt(ex * ex + ey * ey));
        }

        return nearest;
    }

    /// <summary>One decoded marker tile, addressed in tile units.</summary>
    private sealed class TileImage(byte[] rgba, int side)
    {
        public int Side { get; } = side;

        public byte AlphaAt(int x, int y) => rgba[(y * Side + x) * 4 + 3];

        public byte Alpha(double x, double y) => AlphaAt(ToPixel(x), ToPixel(y));

        public int ToPixel(double units) => (int)Math.Floor(units * Side / TileUnits);

        /// <summary>The 4-connected pixels in the marker color (alpha at least half) around a point.</summary>
        public TileArea OpenArea(double x, double y)
        {
            var start = (X: ToPixel(x), Y: ToPixel(y));
            Assert.True(AlphaAt(start.X, start.Y) >= 128, $"({x}, {y}) is cut out of the tile.");
            var pixels = new HashSet<(int X, int Y)> { start };
            var queue = new Queue<(int X, int Y)>();
            queue.Enqueue(start);
            while (queue.TryDequeue(out var p))
            {
                foreach (var (nx, ny) in new[] { (p.X + 1, p.Y), (p.X - 1, p.Y), (p.X, p.Y + 1), (p.X, p.Y - 1) })
                {
                    if (nx < 0 || ny < 0 || nx >= Side || ny >= Side || AlphaAt(nx, ny) < 128) continue;
                    if (pixels.Add((nx, ny))) queue.Enqueue((nx, ny));
                }
            }

            return new TileArea(this, pixels);
        }
    }

    private sealed class TileArea(TileImage tile, HashSet<(int X, int Y)> pixels)
    {
        public bool TouchesTileEdge =>
            pixels.Any(p => p.X == 0 || p.Y == 0 || p.X == tile.Side - 1 || p.Y == tile.Side - 1);

        public double Width => Units(pixels.Max(p => p.X) - pixels.Min(p => p.X) + 1);

        public double Height => Units(pixels.Max(p => p.Y) - pixels.Min(p => p.Y) + 1);

        public double Bottom => Units(pixels.Max(p => p.Y) + 1);

        public bool Contains(double x, double y) => pixels.Contains((tile.ToPixel(x), tile.ToPixel(y)));

        private double Units(int pixelCount) => pixelCount * TileUnits / tile.Side;
    }
}
