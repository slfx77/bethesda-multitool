using System.Numerics;
using BethesdaMultitool.Core.Worlds.VanBuren;
using Slfx77.Multitool.Core.Models;
using Vortice.Direct3D12;
using Vortice.DXGI;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.VanBuren;

/// <summary>The pipelines and constants a Van Buren surface is drawn with, without a device.</summary>
public sealed class VanBurenLevelPipelinesTests
{
    private static readonly VanBurenLevelShading Doubled = new(2, true);

    /// <summary>
    ///     Every variant is one combination of output, winding, sides and lines, and no two share a number. A blended
    ///     surface's opaque pixels go through the solid pipeline, which writes depth, and its others through the
    ///     blending one, which does not.
    /// </summary>
    [Fact]
    public void Variants_CoverEveryCombinationOnce()
    {
        var variants = new HashSet<int>();
        foreach (var (pass, blended) in ((VanBurenLevelPass, bool)[])
                 [
                     (VanBurenLevelPass.Whole, false), (VanBurenLevelPass.Whole, true),
                     (VanBurenLevelPass.Inspection, false)
                 ])
        {
            for (var bits = 0; bits < 8; bits++)
            {
                Assert.True(variants.Add(VanBurenLevelPipelines.Variant(pass, blended, (bits & 4) != 0,
                    (bits & 2) != 0, (bits & 1) != 0)));
            }
        }

        Assert.Equal(Enumerable.Range(0, VanBurenLevelPipelines.Variants), variants.Order());
        Assert.Equal(Number(VanBurenLevelPass.Whole, false), Number(VanBurenLevelPass.OpaquePart, true));
        Assert.Equal(Number(VanBurenLevelPass.Whole, true), Number(VanBurenLevelPass.SoftPart, true));
        Assert.Equal(Number(VanBurenLevelPass.Inspection, false), Number(VanBurenLevelPass.Inspection, true));

        static int Number(VanBurenLevelPass pass, bool blended)
        {
            return VanBurenLevelPipelines.Variant(pass, blended, true, false, false);
        }
    }

    /// <summary>The fixed state of the solid, blended and inspection outputs.</summary>
    [Fact]
    public void Describe_StatesBlendingDepthAndSides()
    {
        var solid = VanBurenLevelPipelines.Describe(4, 8, Format.D32_Float);
        var blended = VanBurenLevelPipelines.Describe(8 | 2, 8, Format.D24_UNorm_S8_UInt);
        var inspection = VanBurenLevelPipelines.Describe(16 | 1, 8, Format.D32_Float);

        // The flags are the native library's own Boolean type, so each is compared as one of C#.
        Assert.Equal([false, true, false], ((GraphicsPipelineStateDescription[])[solid, blended, inspection])
            .Select(static state => (bool)state.BlendState.RenderTarget[0].BlendEnable));
        Assert.Equal([false, true], ((GraphicsPipelineStateDescription[])[solid, blended])
            .Select(static state => (bool)state.RasterizerState.FrontCounterClockwise));
        Assert.Equal([DepthWriteMask.All, DepthWriteMask.Zero, DepthWriteMask.All],
            ((GraphicsPipelineStateDescription[])[solid, blended, inspection])
            .Select(static state => state.DepthStencilState.DepthWriteMask));
        Assert.Equal((CullMode.Back, 8u, Format.B8G8R8A8_UNorm_SRgb), (solid.RasterizerState.CullMode,
            solid.SampleDescription.Count, solid.RenderTargetFormats[0]));
        Assert.Equal((CullMode.None, 8u, Format.D24_UNorm_S8_UInt), (blended.RasterizerState.CullMode,
            blended.SampleDescription.Count, blended.DepthStencilFormat));
        Assert.Equal((Blend.SourceAlpha, Blend.InverseSourceAlpha), (blended.BlendState.RenderTarget[0].SourceBlend,
            blended.BlendState.RenderTarget[0].DestinationBlend));
        Assert.Equal((FillMode.Wireframe, 1u, Format.R32G32B32A32_UInt), (inspection.RasterizerState.FillMode,
            inspection.SampleDescription.Count, inspection.RenderTargetFormats[0]));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            VanBurenLevelPipelines.Describe(VanBurenLevelPipelines.Variants, 1, Format.D32_Float));
    }

    /// <summary>The 20 words: the matrix row by row, the multiplier, the cutoff, the flags and the instance.</summary>
    [Theory]
    [InlineData(SceneAlphaMode.Opaque, VanBurenLevelPass.Whole, 0, 1u)]
    [InlineData(SceneAlphaMode.Mask, VanBurenLevelPass.Whole, 0, 3u)]
    [InlineData(SceneAlphaMode.Blend, VanBurenLevelPass.Whole, 0, 5u)]
    [InlineData(SceneAlphaMode.Blend, VanBurenLevelPass.OpaquePart, 0, 13u)]
    [InlineData(SceneAlphaMode.Blend, VanBurenLevelPass.SoftPart, 0, 21u)]
    [InlineData(SceneAlphaMode.Mask, VanBurenLevelPass.Inspection, 1, 35u)]
    [InlineData(SceneAlphaMode.Mask, VanBurenLevelPass.Inspection, 2, 67u)]
    [InlineData(SceneAlphaMode.Opaque, VanBurenLevelPass.Whole, 2, 1u)]
    internal void Constants_HoldTheDraw(SceneAlphaMode mode, VanBurenLevelPass pass, int faces, uint flags)
    {
        var matrix = new Matrix4x4(1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16);
        var material = new SceneMaterial("surface", Vector4.One, null, mode, 0.25f, false, false, Doubled.ToExtras());

        var words = VanBurenLevelPipelines.Constants(matrix, material, Doubled, pass, faces, 9);

        Assert.Equal(VanBurenLevelPipelines.ConstantCount, words.Length);
        Assert.Equal([.. Enumerable.Range(1, 16).Select(static value => (float)value), 2, 0.25f],
            words.Take(18).Select(BitConverter.UInt32BitsToSingle));
        Assert.Equal([flags, 9u], words.Skip(18));
    }
}
