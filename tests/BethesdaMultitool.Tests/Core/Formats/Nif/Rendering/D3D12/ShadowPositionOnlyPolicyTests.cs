using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Tests.Helpers;
using Vortice.DXGI;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
///     The position-only shadow pipeline: which casters it draws, and the shader pair whose position math must agree
///     for the depth maps to stay identical.
/// </summary>
public sealed class ShadowPositionOnlyPolicyTests
{
    private static Vector4 State(float y = 0f, float z = 0f) => new(0f, y, z, 0f);

    [Fact]
    public void A_static_opaque_untagged_caster_qualifies()
    {
        Assert.True(ShadowPositionOnlyPolicy.Qualifies(alphaTested: false, isDynamic: false, State()));
    }

    [Fact]
    public void Alpha_tested_and_dynamic_casters_keep_the_general_shader()
    {
        Assert.False(ShadowPositionOnlyPolicy.Qualifies(alphaTested: true, isDynamic: false, State()));
        Assert.False(ShadowPositionOnlyPolicy.Qualifies(alphaTested: false, isDynamic: true, State()));
    }

    [Theory]
    [InlineData(0.5f)] // leaf-card corner rebuild (uTextureState.y > 0.5)
    [InlineData(1f)]
    [InlineData(-0.5f)] // SpeedTree branch decode (uTextureState.y < -0.5)
    [InlineData(-1f)]
    [InlineData(-2f)] // Starfield constant lerp
    [InlineData(-3f)] // Starfield vertex lerp
    [InlineData(-4f)] // original Skyrim hair
    [InlineData(-5f)] // Starfield constant multiply
    [InlineData(-6f)] // Starfield vertex multiply
    [InlineData(float.NaN)]
    public void A_texture_state_y_the_shader_branches_on_keeps_the_general_shader(float y)
    {
        Assert.False(ShadowPositionOnlyPolicy.Qualifies(alphaTested: false, isDynamic: false, State(y: y)));
    }

    [Theory]
    [InlineData(0.49f)]
    [InlineData(-0.49f)]
    public void A_texture_state_y_inside_both_branch_thresholds_qualifies(float y)
    {
        Assert.True(ShadowPositionOnlyPolicy.Qualifies(alphaTested: false, isDynamic: false, State(y: y)));
    }

    [Theory]
    [InlineData(32u)] // tall-grass wind
    [InlineData(262144u)] // bendable-spline wind
    [InlineData(32u | 1024u)]
    public void Wind_bits_keep_the_general_shader(uint flags)
    {
        Assert.False(ShadowPositionOnlyPolicy.Qualifies(alphaTested: false, isDynamic: false, State(z: flags)));
    }

    [Theory]
    [InlineData(1024u | 2048u | 4096u | 8192u)] // the runtime ADT and no-sun-shadow flags
    [InlineData(1u << 15 | 1u << 16 | 1u << 17)] // opacity, emission, tree animation
    public void Flags_the_shadow_shader_never_reads_still_qualify(uint flags)
    {
        Assert.True(ShadowPositionOnlyPolicy.Qualifies(alphaTested: false, isDynamic: false, State(z: flags)));
    }

    [Fact]
    public void A_non_finite_flag_word_keeps_the_general_shader()
    {
        Assert.False(ShadowPositionOnlyPolicy.Qualifies(alphaTested: false, isDynamic: false,
            State(z: float.PositiveInfinity)));
        Assert.False(ShadowPositionOnlyPolicy.Qualifies(alphaTested: false, isDynamic: false, State(z: float.NaN)));
    }

    [Fact]
    public void The_policy_bits_are_the_ones_the_general_shader_tests()
    {
        var general = SourceContract.ReadShaderSource("reference_instanced.vert.hlsl");

        Assert.Contains($"(((uint)round(packedState)) & {ShadowPositionOnlyPolicy.TallGrassWindTextureFlag}u) != 0u",
            general, StringComparison.Ordinal);
        Assert.Contains(
            $"(((uint)round(packedState)) & {ShadowPositionOnlyPolicy.BendableSplineWindTextureFlag}u) != 0u",
            general, StringComparison.Ordinal);
        Assert.Contains("if (uTextureState.y < -0.5)", general, StringComparison.Ordinal);
        Assert.Contains("if (uTextureState.y > 0.5)", general, StringComparison.Ordinal);
    }

    [Fact]
    public void Both_shaders_transform_the_position_by_the_same_expressions()
    {
        var general = SourceContract.ReadShaderSource("reference_instanced.vert.hlsl");
        var positionOnly = SourceContract.ReadShaderSource("shadow_position.vert.hlsl");

        foreach (var expression in new[]
                 {
                     "float4x4 world = uInstanceWorlds[uInstanceBase + instanceId];",
                     "worldPos.w = 1.0;"
                 })
        {
            Assert.Contains(expression, general, StringComparison.Ordinal);
            Assert.Contains(expression, positionOnly, StringComparison.Ordinal);
        }

        Assert.Contains("worldPos = mul(world, float4(modelPosition, 1.0));", general, StringComparison.Ordinal);
        Assert.Contains("float3 modelPosition = input.aPosition;", general, StringComparison.Ordinal);
        Assert.Contains("o.Position = mul(uViewProj, worldPos);", general, StringComparison.Ordinal);
        SourceContract.AssertOrder(positionOnly,
            "float4 worldPos = mul(world, float4(input.aPosition, 1.0));",
            "worldPos.w = 1.0;",
            "return mul(uViewProj, worldPos);");

        // Every offset the position-only shader reads matches the general shader's buffers.
        SourceContract.AssertOrder(general,
            "cbuffer PerFrame : register(b0)", "float4x4 uViewProj;",
            "cbuffer InstanceDraw : register(b1)", "float4 uAlphaState;", "float4 uRenderState;",
            "float4 uTextureState;", "uint4  uTexIndices;", "uint   uInstanceBase;",
            "StructuredBuffer<float4x4> uInstanceWorlds : register(t8);",
            "float3 aPosition    : TEXCOORD0;");
        SourceContract.AssertOrder(positionOnly,
            "cbuffer PerFrame : register(b0)", "float4x4 uViewProj;",
            "cbuffer InstanceDraw : register(b1)", "float4 uAlphaState;", "float4 uRenderState;",
            "float4 uTextureState;", "uint4  uTexIndices;", "uint   uInstanceBase;",
            "StructuredBuffer<float4x4> uInstanceWorlds : register(t8);",
            "float3 aPosition : TEXCOORD0;");
    }

    [Fact]
    public void The_position_only_layout_is_the_first_element_of_the_shared_stride()
    {
        var position = GpuMeshBufferFactory12.InputElements[0];

        Assert.Equal("TEXCOORD", position.SemanticName);
        Assert.Equal(0L, (long)position.SemanticIndex);
        Assert.Equal(Format.R32G32B32_Float, position.Format);
        Assert.Equal(0L, (long)position.AlignedByteOffset);
        Assert.Equal(0L, (long)position.Slot);
    }

    [Fact]
    public void The_pipeline_and_the_replay_use_the_position_only_shader()
    {
        var factory = SourceContract.ReadSource(
            "src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering", "D3D12",
            "ReferencePipelineFactory12.cs");
        var renderer = SourceContract.ReadSource(
            "src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering", "D3D12",
            "ReferenceRenderer12.cs");

        Assert.Contains(ShaderPermutations.All, permutation =>
            permutation.SourceName == "shadow_position.vert.hlsl" && permutation.Profile == "vs_5_1");
        Assert.Contains("[GpuMeshBufferFactory12.InputElements[0]];", factory, StringComparison.Ordinal);
        Assert.Contains("ShadowPositionPso = CreateShadowPipelineState(fixedPipelineResources, 26, " +
                        "shadowPositionVsBytecode,\n            psBytecode: null, ShadowPositionInputElements);",
            factory, StringComparison.Ordinal);
        Assert.Contains("InputLayout = new InputLayoutDescription(inputElements ?? GpuMeshBufferFactory12.InputElements),",
            factory, StringComparison.Ordinal);

        // Five capture sites, each deciding from the same submesh and wind facts as its dynamic split.
        Assert.Equal(5, renderer.Split("PositionOnly: IsPositionOnlyShadowCaster(").Length - 1);
        Assert.Equal(5, renderer.Split("IsDynamic: IsDynamicShadowCaster(").Length - 1);
        SourceContract.AssertOrder(renderer,
            "for (var pass = 0; pass < 3; pass++)",
            "if (ShadowDrawPass(in draw) != pass) { continue; }",
            "var pso = ShadowPipelineFor(in draw);");
    }
}
