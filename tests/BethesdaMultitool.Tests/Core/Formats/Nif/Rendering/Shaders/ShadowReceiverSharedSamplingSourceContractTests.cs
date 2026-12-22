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
                     "reference_grass_fnv.frag.hlsl"
                 })
        {
            Assert.Contains("#include \"shadow_sampling.hlsli\"",
                SourceContract.ReadShaderSource(shaderName), StringComparison.Ordinal);
        }
    }
}
