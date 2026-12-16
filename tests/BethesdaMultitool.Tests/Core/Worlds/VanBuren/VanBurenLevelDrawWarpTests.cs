using System.Numerics;
using BethesdaMultitool.Core.Formats.VanBuren;
using BethesdaMultitool.Core.Rendering.TopDown;
using BethesdaMultitool.Core.Worlds.VanBuren;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.VanBuren;

/// <summary>
///     Opt-in (<c>RUN_GPU_TESTS=1</c>): the pixels that the 3D view's own shaders, pipelines and constants give,
///     against the numbers <see cref="VanBurenWorldTopViewTests" /> works out by hand for the same surfaces from
///     above. The two views show one level, so they must agree to the byte.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
public sealed class VanBurenLevelDrawWarpTests
{
    private static readonly byte[] Brown = [100, 50, 200, 255];
    private static readonly byte[] White = [255, 255, 255, 255];
    private static readonly byte[] Light = [64, 128, 255, 255];
    private static readonly uint[] Red = [255, 0, 0, 255];

    /// <summary>
    ///     Texture x light map x vertex color x 1, 2 or 4 in stored bytes, with one clamp at the end. ⚠ Near misses,
    ///     each of which gives other bytes: the product in linear light (the first row's red would be 30, not 50), a
    ///     clamp before the light map (the last row's blue would be 128, not 201) and a light map read as a color
    ///     picture.
    /// </summary>
    [Fact]
    [Trait("Category", TestCategories.Gpu)]
    public void Colors_AreTheGamesProductOfStoredBytes()
    {
        GpuTestGuard.SkipUnlessEnabled();
        (VanBurenProbeSurface Surface, uint[] Expected)[] cases =
        [
            (Surface("SK_BASE_LM_2X", Brown, Light, Vector4.One), [50, 50, 255, 255]),
            (Surface("BASE_LM_2X", Brown, Light, Gray(127)), [50, 50, 255, 255]),
            (Surface("BASE_LM_2X", Brown, Light, Gray(64)), [25, 25, 201, 255]),
            (Surface("BASE_2X", Brown, White, Display(80 * 204, 255 * 25, 32 * 102)), [50, 10, 20, 255]),
            (Surface("BASE", Brown, White, Display(80 * 204, 255 * 25, 32 * 102)), [25, 5, 10, 255]),
            (Surface("NO_TEXTURE", White, White, Display(80 * 204, 255 * 25, 32 * 102)), [64, 25, 13, 255]),
            (Surface("SK_BASE_LM_2X", Brown, [128, 128, 128, 255], Vector4.One), [100, 50, 201, 255])
        ];

        Check(cases, (255, 0, 0));
    }

    /// <summary>
    ///     What an alpha test lets through: above 127 of 255, of the vertex, the texture or their product as the
    ///     shader's name says. What passes is opaque; what does not leaves the red background.
    /// </summary>
    [Fact]
    [Trait("Category", TestCategories.Gpu)]
    public void AlphaTests_PassAlphasAboveHalf()
    {
        GpuTestGuard.SkipUnlessEnabled();
        uint[] gray = [200, 200, 200, 255];
        byte[] solid = [100, 100, 100, 128], faint = [100, 100, 100, 127];
        (VanBurenProbeSurface Surface, uint[] Expected)[] cases =
        [
            (Surface("BASE_VERTEX_ALPHA_2X", faint, White, Alpha(128)), gray),
            (Surface("BASE_VERTEX_ALPHA_2X", solid, White, Alpha(127)), Red),
            (Surface("BASE_IMAGE_ALPHA_2X", solid, White, Alpha(255)), gray),
            (Surface("BASE_IMAGE_ALPHA_2X", faint, White, Alpha(255)), Red),
            (Surface("BASE_IMAGE_VERTEX_ALPHA_2X", solid, White, Alpha(255)), gray),
            (Surface("BASE_IMAGE_VERTEX_ALPHA_2X", solid, White, Alpha(250)), Red),
            (Surface("BASE_2X", faint, White, Alpha(255)), gray)
        ];

        Check(cases, (255, 0, 0));
    }

    /// <summary>
    ///     A blended surface in the two parts the view draws it in: its opaque pixels with the solid ones, its others
    ///     over them. White of alpha 51 over red is 0.2 of white in linear light, stored as 124 in green and blue.
    /// </summary>
    [Fact]
    [Trait("Category", TestCategories.Gpu)]
    public void BlendedSurfaces_DrawTheirOpaqueAndSoftPartsApart()
    {
        GpuTestGuard.SkipUnlessEnabled();
        uint[] through = [255, 124, 124, 255], white = [255, 255, 255, 255];
        (VanBurenProbeSurface Surface, uint[] Expected)[] cases =
        [
            (Glass(51, VanBurenLevelPass.Whole), through), (Glass(51, VanBurenLevelPass.SoftPart), through),
            (Glass(51, VanBurenLevelPass.OpaquePart), Red), (Glass(255, VanBurenLevelPass.OpaquePart), white),
            (Glass(255, VanBurenLevelPass.SoftPart), Red), (Glass(0, VanBurenLevelPass.Whole), Red)
        ];

        Check(cases, (255, 0, 0));

        static VanBurenProbeSurface Glass(byte alpha, VanBurenLevelPass pass)
        {
            return Surface("NO_TEXTURE_VERTEX_ALPHA", White, White, Alpha(alpha), true) with { Pass = pass };
        }
    }

    /// <summary>A one-sided surface is gone from behind; a two-sided one shows from both sides.</summary>
    [Fact]
    [Trait("Category", TestCategories.Gpu)]
    public void BackFaces_ShowOnlyWhenTheSurfaceIsTwoSided()
    {
        GpuTestGuard.SkipUnlessEnabled();
        uint[] white = [255, 255, 255, 255];
        var one = Surface("NO_TEXTURE", White, White, Vector4.One);
        var two = Surface("NO_TEXTURE", White, White, Vector4.One, twoSided: true);

        Check(
            [
                (one, white), (one with { Clockwise = false }, Red), (two, white),
                (two with { Clockwise = false }, white)
            ], (255, 0, 0));
    }

    /// <summary>
    ///     The inspection pass writes the draw's number and the triangle's, both from 1, and the depth's bits twice; a
    ///     pixel that an alpha test removes writes nothing, so a click goes through a hole.
    /// </summary>
    [Fact]
    [Trait("Category", TestCategories.Gpu)]
    public void AClick_FindsTheDrawAndTheTriangle()
    {
        GpuTestGuard.SkipUnlessEnabled();
        var depth = BitConverter.SingleToUInt32Bits(0.5f);
        (VanBurenProbeSurface Surface, uint[] Expected)[] cases =
        [
            (Surface("BASE_2X", Brown, White, Vector4.One), [1, 1, depth, depth]),
            (Surface("BASE_IMAGE_ALPHA_2X", [100, 100, 100, 0], White, Vector4.One), [0, 0, 0, 1]),
            (Surface("NO_TEXTURE_VERTEX_ALPHA", White, White, Alpha(51), true), [3, 1, depth, depth])
        ];

        Check([.. cases.Select(static item =>
            (item.Surface with { Pass = VanBurenLevelPass.Inspection }, item.Expected))], (0, 0, 0));
    }

    private static void Check((VanBurenProbeSurface Surface, uint[] Expected)[] cases,
        (byte Red, byte Green, byte Blue) background)
    {
        using var probe = new VanBurenLevelWarpProbe();
        var drawn = probe.Draw([.. cases.Select(static item => item.Surface)], background);
        Assert.Equal(cases.Select(static (item, index) => Line(item.Expected, index)), drawn.Select(Line));

        static string Line(uint[] words, int index)
        {
            return index + ": " + string.Join(", ", words);
        }
    }

    /// <summary>A surface with the material that the level's document gives a shader's name.</summary>
    private static VanBurenProbeSurface Surface(string name, byte[] texel, byte[] light, Vector4 color,
        bool blended = false, bool twoSided = false)
    {
        var shader = VanBurenShader.Of(name);
        var materials = new VanBurenSceneMaterialList([new TopDownImage(1, 1, texel)], ["Texture.tga"]);
        var material = materials.Materials[materials.Add(shader, blended, twoSided, shader.Textured ? 0 : -1, -1)];
        Assert.True(VanBurenLevelShading.TryRead(material, out var shading));
        return new VanBurenProbeSurface(material, shading, texel, light, color);
    }

    private static Vector4 Gray(byte value)
    {
        return Display(value * 255, value * 255, value * 255);
    }

    private static Vector4 Alpha(byte alpha)
    {
        return new Vector4(1, 1, 1, alpha / 255f);
    }

    /// <summary>A vertex color given as stored byte times the map's, as a document holds an object's.</summary>
    private static Vector4 Display(int red, int green, int blue)
    {
        return new Vector4(Linear(red), Linear(green), Linear(blue), 1);

        static float Linear(int product)
        {
            var value = product / 65025.0;
            return (float)(value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4));
        }
    }
}
