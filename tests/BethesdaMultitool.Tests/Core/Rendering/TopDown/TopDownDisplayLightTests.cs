using System.Numerics;
using BethesdaMultitool.Core.Rendering.TopDown;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Rendering.TopDown;

/// <summary>
///     Light a game baked into pictures or corners (<see cref="TopDownDisplayLight" />): it multiplies the stored
///     bytes, never their linear values, and it keeps the cell-aligned shortcut away, which knows no light.
/// </summary>
public sealed class TopDownDisplayLightTests
{
    private static TopDownMaterial Material(TopDownDisplayLight? light, SceneAlphaMode mode = SceneAlphaMode.Opaque,
        int image = -1)
    {
        return new TopDownMaterial("surface", mode, 0.5f, Vector4.One, image, SceneTextureWrap.Repeat,
            SceneTextureWrap.Repeat, false, TopDownVertexColors.Gltf)
        {
            Light = light
        };
    }

    private static uint Texel(byte red, byte green, byte blue, byte alpha = 255)
    {
        return (uint)(red | (green << 8) | (blue << 16) | (alpha << 24));
    }

    /// <summary>
    ///     Bytes times light times scale, white at most: 100 x 2 x 0.25, 50 x 2 x 0.5 and 200 x 2 capped. The control:
    ///     without a light the same corner color goes through the glTF rule, which works on linear values.
    /// </summary>
    [Fact]
    public void Shade_MultipliesTheStoredBytes()
    {
        var texel = Texel(100, 50, 200);
        var corner = new Vector4(0.25f, 0.5f, 1, 1);

        Assert.Equal(((byte)50, (byte)50, (byte)255, 1d),
            Material(new TopDownDisplayLight(-1, new Vector3(2), false)).Shade(texel, corner));
        Assert.NotEqual((byte)25, Material(null).Shade(texel, corner).R);
        Assert.Equal((byte)25, Material(new TopDownDisplayLight(-1, Vector3.One, false)).Shade(texel, corner).R);
    }

    /// <summary>A texel's alpha counts only when the light says so; the corner's counts either way.</summary>
    [Theory]
    [InlineData(false, 0.5)]
    [InlineData(true, 0.1)]
    public void Shade_TakesTheTexelsAlphaOnlyWhenAsked(bool textureAlpha, double expected)
    {
        var material = Material(new TopDownDisplayLight(-1, Vector3.One, textureAlpha), SceneAlphaMode.Blend);

        Assert.Equal(expected, material.Shade(Texel(9, 9, 9, 51), new Vector4(1, 1, 1, 0.5f)).Alpha, 6);
    }

    /// <summary>
    ///     A light picture is read between its texels, whose centers lie half a texel inside, and its edges hold.
    ///     ⚠ Near miss: texel centers on whole coordinates read 0.25 where this reads 0.
    /// </summary>
    [Theory]
    [InlineData(0.25, 0.25, 0)]
    [InlineData(0.375, 0.25, 0.25)]
    [InlineData(0.5, 0.25, 0.5)]
    [InlineData(0.75, 0.25, 1)]
    [InlineData(1, 0.25, 0.5)]
    [InlineData(0, 0.25, 0.5)]
    [InlineData(-0.25, 0.25, 1)]
    [InlineData(4.25, 0.25, 0)]
    [InlineData(0.5, 0.5, 0.25)]
    [InlineData(0.75, 0, 0.5)]
    [InlineData(0.75, 0.75, 0)]
    public void Lit_FiltersBetweenTexelsAndRepeats(float x, float y, float expected)
    {
        // Black then white above, black below.
        var light = new TopDownImage(2, 2,
            [0, 0, 0, 255, 255, 255, 255, 255, 0, 0, 0, 255, 0, 0, 0, 255]);

        var lit = light.Lit(new Vector4(x, y, 0, 0.75f));

        Assert.Equal(expected, lit.X, 5);
        Assert.Equal(new Vector4(lit.X, lit.X, lit.X, 0.75f), lit);
    }

    /// <summary>
    ///     A cell-aligned surface whose light is a picture, or lies in its corners, is never drawn by the cell
    ///     shortcut, and draws the light. The control is the same square without light, which takes the shortcut.
    /// </summary>
    [Fact]
    public void ALitSquare_KeepsOffTheCellShortcutAndDrawsItsLight()
    {
        var plain = Square(null);
        Assert.True(plain.HasDirectPath, plain.Census.DirectPathReason);
        Assert.Equal((100, 50, 200), Color(plain));

        foreach (var image in (int[])[-1, 1])
        {
            var set = Square(new TopDownDisplayLight(image, new Vector3(2), false));
            Assert.False(set.HasDirectPath);
            Assert.Contains("lit by a picture", set.Census.DirectPathReason, StringComparison.Ordinal);
            // Corner light: all corners 0.25 and 0.75. Picture: one texel of (51, 102, 255).
            Assert.Equal(image < 0 ? (50, 75, 0) : (40, 40, 255), Color(set));
        }

        static (int, int, int) Color(TopDownSurfaceSet set)
        {
            var pixels = TopDownRasterizer.Render(set, 0, 0, 0, 4, 4, TestContext.Current.CancellationToken);
            Assert.All(Enumerable.Range(0, 16), at => Assert.Equal(pixels[..4], pixels[(at * 4)..(at * 4 + 4)]));
            return (pixels[0], pixels[1], pixels[2]);
        }
    }

    /// <summary>
    ///     Cutting a level keeps each corner's light where it lay: a ramp whose light rises with its height shows the
    ///     same colors below the cut as before it. ⚠ Near miss: corner lights left on the moved corners.
    /// </summary>
    [Fact]
    public void Below_CutsTheLightWithTheSurface()
    {
        var token = TestContext.Current.CancellationToken;
        var ladder = new TopDownLevelLadder(new MapPoint(0, 0), 4, 1, 4, 1);
        var corners = (Vector4 (float light) => new Vector4(light, light, light, 1));
        var set = new TopDownSurfaceSet(TopDownTestScene.Projection, new TopDownBuildOptions(ladder),
            [
                new TopDownTriangle(0, 0, 4, 0, 4, 1, 0, 4, 4, 0, 0, 0, 0, 0, 0, 0, 0, 0),
                new TopDownTriangle(0, 0, 4, 1, 0, 1, 0, 4, 0, 0, 0, 0, 0, 0, 0, 0, 1, 0)
            ], [Material(new TopDownDisplayLight(-1, Vector3.One, false))], [],
            [(corners(0), corners(1), corners(1)), (corners(0), corners(1), corners(0))], new TopDownCensus(), token);

        var whole = TopDownRasterizer.Render(set, 0, 0, 0, 16, 4, token);
        var cut = TopDownRasterizer.Render(set.Below(2, token), 0, 0, 0, 16, 4, token);

        for (var column = 0; column < 16; column++)
        {
            Assert.Equal((byte)Math.Round((column + 0.5) / 16 * 255), whole[column * 4]);
            Assert.Equal(column < 8 ? whole[column * 4] : (byte)0, cut[column * 4]);
            Assert.Equal(column < 8 ? (byte)255 : (byte)0, cut[column * 4 + 3]);
        }
    }

    private static TopDownSurfaceSet Square(TopDownDisplayLight? light)
    {
        var ladder = new TopDownLevelLadder(new MapPoint(0, 0), 4, 1, 1, 1);
        var corner = light switch
        {
            null => Vector4.One,
            { Image: < 0 } => new Vector4(0.25f, 0.75f, 0, 1),
            _ => new Vector4(0.5f, 0.5f, 0, 1)
        };
        return new TopDownSurfaceSet(TopDownTestScene.Projection,
            new TopDownBuildOptions(ladder) { CellGrid = new TopDownCellGrid(new MapPoint(0, 0), 1, 1, 1) },
            [
                new TopDownTriangle(0, 0, 1, 0, 1, 1, 0, 0, 0, 0, 0, 1, 0, 1, 1, 0, 0, 0),
                new TopDownTriangle(0, 0, 1, 1, 0, 1, 0, 0, 0, 0, 0, 1, 1, 0, 1, 0, 0, 0)
            ], [Material(light, image: 0)],
            [
                new TopDownImage(4, 4,
                    [.. Enumerable.Repeat<byte[]>([100, 50, 200, 255], 16).SelectMany(static texel => texel)]),
                new TopDownImage(1, 1, [51, 102, 255, 255])
            ], [(corner, corner, corner)], new TopDownCensus(), TestContext.Current.CancellationToken);
    }
}
