using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Shaders;

/// <summary>Every sun-shadow receiver samples its cascades through the one shared implementation.</summary>
public sealed class ShadowReceiverSharedSamplingSourceContractTests
{
    [Fact]
    public void EveryShadowReceiverUsesTheSharedImplementation()
    {
        foreach (var shaderName in new[]
                 {
                     "reference.frag.hlsl",
                     "terrain_textured.frag.hlsl",
                     "reference_grass_oblivion.frag.hlsl",
                     "reference_grass_fnv.frag.hlsl",
                     "water_fo4.frag.hlsl"
                 })
        {
            Assert.Contains("#include \"shadow_sampling.hlsli\"",
                SourceContract.ReadShaderSource(shaderName), StringComparison.Ordinal);
        }

        var water = SourceContract.ReadShaderSource("water_fo4.frag.hlsl");
        SourceContract.AssertOrder(water,
            "#define SHADOW_ATLAS gWaterTextures",
            "#define SHADOW_SAMPLER gWaterShadowSampler",
            "#include \"shadow_sampling.hlsli\"",
            "#undef SHADOW_SAMPLER",
            "#undef SHADOW_ATLAS",
            "float shadow = lit ? ShadowFactor(relativeWorldPos) : 1.0;");
        Assert.DoesNotContain("TryModernCascadeShadow", water, StringComparison.Ordinal);
    }
}
