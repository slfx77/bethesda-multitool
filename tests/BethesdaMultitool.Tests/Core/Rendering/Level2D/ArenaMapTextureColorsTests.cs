using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Rendering.Level2D;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Rendering.Level2D;

/// <summary>
///     The Arena 2D map colors (<see cref="ArenaMapTextureColors" />, owner decision 2026-10-09): the average of a texture's
///     opaque texels, and which texture each plane's word draws with, on a synthetic .INF and images of one known color each.
///     The expected colors are the fixture's own, never the code's: each image is a solid color, so its average is that color.
/// </summary>
/// <remarks>
///     The fixture .INF: FLOOR.IMG slot 0 (also <c>*BOXCAP 1</c>), WALL.IMG slot 1, PIT.IMG slot 2 (<c>*DRYCHASM</c>),
///     SWATER.IMG slot 3 (<c>*WETCHASM</c>, the pit's wall, not its surface) and GONE.IMG slot 4, for which the source holds
///     no image. The surfaces: WATERANI.RCI and LAVAANI.RCI.
/// </remarks>
public sealed class ArenaMapTextureColorsTests
{
    private const string InfText =
        "@FLOORS\r\n*BOXCAP 1\r\nFLOOR.IMG\r\n\r\n@WALLS\r\nWALL.IMG\r\n*DRYCHASM\r\nPIT.IMG\r\n*WETCHASM\r\n" +
        "SWATER.IMG\r\nGONE.IMG\r\n";

    private static readonly (byte R, byte G, byte B) Black = (0, 0, 0);
    private static readonly (byte R, byte G, byte B) FloorColor = (10, 20, 30);
    private static readonly (byte R, byte G, byte B) WallColor = (40, 50, 60);
    private static readonly (byte R, byte G, byte B) PitColor = (70, 80, 90);
    private static readonly (byte R, byte G, byte B) WetChasmWallColor = (5, 5, 5);
    private static readonly (byte R, byte G, byte B) WaterColor = (25, 44, 63);
    private static readonly (byte R, byte G, byte B) LavaColor = (195, 63, 13);

    /// <summary>The names the unresolved wall voxel is counted under.</summary>
    private static readonly string[] GoneName = ["GONE.IMG"];

    /// <summary>
    ///     A 2 x 2 texture through a palette whose index 0 is transparent: indices 1, 2, 3 and 0 give (10, 20, 30),
    ///     (40, 50, 60), (100, 110, 121) and a transparent (250, 250, 250). The average leaves the transparent texel out:
    ///     (150 / 3, 180 / 3, 211 / 3) = (50, 60, 70.33), so (50, 60, 70). Control: counting it as well gives (100, 108,
    ///     115), which the assertion refuses.
    /// </summary>
    [Fact]
    public void Average_OfA2x2Texture_LeavesOutItsTransparentTexel()
    {
        var rgb = new byte[Palette.RgbByteCount];
        SetEntry(rgb, 0, 250, 250, 250);
        SetEntry(rgb, 1, 10, 20, 30);
        SetEntry(rgb, 2, 40, 50, 60);
        SetEntry(rgb, 3, 100, 110, 121);
        var palette = Palette.FromRgb8(rgb).WithTransparentIndex(0);
        var texture = new IndexedBitmap(2, 2, [1, 2, 3, 0]).ToDecodedTexture(palette);

        var average = Assert.NotNull(ArenaMapTextureColors.Average(texture));

        Assert.Equal(Rgb(50, 60, 70), average);
        Assert.NotEqual(Rgb(100, 108, 115), average);
    }

    /// <summary>
    ///     Each channel's mean is rounded half up: texels (10, 0, 255) and (11, 1, 254) average (10.5, 0.5, 254.5), so
    ///     (11, 1, 255); truncation would give (10, 0, 254). A texture without an opaque texel has no average.
    /// </summary>
    [Fact]
    public void Average_RoundsHalfUp_AndIsNullWithoutAnOpaqueTexel()
    {
        byte[] pixels = [10, 0, 255, 255, 11, 1, 254, 255];
        byte[] clear = [10, 0, 255, 0, 11, 1, 254, 128];

        Assert.Equal(Rgb(11, 1, 255), Assert.NotNull(ArenaMapTextureColors.Average(pixels)));
        Assert.Null(ArenaMapTextureColors.Average(clear));
    }

    /// <summary>
    ///     Each plane's word takes its texture's average as the 3D scene resolves it: FLOR's high byte (0x0005 is id 0,
    ///     FLOOR.IMG; its low byte, a FLOR flat, plays no part) and an id at or past 64 wrapping as the mesher wraps it
    ///     (0x41 is 65, so id 1, WALL.IMG); a MAP1 solid wall 0x0202 (id 2 - 1, WALL.IMG); a raised platform 0x0810 its
    ///     <c>*BOXCAP</c> top (cap 1, FLOOR.IMG); a MAP2 storey 0x0002 (id 1, WALL.IMG). Empty MAP1 and MAP2 words stay
    ///     black; a MAP1 flat keeps its diagnostic hue. Each slot is decoded once however many voxels draw with it.
    /// </summary>
    [Fact]
    public void ColorOf_TakesEachWordsTextureAverage_AsThe3DSceneResolvesIt()
    {
        var source = new FakeTextures();
        var colors = new ArenaMapTextureColors(Textures(), source);

        Assert.Equal(FloorColor, colors.ColorOf(ArenaMapPlane.Floor, 0x0005));
        Assert.Equal(WallColor, colors.ColorOf(ArenaMapPlane.Floor, 0x4100));
        Assert.Equal(WallColor, colors.ColorOf(ArenaMapPlane.Map1, 0x0202));
        Assert.Equal(FloorColor, colors.ColorOf(ArenaMapPlane.Map1, 0x0810));
        Assert.Equal(WallColor, colors.ColorOf(ArenaMapPlane.Map2, 0x0002));
        Assert.Equal(Black, colors.ColorOf(ArenaMapPlane.Map1, 0));
        Assert.Equal(Black, colors.ColorOf(ArenaMapPlane.Map2, 0));
        Assert.Equal(VoxelLayerRasterizer.ColorFor(0x8001), colors.ColorOf(ArenaMapPlane.Map1, 0x8001));

        var floor = colors.CensusOf(ArenaMapPlane.Floor);
        var walls = colors.CensusOf(ArenaMapPlane.Map1);
        var upper = colors.CensusOf(ArenaMapPlane.Map2);
        Assert.Equal((2, 0, 0, 0), (floor.Textured, floor.Empty, floor.Unresolved, floor.Untextured));
        Assert.Equal((2, 1, 0, 1), (walls.Textured, walls.Empty, walls.Unresolved, walls.Untextured));
        Assert.Equal((1, 1, 0, 0), (upper.Textured, upper.Empty, upper.Unresolved, upper.Untextured));
        Assert.Equal(1, source.Requests.Count(static name => name == "FLOOR.IMG"));
        Assert.Equal(1, source.Requests.Count(static name => name == "WALL.IMG"));
    }

    /// <summary>
    ///     The 2D presentation rule for chasms: a wet chasm (FLOR 0x0D) is frame 0 of WATERANI.RCI, not the .INF's
    ///     <c>*WETCHASM</c> texture (SWATER.IMG, the pit's wall, which is never asked for); a lava chasm (0x0E) is frame 0 of
    ///     LAVAANI.RCI, though this .INF declares no <c>*LAVACHASM</c>; a dry chasm (0x0C) is its <c>*DRYCHASM</c> texture.
    /// </summary>
    [Fact]
    public void ColorOf_Chasms_FollowTheTwoDimensionalPresentationRule()
    {
        var source = new FakeTextures();
        var colors = new ArenaMapTextureColors(Textures(), source);

        Assert.Equal(WaterColor, colors.ColorOf(ArenaMapPlane.Floor, 0x0D00));
        Assert.Equal(LavaColor, colors.ColorOf(ArenaMapPlane.Floor, 0x0E07));
        Assert.Equal(PitColor, colors.ColorOf(ArenaMapPlane.Floor, 0x0C00));
        Assert.NotEqual(WetChasmWallColor, colors.ColorOf(ArenaMapPlane.Floor, 0x0D00));
        Assert.DoesNotContain("SWATER.IMG", source.Requests);
        Assert.Equal(1, source.Requests.Count(static name => name == ArenaMapTextureColors.WaterSurfaceName));
        Assert.Contains(ArenaMapTextureColors.LavaSurfaceName, source.Requests);
        Assert.Equal(4, colors.CensusOf(ArenaMapPlane.Floor).Textured);
    }

    /// <summary>
    ///     A voxel whose texture does not resolve keeps its diagnostic hue and is counted under what failed: the wall
    ///     0x0505 (id 4, GONE.IMG, which the source cannot supply); a wet chasm when the source holds no WATERANI.RCI; a
    ///     dry chasm when the .INF declares no <c>*DRYCHASM</c>; every voxel when the level has no .INF.
    /// </summary>
    [Fact]
    public void ColorOf_AnUnresolvedTexture_FallsBackToTheDiagnosticHue_AndIsCounted()
    {
        var colors = new ArenaMapTextureColors(Textures(), new FakeTextures());

        Assert.Equal(VoxelLayerRasterizer.ColorFor(0x0505), colors.ColorOf(ArenaMapPlane.Map1, 0x0505));
        var walls = colors.CensusOf(ArenaMapPlane.Map1);
        Assert.Equal(1, walls.Unresolved);
        Assert.Equal(0, walls.Textured);
        Assert.Equal(GoneName, walls.UnresolvedNames);
        Assert.Contains("GONE.IMG", walls.Describe(), StringComparison.Ordinal);

        var dry = new FakeTextures();
        dry.Surfaces.Clear();
        var withoutSurfaces = new ArenaMapTextureColors(Textures(), dry);
        Assert.Equal(VoxelLayerRasterizer.ColorFor(0x0D00), withoutSurfaces.ColorOf(ArenaMapPlane.Floor, 0x0D00));
        Assert.Contains(ArenaMapTextureColors.WaterSurfaceName, withoutSurfaces.CensusOf(ArenaMapPlane.Floor).UnresolvedNames);

        var noDryChasm = ArenaInfVoxelTextures.FromInf(
            ArenaInfFile.ParseText("@FLOORS\r\nFLOOR.IMG\r\n\r\n@WALLS\r\nWALL.IMG\r\n", "PLAIN.INF"));
        var undeclared = new ArenaMapTextureColors(noDryChasm, new FakeTextures());
        Assert.Equal(VoxelLayerRasterizer.ColorFor(0x0C00), undeclared.ColorOf(ArenaMapPlane.Floor, 0x0C00));
        Assert.Contains("*DRYCHASM", undeclared.CensusOf(ArenaMapPlane.Floor).UnresolvedNames);

        var noInf = new ArenaMapTextureColors(null, new FakeTextures());
        Assert.Equal(VoxelLayerRasterizer.ColorFor(0x0202), noInf.ColorOf(ArenaMapPlane.Map1, 0x0202));
        Assert.Contains(ArenaMapTextureColors.NoInfName, noInf.CensusOf(ArenaMapPlane.Map1).UnresolvedNames);
    }

    /// <summary>
    ///     The colored rasterizer keeps the automap orientation (column 0, the wall, on the right) and asks for each voxel
    ///     once; without a texture source it draws every plane byte for byte as the diagnostic rasterizer does (a FLOR word
    ///     0 then falls back to the hue of 0, which is black), so the colors change nothing where nothing resolves.
    /// </summary>
    [Fact]
    public void RasterizeAutomap_WithColors_KeepsTheOrientation_AndWithoutASourceIsTheDiagnosticRaster()
    {
        ushort[] walls = [0x0202, 0, 0x8001];
        var colors = new ArenaMapTextureColors(Textures(), new FakeTextures());

        var (pixels, width, height, distinct) =
            ArenaMapLevel2DSource.RasterizeAutomap(walls, 3, 1, 1, colors.For(ArenaMapPlane.Map1));

        Assert.Equal((3, 1, 3), (width, height, distinct));
        Assert.Equal(VoxelLayerRasterizer.ColorFor(0x8001), Pixel(pixels, 0));
        Assert.Equal(Black, Pixel(pixels, 1));
        Assert.Equal(WallColor, Pixel(pixels, 2));
        Assert.Equal(3, colors.CensusOf(ArenaMapPlane.Map1).Textured + colors.CensusOf(ArenaMapPlane.Map1).Empty +
                        colors.CensusOf(ArenaMapPlane.Map1).Untextured);

        ushort[] floor = [0x0000, 0x0100, 0x0D00, 0x0C00];
        foreach (var (plane, voxels) in new[] { (ArenaMapPlane.Floor, floor), (ArenaMapPlane.Map1, walls) })
        {
            var hues = new ArenaMapTextureColors(Textures(), null);
            Assert.Equal(ArenaMapLevel2DSource.RasterizeAutomap(voxels, voxels.Length, 1, 2).Pixels,
                ArenaMapLevel2DSource.RasterizeAutomap(voxels, voxels.Length, 1, 2, hues.For(plane)).Pixels);
        }
    }

    private static ArenaInfVoxelTextures Textures()
    {
        return ArenaInfVoxelTextures.FromInf(ArenaInfFile.ParseText(InfText, "MAP.INF"));
    }

    private static (byte R, byte G, byte B) Rgb(byte red, byte green, byte blue)
    {
        return (red, green, blue);
    }

    private static (byte R, byte G, byte B) Pixel(byte[] rgba, int x)
    {
        return (rgba[x * 4], rgba[x * 4 + 1], rgba[x * 4 + 2]);
    }

    private static void SetEntry(byte[] rgb, int index, byte red, byte green, byte blue)
    {
        rgb[index * 3] = red;
        rgb[index * 3 + 1] = green;
        rgb[index * 3 + 2] = blue;
    }

    /// <summary>A texture source of solid images, recording every request by slot label or file name.</summary>
    private sealed class FakeTextures : IArenaMapTextureSource
    {
        /// <summary>A 2 x 2 opaque image of one color.</summary>
        private static DecodedTexture Solid((byte R, byte G, byte B) color)
        {
            var pixels = new byte[2 * 2 * 4];
            for (var offset = 0; offset < pixels.Length; offset += 4)
            {
                pixels[offset] = color.R;
                pixels[offset + 1] = color.G;
                pixels[offset + 2] = color.B;
                pixels[offset + 3] = byte.MaxValue;
            }

            return DecodedTexture.FromBaseLevel(pixels, 2, 2, false);
        }

        /// <summary>The slot images by label; GONE.IMG is absent.</summary>
        public Dictionary<string, DecodedTexture> Slots { get; } = new(StringComparer.Ordinal)
        {
            ["FLOOR.IMG"] = Solid(FloorColor),
            ["WALL.IMG"] = Solid(WallColor),
            ["PIT.IMG"] = Solid(PitColor),
            ["SWATER.IMG"] = Solid(WetChasmWallColor)
        };

        /// <summary>The surface frames by file name.</summary>
        public Dictionary<string, DecodedTexture> Surfaces { get; } = new(StringComparer.OrdinalIgnoreCase)
        {
            [ArenaMapTextureColors.WaterSurfaceName] = Solid(WaterColor),
            [ArenaMapTextureColors.LavaSurfaceName] = Solid(LavaColor)
        };

        /// <summary>Every request, in order.</summary>
        public List<string> Requests { get; } = [];

        /// <inheritdoc />
        public DecodedTexture? ResolveSlot(ArenaVoxelTextureSlot slot)
        {
            Requests.Add(slot.Label);
            return Slots.GetValueOrDefault(slot.Label);
        }

        /// <inheritdoc />
        public DecodedTexture? ResolveSurface(string fileName)
        {
            Requests.Add(fileName);
            return Surfaces.GetValueOrDefault(fileName);
        }
    }
}
