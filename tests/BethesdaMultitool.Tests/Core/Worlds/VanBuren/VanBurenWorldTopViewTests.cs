using System.Numerics;
using BethesdaMultitool.Core.Formats.VanBuren;
using BethesdaMultitool.Core.Rendering.TopDown;
using BethesdaMultitool.Core.Worlds.VanBuren;
using BethesdaMultitool.Tests.Core.Formats.VanBuren;
using Xunit;
using static BethesdaMultitool.Tests.Core.Worlds.VanBuren.VanBurenWorldTestData;

namespace BethesdaMultitool.Tests.Core.Worlds.VanBuren;

/// <summary>
///     The pixels of a Van Buren level drawn from above, over synthetic levels of 4 x 4 world units (64 x 64 pixels at
///     the finest density). Each expected color is worked out by hand from the game's texture-stage arithmetic, and
///     each rule stands beside the near miss that a plausible wrong reading gives.
/// </summary>
public sealed class VanBurenWorldTopViewTests
{
    private const int Side = 64;
    private const uint White = 0xFFFF_FFFF;
    private static readonly (byte, byte, byte) WhiteAmbient = (255, 255, 255);

    /// <summary>The tutorial level's own color, which its surfaces do not take.</summary>
    private static readonly (byte, byte, byte) DimAmbient = (83, 88, 108);

    /// <summary>
    ///     <c>SK_BASE_LM_2X</c> is 2 x texture x light map, capped at white: 100 x 2 x 64/255 = 50.2,
    ///     50 x 2 x 128/255 = 50.2 and 200 x 2 x 1. ⚠ Near misses: the vertex color (a dark blue here) and the map's
    ///     ambient color take no part, and the same product in linear light is another color.
    /// </summary>
    [Fact]
    public async Task ASurfaceWithALightMap_IsTwiceTextureTimesLight()
    {
        var pixels = await DrawAsync(DimAmbient, scene =>
            scene.AddFloor((0, 0, 4, 4), 0, (scene.AddMaterial("SK_BASE_LM_2X"), 1, 1), color: 0xFF10_2030));

        Assert.Equal((50, 50, 255, 255), At(pixels, 32, 32));
    }

    /// <summary>
    ///     <c>BASE_LM</c> also multiplies by the vertex color, and <c>BASE_LM_2X</c> doubles in both stages: 4 x 100 x
    ///     64/255 x 64/255 = 25.2. ⚠ Near misses: one doubling halves the second row, and the map's color would take
    ///     two thirds of every row.
    /// </summary>
    [Theory]
    [InlineData("BASE_LM_2X", 0xFF7F_7F7F, 50, 50, 255)]
    [InlineData("BASE_LM_2X", 0xFF40_4040, 25, 25, 201)]
    [InlineData("BASE_LM", 0xFF7F_7F7F, 12, 12, 100)]
    public async Task ABaseLightMap_AlsoTakesTheVertexColor(string shader, uint color, byte red, byte green, byte blue)
    {
        var pixels = await DrawAsync(DimAmbient, scene =>
            scene.AddFloor((0, 0, 4, 4), 0, (scene.AddMaterial(shader), 1, 1), color: color));

        Assert.Equal((red, green, blue, 255), At(pixels, 32, 32));
    }

    /// <summary>
    ///     A surface without a light map is texture x vertex color (80, 255, 32), doubled when its name says
    ///     <c>_2X</c>; one without a texture is the vertex color. ⚠ Near miss: the product with the map's color, which
    ///     the running game does not show: (204, 25, 102) would turn the first row into (50, 10, 20).
    /// </summary>
    [Theory]
    [InlineData("BASE_2X", 204, 25, 102, 63, 100, 50)]
    [InlineData("BASE", 204, 25, 102, 31, 50, 25)]
    [InlineData("NO_TEXTURE", 204, 25, 102, 80, 255, 32)]
    [InlineData("SK_BASE_LM_2X", 204, 25, 102, 63, 100, 50)]
    [InlineData("BASE_2X", 0, 0, 0, 63, 100, 50)]
    public async Task ASurfaceWithoutALightMap_IsTextureTimesVertexColor(string shader, byte mapRed, byte mapGreen,
        byte mapBlue, byte red, byte green, byte blue)
    {
        var pixels = await DrawAsync((mapRed, mapGreen, mapBlue), scene =>
            scene.AddFloor((0, 0, 4, 4), 0, (scene.AddMaterial(shader), 0, 1), color: 0xFF50_FF20));

        Assert.Equal((red, green, blue, 255), At(pixels, 32, 32));
    }

    /// <summary>
    ///     A light map is filtered between its texels and repeats: over a black and a white one the light is black a
    ///     quarter of the way, white at three quarters, straight between, and half at both edges. ⚠ Near misses: the
    ///     nearest texel, all black left of the middle, and edges that hold their texel.
    /// </summary>
    [Fact]
    public async Task ALightMap_IsFilteredBetweenItsTexels()
    {
        var pixels = await DrawAsync(WhiteAmbient, scene =>
            scene.AddFloor((0, 0, 4, 4), 0, (scene.AddMaterial("SK_BASE_LM_2X"), 2, 1)));

        foreach (var column in (int[])[0, 15, 24, 32, 40, 48, 63])
        {
            var light = 1 - Math.Abs(1 - Math.Abs((column + 0.5) / Side * 2 - 0.5));
            Assert.Equal((byte)Math.Round(100 * 2 * light), At(pixels, column, 20).Red);
        }
    }

    /// <summary>
    ///     North is up: the high Z edge is the picture's top row and high X its right side, from the octree's own
    ///     corner. ⚠ Near miss: a picture whose rows follow Z shows the level upside down, as the app's first plan did.
    /// </summary>
    [Fact]
    public async Task HighZIsTheTopOfThePicture_AndHighXItsRight()
    {
        var box = (new Vector3(-1, 0, -2), new Vector3(3, 4, 2));
        var pixels = await DrawAsync(WhiteAmbient, scene =>
        {
            var plain = scene.AddMaterial("NO_TEXTURE");
            scene.AddFloor((-1, 0, 1, 2), 0, (plain, 0, 0), color: 0xFFFF_0000);
            scene.AddFloor((1, 0, 3, 2), 0, (plain, 0, 0), color: 0xFF00_FF00);
            scene.AddFloor((-1, -2, 1, 0), 0, (plain, 0, 0), color: 0xFF00_00FF);
        }, box: box);

        Assert.Equal((255, 0, 0, 255), At(pixels, 8, 8));
        Assert.Equal((0, 255, 0, 255), At(pixels, 56, 8));
        Assert.Equal((0, 0, 255, 255), At(pixels, 8, 56));
        Assert.Equal((0, 0, 0, 0), At(pixels, 56, 56));
    }

    /// <summary>A texture lies as its coordinates say: the picture's first row at the edge whose V is 0.</summary>
    [Fact]
    public async Task ATexture_KeepsItsRowsAndColumns()
    {
        var pixels = await DrawAsync(WhiteAmbient, scene =>
            scene.AddFloor((0, 0, 4, 4), 0, (scene.AddMaterial("BASE"), 0, 2)));

        Assert.Equal((255, 0, 0, 255), At(pixels, 8, 8));
        Assert.Equal((0, 255, 0, 255), At(pixels, 56, 8));
        Assert.Equal((0, 0, 255, 255), At(pixels, 8, 56));
        Assert.Equal((255, 255, 0, 255), At(pixels, 56, 56));
    }

    /// <summary>
    ///     A face that looks down is not drawn unless its own word calls it two-sided; the material's does not count.
    /// </summary>
    [Theory]
    [InlineData(0x00u, 0x02u, false)]
    [InlineData(0x02u, 0x00u, true)]
    public async Task AFaceThatLooksDown_NeedsATwoSidedWord(uint word, uint materialWord, bool drawn)
    {
        var pixels = await DrawAsync(WhiteAmbient, scene =>
            scene.AddFloor((0, 0, 4, 4), 0, (scene.AddMaterial("NO_TEXTURE", flags: materialWord), 0, 0), word,
                0xFFFF_0000, true));

        Assert.Equal(drawn ? ((byte)255, (byte)0, (byte)0, (byte)255) : default, At(pixels, 32, 32));
    }

    /// <summary>
    ///     Over a red floor stand a blue roof, a green wall and a yellow cutaway. With the roofs on, as the level
    ///     loads, roof and wall are solid and the cutaway is hidden; with them off the roof is gone, the wall lets the
    ///     floor through (102 of 255: 0.4 x green + 0.6 x red) and the cutaway shows.
    /// </summary>
    [Theory]
    [InlineData(VanBurenWorldRoofs.On, 0xFF_0000u, 0x00_00FFu, 0x00_FF00u, 0xFF_0000u)]
    [InlineData(VanBurenWorldRoofs.Lifted, 0xFF_0000u, 0xFF_0000u, 0x99_6600u, 0xFF_FF00u)]
    internal async Task ABuilding_ShowsWhatTheGameShowsInEitherState(VanBurenWorldRoofs roofs, uint floor, uint roof,
        uint wall, uint cutaway)
    {
        var pixels = await DrawAsync(WhiteAmbient, scene =>
        {
            var plain = scene.AddMaterial("NO_TEXTURE");
            scene.AddFloor((0, 0, 4, 4), 0, (plain, 0, 0), color: 0xFFFF_0000);
            scene.AddFloor((1, 0, 2, 4), 3, (plain, 0, 0), 0x30, 0xFF00_00FF);
            scene.AddFloor((2, 0, 3, 4), 2, (plain, 0, 0), 0x28, 0xFF00_FF00);
            scene.AddFloor((3, 0, 4, 4), 1, (plain, 0, 0), 0x24, 0xFFFF_FF00);
        }, roofs);

        Assert.Equal([floor, roof, wall, cutaway], ((int[])[8, 24, 40, 56]).Select(column =>
        {
            var (red, green, blue, alpha) = At(pixels, column, 32);
            Assert.Equal(255, alpha);
            return (uint)((red << 16) | (green << 8) | blue);
        }));
    }

    /// <summary>The opacity of every kind of surface in either state.</summary>
    [Theory]
    [InlineData(0x00u, 255, 255)]
    [InlineData(0x02u, 255, 255)]
    [InlineData(0x04u, 0, 255)]
    [InlineData(0x08u, 255, 102)]
    [InlineData(0x10u, 255, 0)]
    [InlineData(0x18u, 255, 0)]
    public void Opacity_FollowsTheSurfaceWord(uint word, int on, int lifted)
    {
        var flags = new VanBurenSurfaceFlags(word);

        Assert.Equal((on, lifted), (VanBurenWorldTopView.Opacity(flags, VanBurenWorldRoofs.On),
            VanBurenWorldTopView.Opacity(flags, VanBurenWorldRoofs.Lifted)));
    }

    /// <summary>
    ///     The alpha test of an opaque surface passes alphas above 127 only, and the shader's name says whose alpha it
    ///     is: the vertex's, the texture's (here 128, then 127) or their product. A name without <c>ALPHA</c> has no
    ///     test, and <c>INVISIBLE</c> is never drawn.
    /// </summary>
    [Theory]
    [InlineData("BASE_VERTEX_ALPHA_2X", 4, 128, true)]
    [InlineData("BASE_VERTEX_ALPHA_2X", 3, 127, false)]
    [InlineData("BASE_IMAGE_ALPHA_2X", 3, 0, true)]
    [InlineData("BASE_IMAGE_ALPHA_2X", 4, 255, false)]
    [InlineData("BASE_IMAGE_VERTEX_ALPHA_2X", 3, 255, true)]
    [InlineData("BASE_IMAGE_VERTEX_ALPHA_2X", 3, 250, false)]
    [InlineData("BASE_2X", 4, 0, true)]
    [InlineData("INVISIBLE", 3, 255, false)]
    public async Task AnOpaqueSurface_IsTestedByTheAlphaItsShaderNames(string shader, int texture, uint vertexAlpha,
        bool drawn)
    {
        var pixels = await DrawAsync(WhiteAmbient, scene =>
            scene.AddFloor((0, 0, 4, 4), 0, (scene.AddMaterial(shader), 0, texture),
                color: (vertexAlpha << 24) | 0xFF_FFFF));

        Assert.Equal(drawn ? ((byte)200, (byte)200, (byte)200, (byte)255) : default, At(pixels, 32, 32));
    }

    /// <summary>A blended surface lets what lies below through by its alpha: 51 of 255 is 0.2 white over red.</summary>
    [Fact]
    public async Task ABlendedSurface_LetsTheFloorThrough()
    {
        var pixels = await DrawAsync(WhiteAmbient, scene =>
        {
            scene.AddFloor((0, 0, 4, 4), 0, (scene.AddMaterial("NO_TEXTURE"), 0, 0), color: 0xFFFF_0000);
            scene.AddFloor((0, 0, 4, 4), 1, (scene.AddMaterial("NO_TEXTURE_VERTEX_ALPHA", "ALPHABLEND"), 0, 0),
                color: 0x33FF_FFFF);
        });

        Assert.Equal((255, 51, 51, 255), At(pixels, 32, 32));
    }

    /// <summary>
    ///     A picture the build does not hold leaves the surface in its vertex light, and the drawing goes on; the
    ///     game's own fallback was not looked for.
    /// </summary>
    [Fact]
    public async Task AMissingTexture_LeavesTheVertexLight()
    {
        var pixels = await DrawAsync(WhiteAmbient, scene =>
        {
            scene.Textures.Add("Nowhere.tga");
            scene.AddFloor((0, 0, 4, 4), 0, (scene.AddMaterial("BASE"), 0, scene.Textures.Count), color: 0xFF50_FF20);
        });

        Assert.Equal((80, 255, 32, 255), At(pixels, 32, 32));
    }

    /// <summary>
    ///     Draws a level of one scene: texture 1 is (100, 50, 200), 2 a red, green, blue and yellow 2 x 2, 3 and 4 a
    ///     gray 100 of alpha 128 and 127; light map 1 is (64, 128, 255), 2 a black texel beside a white one.
    /// </summary>
    private static async Task<byte[]> DrawAsync((byte, byte, byte) ambient, Action<VanBurenTestScene> fill,
        VanBurenWorldRoofs roofs = VanBurenWorldRoofs.Lifted, (Vector3, Vector3)? box = null)
    {
        var scene = new VanBurenTestScene { Box = box ?? (Vector3.Zero, new Vector3(4, 4, 4)) };
        scene.Textures.AddRange(["Brown.tga", "Four.tga", "Solid.tga", "Faint.tga"]);
        scene.LightMaps.AddRange(["Level_0.ctx", "Level_1.ctx"]);
        fill(scene);
        using var data = new VanBurenWorldTestData();
        data.Add(Types.Map, "00_Level", Map("Level", ambient)).Add(Types.Scene, "Level", scene.Build())
            .Add(Types.Texture, "Brown", Picture(0xFF64_32C8))
            .Add(Types.Texture, "Four", Picture(2, 2, static (x, y) => (x, y) switch
            {
                (0, 0) => 0xFFFF_0000,
                (1, 0) => 0xFF00_FF00,
                (0, 1) => 0xFF00_00FF,
                _ => 0xFFFF_FF00
            }))
            .Add(Types.Texture, "Solid", Picture(0x8064_6464)).Add(Types.Texture, "Faint", Picture(0x7F64_6464))
            .Add(Types.Texture, "Level_0", Picture(0xFF40_80FF))
            .Add(Types.Texture, "Level_1", Picture(2, 1, static (x, _) => x == 0 ? 0xFF00_0000 : White));
        await using var source = data.Open();
        var level = await LevelAsync(source, "Level");
        var token = TestContext.Current.CancellationToken;
        var set = await source.LoadSurfacesAsync(level.File, roofs, token);
        Assert.Equal(VanBurenWorldTopView.FinestPixelsPerUnit, set.Ladder.FinestPixelsPerUnit);
        return TopDownRasterizer.Render(set, 0, 0, 0, Side, Side, token);
    }

    private static (byte Red, byte Green, byte Blue, byte Alpha) At(byte[] pixels, int column, int row)
    {
        var at = (row * Side + column) * 4;
        return (pixels[at], pixels[at + 1], pixels[at + 2], pixels[at + 3]);
    }
}
