using BethesdaMultitool.Core.Formats.Png;
using BethesdaMultitool.Core.Formats.Travels.OblivionMobile;
using BethesdaMultitool.Core.Rendering.Level2D;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Rendering.Level2D;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) that the Oblivion mobile floor picture is drawn as the game pre-renders its
///     background, one whole layer after another (javap: English b.b(Graphics) offsets 57 to 334, China 2007-9-20 e.l()
///     and 2007-9-10 d.k() offsets 56 to 332, the layer loop outermost), on each build's unpacked folder.
/// </summary>
/// <remarks>
///     Each probe is a screen point where a HIGHER layer's tile of an EARLIER cell overlaps a LOWER layer's tile of a
///     LATER cell (TestOutput/mobile-20261111/OBL-LOOK/trace/cn0910/TRACE.md, probes (1195, 420) of l03_1 and (220, 215)
///     of l05_1). The expected color is the winning tile's own sheet texel, decoded as the product decodes it; the test
///     first checks the two named tiles' cells, their coverage and that their texels differ, so it fails on the
///     cell-by-cell walk. It does not look for a third covering tile: that none is drawn after the winner was measured
///     once (TestOutput/mobile-20261111/OBL-DRAWORDER/design/probe_pixels-out.txt), and such a tile would show only as
///     a color mismatch at the final assertion.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class OblivionMobileDrawOrderRetailTests
{
    private const string EnglishBuild = "The Elder Scrolls Travels - Oblivion (2006-7-14, J2ME - Final)";

    /// <summary>
    ///     The probes: build, name, level, atlas, the screen point, the floor picture's origin and size, the tile the game
    ///     draws there last (stored .jtm layer, cell, id) and the tile the cell-by-cell walk drew there last.
    /// </summary>
    private static readonly Probe[] Probes =
    [
        new("2006-7-14", "l03_1-gable", "l03_1", "l03_l3.cml", 459, 420, -736, 0, 1_488, 768, 3, 42, 13, 54, 1, 42, 14, 125),
        new("2006-7-14", "l05_1-floor", "l05_1", "l05_l5.cml", -223, 214, -443, -1, 923, 537, 2, 6, 20, 72, 1, 6, 21, 85),
        new("2007-9-20", "l03_1-gable", "l03_1", "l03_l3.cml", 459, 420, -736, 0, 1_488, 768, 3, 42, 13, 54, 1, 42, 14, 125),
        new("2007-9-20", "l05_1-floor", "l05_1", "l05_l5.cml", -223, 214, -443, -1, 923, 537, 2, 6, 20, 72, 1, 6, 21, 85),
        new("2007-9-10", "l03_1-gable", "l03_1", "l03_l3.cml", 459, 420, -736, 0, 1_488, 768, 3, 42, 13, 54, 1, 42, 14, 125),
        new("2007-9-10", "l05_1-floor", "l05_1", "l05_l5.cml", -223, 214, -443, -1, 917, 537, 2, 6, 20, 72, 1, 6, 21, 85)
    ];

    public static TheoryData<string, string> ProbeCases()
    {
        var data = new TheoryData<string, string>();
        foreach (var probe in Probes)
        {
            data.Add(probe.Build, probe.Name);
        }

        return data;
    }

    /// <summary>
    ///     The floor picture shows, at each probe, the winning tile's own texel: the tile of the higher layer and the
    ///     earlier cell. Preconditions, checked first: the two cells hold the two tiles, both frames cover the point,
    ///     neither is mirrored, both texels are opaque and their colors differ. Near miss: the cell-by-cell walk shows the
    ///     other tile's texel, which the preconditions prove different. A third tile drawn after the winner would pass
    ///     the preconditions and fail the last assertion.
    /// </summary>
    [Theory]
    [MemberData(nameof(ProbeCases))]
    public void Floor_ShowsTheTileTheGameDrawsLast(string build, string name)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = Root(build);
        var probe = Probes.Single(row => row.Build == build && row.Name == name);
        var mapName = probe.Level + ".jtm";
        var map = OblivionMobileTileMap.Parse(File.ReadAllBytes(Path.Combine(root, mapName)), mapName);
        var atlas = OblivionMobileAtlas.Parse(File.ReadAllBytes(Path.Combine(root, probe.Atlas)), probe.Atlas);

        var winTile = map.Cell(probe.WinLayer, probe.WinI, probe.WinJ);
        var oldTile = map.Cell(probe.OldLayer, probe.OldI, probe.OldJ);
        Assert.True(winTile == probe.WinTile,
            $"{probe.Name}: layer {probe.WinLayer} cell ({probe.WinI}, {probe.WinJ}) holds {winTile}, not {probe.WinTile}.");
        Assert.True(oldTile == probe.OldTile,
            $"{probe.Name}: layer {probe.OldLayer} cell ({probe.OldI}, {probe.OldJ}) holds {oldTile}, not {probe.OldTile}.");
        var winner = Texel(root, atlas, probe.WinTile, probe.WinI, probe.WinJ, probe.ScreenX, probe.ScreenY);
        var before = Texel(root, atlas, probe.OldTile, probe.OldI, probe.OldJ, probe.ScreenX, probe.ScreenY);
        Assert.True(winner.A == 255, $"{probe.Name}: the winning texel's alpha is {winner.A}, not 255.");
        Assert.True(before.A == 255, $"{probe.Name}: the old winner's texel alpha is {before.A}, not 255.");
        Assert.True((winner.R, winner.G, winner.B) != (before.R, before.G, before.B),
            $"{probe.Name}: both tiles show ({winner.R}, {winner.G}, {winner.B}); the probe cannot tell the orders apart.");

        var source = OblivionMobileLevel2DSource.ForMap(map, atlas, sheetPath => LoadSheet(root, sheetPath));
        var placed = source.RenderPlaced(Level2DLayer.Floor);
        Assert.True(placed.HasValue, $"{probe.Level} draws no Floor picture.");
        var picture = placed.Value;
        Assert.Equal((probe.OriginX, probe.OriginY, probe.Width, probe.Height),
            (picture.ScreenX, picture.ScreenY, picture.Render.Width, picture.Render.Height));
        var offset = ((probe.ScreenY - picture.ScreenY) * picture.Render.Width + probe.ScreenX - picture.ScreenX) * 4;
        var rgba = picture.Render.Rgba;
        Assert.Equal(winner, (rgba[offset], rgba[offset + 1], rgba[offset + 2], rgba[offset + 3]));
    }

    /// <summary>
    ///     The texel a tile shows at a screen point: its frame placed by <see cref="OblivionMobileIsometric.TileOrigin(int, int, OblivionMobileFrame)" />,
    ///     its sheet decoded through its entry's palette pairs as the 2D source decodes it.
    /// </summary>
    private static (byte R, byte G, byte B, byte A) Texel(string root, OblivionMobileAtlas atlas, byte tile, int i, int j,
        int screenX, int screenY)
    {
        if (!atlas.TryGetTileEntry(tile, out var frame, out var entry))
        {
            throw new InvalidOperationException($"The atlas defines no tile {tile}.");
        }

        Assert.False(frame.Mirror, $"tile {tile} is mirrored; the probe assumes an unmirrored frame.");
        var (left, top) = OblivionMobileIsometric.TileOrigin(i, j, frame);
        var column = screenX - left;
        var line = screenY - top;
        Assert.True(column >= 0 && column < frame.Width && line >= 0 && line < frame.Height,
            $"tile {tile} of cell ({i}, {j}) does not cover screen ({screenX}, {screenY}).");
        var bytes = LoadSheet(root, entry.Path) ??
                    throw new InvalidOperationException($"The sheet {entry.Path} of tile {tile} is missing.");
        var sheet = PngImageDecoder.Decode(entry.ApplyPalettePairs(bytes));
        var at = ((frame.SourceY + line) * sheet.Width + frame.SourceX + column) * 4;
        var pixels = sheet.Pixels;
        return (pixels[at], pixels[at + 1], pixels[at + 2], pixels[at + 3]);
    }

    /// <summary>The build's unpacked folder; skips when it is not staged.</summary>
    private static string Root(string build)
    {
        var root = build == "2006-7-14"
            ? RealAssetPaths.SampleDirectory(Path.Combine("Builds", EnglishBuild, "Unpacked"))
            : RealAssetPaths.Travels.OblivionMobileChinaRoot(build);
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("the Oblivion mobile " + build + " folder"));
        return root;
    }

    /// <summary>A sheet's bytes from the folder by its file name, or null when the file is missing.</summary>
    private static byte[]? LoadSheet(string root, string sheetPath)
    {
        var file = Path.Combine(root, OblivionMobileAtlasPairing.FileNameOf(sheetPath));
        return File.Exists(file) ? File.ReadAllBytes(file) : null;
    }

    /// <summary>One probe row (see <see cref="Probes" />).</summary>
    private sealed record Probe(
        string Build,
        string Name,
        string Level,
        string Atlas,
        int ScreenX,
        int ScreenY,
        int OriginX,
        int OriginY,
        int Width,
        int Height,
        int WinLayer,
        int WinI,
        int WinJ,
        byte WinTile,
        int OldLayer,
        int OldI,
        int OldJ,
        byte OldTile);
}
