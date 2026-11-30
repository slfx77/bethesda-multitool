using System.Buffers.Binary;
using BethesdaMultitool.Core.Modeling.Scene.Travels;
using BethesdaMultitool.Core.Worlds.Travels;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Travels;

/// <summary>
///     The game lens's side art in the fade (<see cref="TravelsSceneFade" />, <see cref="TravelsSceneFadeTable" />) and in
///     a wall face (<see cref="TravelsSceneWallFace.WithLensArt" />), over the synthetic Stormhold pictures of
///     <see cref="TravelsGameLensArtTests" />: the wall's palette light image is the atlas, the art's palette entries do
///     not fade, the art map is the art's own, and a wall face spans the atlas's ordinary half.
/// </summary>
public sealed class TravelsGameLensFadeTests
{
    private const int MapTwo = 2;

    /// <summary>
    ///     A face with a side art: its image is the atlas (twice the art's width), it spans half of it, and the art's
    ///     metrics carry that span to the geometry; without the art the face spans its repeat and the metrics carry no
    ///     span. A face that repeats its picture across a cell is refused. Catches a face left on u 0 to 1 (it would
    ///     show the art beside the tile on every wall).
    /// </summary>
    [Fact]
    public void AFaceWithASideArt_SpansTheAtlasesOrdinaryHalf()
    {
        var (_, plain, lens, sideArt) = Arts();

        Assert.Null(plain.WallFace.LensArt);
        Assert.Equal(1f, plain.WallFace.Span);
        Assert.Null(plain.Metrics.WallSpan);
        Assert.Same(sideArt, lens.WallFace.LensArt);
        Assert.Equal((sideArt.AtlasWidth, sideArt.Height), (lens.WallFace.ImageWidth, lens.WallFace.ImageHeight));
        Assert.Equal(4 * sideArt.AtlasWidth * sideArt.Height, lens.WallFace.ImageRgba().Length);
        Assert.Equal(TravelsSceneLensArt.Span, lens.WallFace.Span);
        Assert.Equal(0.5f, lens.Metrics.WallSpan);
        Assert.Equal(1, lens.Metrics.WallRepeat);

        // The geometry takes the span (TravelsSceneGeometry.Build, as the scene builds it): every wall quad of a short
        // corridor runs u 0 to 0.5 from the lens's metrics, and 0 to the repeat from the plain ones.
        var grid = BethesdaMultitool.Tests.Core.Formats.Travels.View.TravelsViewTestWorlds.RockExcept(5,
            [(2, 1), (2, 2), (2, 3)]);
        var lensWalls = TravelsSceneGeometry.Build(grid, static (_, _) => Rock, lens.Metrics).Walls;
        var plainWalls = TravelsSceneGeometry.Build(grid, static (_, _) => Rock, plain.Metrics).Walls;
        Assert.NotEmpty(lensWalls);
        Assert.Equal(lensWalls.Count, plainWalls.Count);
        Assert.All(lensWalls, static quad => Assert.Equal(0.5f, MaxU(quad)));
        Assert.All(plainWalls, quad => Assert.Equal((float)plain.Metrics.WallRepeat, MaxU(quad)));

        var repeated = plain.WallFace with { Repeat = 2 };
        Assert.Throws<InvalidOperationException>(() => repeated.WithLensArt(sideArt));
    }

    /// <summary>
    ///     The fade of a face with a side art: the wall's image is the atlas; the depth scale's art map names that
    ///     image and is the art's own (sheet mapping 0 and 1, the mirror column 90 + half the gap, the art's point);
    ///     in the wall's table an ordinary palette entry is darker in a far row than at the eye while every art entry
    ///     holds its own color in every row but the first (the black stop and beyond, where the game draws nothing:
    ///     black); the atlas's guard columns hold the ordinary picture with ordinary entries; the table the fade
    ///     draws for the wall is exactly those codes, and only the side art's sheet reads it. Without the side art
    ///     (the control) the art map is the brick-lines tile's (the given sheet mapping) and no entry is unfaded.
    ///     Catches the art faded a second time, an art map left on the tile's numbers, art shown past the game's
    ///     end, and a wall face's edge reading the art (the bright pixel column of November 30, 2026).
    /// </summary>
    [Fact]
    public void TheFade_ReadsTheArtUnfaded_ThroughTheArtsOwnMap()
    {
        var token = TestContext.Current.CancellationToken;
        var (pictures, plain, lens, sideArt) = Arts();
        var scale = TravelsGameLens.For(TravelsGameLens.Measure(pictures, MapTwo, plain.WallHeight, plain.EyeHeight), 1);
        (string, float, float, float) sheet = (plain.Wall.Picture, -36f, 1f, 90f);

        BethesdaMultitool.Core.Formats.Travels.View.TravelsPicture[][] noCards = [[]];
        var fade = TravelsSceneFade.Build(pictures, [lens], noCards, token, scale, sheet);
        var control = TravelsSceneFade.Build(pictures, [plain], noCards, token, scale, sheet);

        var wall = fade.Sheet(lens).WallFace;
        Assert.NotNull(wall);
        Assert.Equal((sideArt.AtlasWidth, sideArt.Height), (wall.Image.Width, wall.Image.Height));
        var map = fade.Environment.DepthScale?.ArtMap;
        Assert.NotNull(map);
        Assert.Equal(wall.Image.Sha256, map.ImageDigest);
        Assert.Equal((0f, 1f, 90f + TravelsSceneLensArt.Gap / 2, sideArt.PointX, sideArt.PointY),
            (map.SheetA, map.SheetB, map.MirrorX, map.PointX, map.PointY));

        var controlMap = control.Environment.DepthScale?.ArtMap;
        Assert.NotNull(controlMap);
        Assert.Equal((-36f, 1f, 90f), (controlMap.SheetA, controlMap.SheetB, controlMap.MirrorX));
        Assert.NotEqual(fade.Id, control.Id);

        // The table: the atlas palettized as the fade does it, the art's entries from ArtEntry on.
        var face = lens.WallFace;
        var atlas = TravelsSceneFadeTable.TryIndexAtlas("wall", face.ImageWidth, face.ImageHeight, face.ImageRgba(),
            sideArt.AtlasArtFirst, sideArt.AtlasArtLast);
        Assert.NotNull(atlas);
        var (image, artEntry) = atlas.Value;
        Assert.Equal(wall.Image.Sha256, image.Sha256);
        Assert.InRange(artEntry, 1, image.Palette.Length - 1);
        var shade = TravelsSceneShade.Measure(pictures, lens);
        var codes = TravelsSceneFadeTable.Codes(image.Palette, null, shade, shade.WallFaceDivisor, artEntry);
        var eye = TravelsSceneFadeTable.Rows - 1;
        var far = TravelsSceneFadeTable.Rows / 4;
        var brightest = Enumerable.Range(0, artEntry).MaxBy(index => image.Palette[index].G);
        Assert.True(Green(codes, far, brightest) < Green(codes, eye, brightest),
            "An ordinary entry does not fade with depth.");
        for (var index = artEntry; index < image.Palette.Length; index++)
        {
            var entry = image.Palette[index];
            var own = TravelsSceneFadeTable.Code(entry.R, entry.G, entry.B, 1);
            Assert.Equal(own, Code(codes, eye, index));
            Assert.Equal(own, Code(codes, far, index));
            Assert.Equal(own, Code(codes, 1, index));

            // Row 0 is the black stop and every depth beyond it, the far edge of the game's fourth cell: black.
            Assert.Equal(0, Code(codes, 0, index));
        }

        // Without the unfaded range (the control) an art entry fades like any other: darker far away than at the eye.
        var faded = TravelsSceneFadeTable.Codes(image.Palette, null, shade, shade.WallFaceDivisor);

        // The fade's own table for the wall (what the scene draws) holds exactly the unfaded codes, not the control's.
        var drawn = fade.Environment.FindTable(wall.TableId, 0);
        Assert.NotNull(drawn);
        Assert.Equal(codes, drawn.Content.CopyContent());
        Assert.NotEqual(faded, drawn.Content.CopyContent());
        Assert.True(fade.Sheet(lens).ReadsSideArt);
        Assert.False(control.Sheet(plain).ReadsSideArt);
        var brightArt = Enumerable.Range(artEntry, image.Palette.Length - artEntry)
            .MaxBy(index => image.Palette[index].G);
        Assert.True(Green(faded, far, brightArt) < Green(faded, eye, brightArt),
            "Without the unfaded range an art entry does not fade either.");

        // The guard: the atlas's columns at the art half's two ends hold the ordinary picture (its first columns
        // after it, its last before the atlas's end), with ordinary entries, which fade.
        var guard = TravelsSceneLensArt.GuardColumns;
        var atlasWidth = sideArt.AtlasWidth;
        var middleRow = sideArt.Height / 2 * atlasWidth;
        for (var k = 0; k < guard; k++)
        {
            Assert.Equal(image.Indices[middleRow + k], image.Indices[middleRow + sideArt.Width + k]);
            Assert.Equal(image.Indices[middleRow + sideArt.Width - guard + k],
                image.Indices[middleRow + atlasWidth - guard + k]);
            Assert.True(image.Indices[middleRow + sideArt.Width + k] < artEntry, "A guard column holds an art entry.");
            Assert.True(image.Indices[middleRow + atlasWidth - guard + k] < artEntry,
                "A guard column holds an art entry.");
        }

        Assert.True(image.Indices[middleRow + sideArt.AtlasArtFirst] >= artEntry, "The first art column is ordinary.");
        Assert.True(image.Indices[middleRow + sideArt.AtlasArtLast] >= artEntry, "The last art column is ordinary.");
    }

    /// <summary>The synthetic pictures, map 2's lens art without and with its side art, and the side art.</summary>
    private static (BethesdaMultitool.Core.Formats.Travels.View.TravelsViewPictures Pictures, TravelsSceneArt Plain,
        TravelsSceneArt Lens, TravelsSceneLensArt SideArt) Arts()
    {
        var pictures = TravelsGameLensArtTests.SyntheticPictures(dawnstar: false);
        var cut = TravelsSceneArt.Cut(pictures, MapTwo);
        var plain = cut.WithWallFace(cut.WallFace.WithoutEdges());
        var face = plain.WallFace;
        var rows = TravelsGameLens.Measure(pictures, MapTwo, cut.WallHeight, cut.EyeHeight);
        var sideArt = TravelsGameLensArt.Build(pictures, MapTwo, rows, cut.WallHeight, cut.EyeHeight, face.Width,
            face.Height);
        return (pictures, plain, plain.WithWallFace(face.WithLensArt(sideArt)), sideArt);
    }

    private static BethesdaMultitool.Core.Formats.Travels.Generation.TravelsCellBits Rock =>
        BethesdaMultitool.Core.Formats.Travels.Generation.TravelsCellBits.Rock;

    /// <summary>The largest u of a quad's four corners.</summary>
    private static float MaxU(TravelsSceneQuad quad)
    {
        return new[] { quad.UvA.X, quad.UvB.X, quad.UvC.X, quad.UvD.X }.Max();
    }

    private static int Code(byte[] codes, int row, int index)
    {
        return BinaryPrimitives.ReadUInt16LittleEndian(codes.AsSpan((row * TravelsSceneFadeTable.Columns + index) * 2));
    }

    private static int Green(byte[] codes, int row, int index)
    {
        return (Code(codes, row, index) >> 5) & 31;
    }
}
