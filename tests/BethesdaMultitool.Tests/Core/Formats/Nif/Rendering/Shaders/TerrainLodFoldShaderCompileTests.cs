using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Terrain;
using BethesdaMultitool.Tests.Helpers;
using Vortice.D3DCompiler;
using Vortice.Direct3D;
using Vortice.Direct3D12.Shader;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Shaders;

/// <summary>
///     The fold of the Fallout 76 distant terrain in <c>terrain_textured.vert.hlsl</c> (FO76-TERRLOD T5 and 4.13; BMT's
///     own drawing choice, not a claim about the game). Two halves:
///     <list type="bullet">
///         <item>
///             Default suite, on the HLSL text (one of the cases where a source contract is the only check: the text
///             of a shader): every fold line sits inside <c>#if TERRAIN_LOD_FOLD</c>, so without the macro the file
///             holds no fold identifier and preprocesses to its earlier text; the macro the shader tests is the one
///             <see cref="TerrainPipelineFactory12.LodFoldMacro" /> names; the test is strict on both axes and
///             lowers to an absolute floor before the camera-relative shift. The macro set of
///             <see cref="TerrainPipelineFactory12.LodVertexMacros" /> is checked as data, with no compiler.
///         </item>
///         <item>
///             <c>RUN_SHADER_COMPILE_TESTS=1</c>: the fold variant compiles for 1 to 4 blend quads and its PerMode
///             block is 48 bytes (the fold rectangle at byte 16, the fold parameters at byte 32), while the plain
///             variant keeps its 16. The plain variant's bytecode is NOT pinned here (no compiler at staging); the
///             integrator compares it before and after with its own build (PACKAGE.md section 11).
///         </item>
///     </list>
/// </summary>
public sealed class TerrainLodFoldShaderCompileTests
{
    private const string VertexShaderFile = "terrain_textured.vert.hlsl";

    /// <summary>The fold's own identifiers: none may appear outside a fold block.</summary>
    private static readonly string[] FoldIdentifiers = ["uFoldRect", "uFoldParams", TerrainPipelineFactory12.LodFoldMacro];

    /// <summary>Every width a fold permutation is built for.</summary>
    public static TheoryData<int> FoldBlendQuadCounts =>
        [.. Enumerable.Range(1, TerrainVertexLayout.MaxBlendQuads)];

    /// <summary>Every width the plain shader is built for, the depth-only 0 included.</summary>
    public static TheoryData<int> PlainBlendQuadCounts =>
        [.. Enumerable.Range(0, TerrainVertexLayout.MaxBlendQuads + 1)];

    [Fact]
    public void WithoutTheFoldMacro_TheShaderHoldsNoFoldLine()
    {
        var shader = SourceContract.ReadShaderSource(VertexShaderFile);

        var (blocks, outside) = SplitFoldBlocks(shader);

        // Two blocks: the two PerMode members and the test in main. The blocks are found by the factory's macro name,
        // so a shader that tested another name finds none here and leaves its fold identifiers outside.
        Assert.Equal(2, blocks.Count);
        foreach (var identifier in FoldIdentifiers)
        {
            Assert.DoesNotContain(identifier, outside, StringComparison.Ordinal);
        }

        Assert.Contains("float4 uFoldRect;", blocks[0], StringComparison.Ordinal);
        Assert.Contains("float4 uFoldParams;", blocks[0], StringComparison.Ordinal);
        Assert.Contains("uFoldRect", blocks[1], StringComparison.Ordinal);
    }

    [Fact]
    public void TheFoldIsStrictOnBothAxes_AndLowersToAnAbsoluteFloorBeforeTheCameraShift()
    {
        var shader = SourceContract.ReadShaderSource(VertexShaderFile);
        var (blocks, _) = SplitFoldBlocks(shader);
        Assert.Equal(2, blocks.Count);
        var test = blocks[1];

        // The very test TerrainLodRingPlan.FoldsVertex mirrors (x > X && x < Z && y > Y && y < W): a vertex on the
        // rectangle's edge (the cut line) keeps its height.
        Assert.Contains(
            "worldX > uFoldRect.x && worldX < uFoldRect.z && worldY > uFoldRect.y && worldY < uFoldRect.w",
            test, StringComparison.Ordinal);
        Assert.DoesNotContain(">=", test, StringComparison.Ordinal);
        Assert.DoesNotContain("<=", test, StringComparison.Ordinal);
        Assert.Contains("worldPos.z = min(worldPos.z, uFoldParams.x);", test, StringComparison.Ordinal);

        // Absolute world position in, camera-relative position out: the floor is a world height like aHeight.
        SourceContract.AssertOrder(shader,
            "float3 worldPos = float3(worldX, worldY, input.aHeight);",
            "worldPos.z = min(worldPos.z, uFoldParams.x);",
            "float3 worldPosRel = worldPos - uCameraOrigin.xyz;");

        // The members follow the plain 16 bytes in PerMode, rectangle first.
        var perMode = SourceContract.Extract(shader, "cbuffer PerMode : register(b2)", "};");
        SourceContract.AssertOrder(perMode, "float4 uDebugMode_UvScale_Pad;", "float4 uFoldRect;", "float4 uFoldParams;");
    }

    [Theory]
    [MemberData(nameof(FoldBlendQuadCounts))]
    public void LodVertexMacros_AreTheBlendQuadsPlusTheFold_AndTheShippedPackListsThem(int blendQuadCount)
    {
        var macros = TerrainPipelineFactory12.LodVertexMacros(blendQuadCount);

        Assert.Equal(2, macros.Length);
        Assert.Contains(macros, macro => macro.Name == TerrainPipelineFactory12.BlendQuadMacro &&
                                         macro.Definition == blendQuadCount.ToString(CultureInfo.InvariantCulture));
        Assert.Contains(macros, macro => macro.Name == TerrainPipelineFactory12.LodFoldMacro && macro.Definition == "1");

        // ShaderPermutations.Terrain lists the same set, so the shipped bytecode pack holds the permutation and the
        // first distant patch does not compile from source with a "shipped pack has no key" warning.
        var key = GpuShaderCompiler12.BuildCacheKey(VertexShaderFile, "main", "vs_5_1", macros);
        Assert.Contains(key, GpuShaderBytecodePack12.CurrentPermutationKeys());
    }

    [Fact]
    public void LodVertexMacros_RefuseAWidthNoColorPipelineUses()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => TerrainPipelineFactory12.LodVertexMacros(0));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            TerrainPipelineFactory12.LodVertexMacros(TerrainVertexLayout.MaxBlendQuads + 1));
    }

    [Trait("Category", TestCategories.ShaderCompile)]
    [Theory]
    [MemberData(nameof(FoldBlendQuadCounts))]
    public void TheFoldVariantCompiles_AndCarriesTheFoldBlockAfterThePlainSixteenBytes(int blendQuadCount)
    {
        ShaderCompileTestGuard.SkipUnlessEnabled();

        var bytecode = TerrainPipelineFactory12.CompileLodVertexShader(blendQuadCount);
        Assert.False(bytecode.IsEmpty);
        using var reflection = Compiler.Reflect<ID3D12ShaderReflection>(bytecode.Span);

        // Each reflection sub-object is a disposable SharpGen wrapper the reflection owns natively (CA2000).
        using var perMode = reflection.GetConstantBufferByName("PerMode");
        Assert.Equal(48, (int)perMode.Description.Size);
        Assert.Equal(3, (int)perMode.Description.VariableCount);
        using var lanes = perMode.GetVariableByName("uDebugMode_UvScale_Pad");
        using var foldRect = perMode.GetVariableByName("uFoldRect");
        using var foldParams = perMode.GetVariableByName("uFoldParams");
        Assert.Equal(0, (int)lanes.Description.StartOffset);
        Assert.Equal(16, (int)foldRect.Description.StartOffset);
        Assert.Equal(32, (int)foldParams.Description.StartOffset);

        // The fold changes no input: the variant reads the same weight quads as the plain one of its width, so the
        // same TerrainVertexLayout serves both.
        Assert.Equal(blendQuadCount, CountWeightInputs(reflection));
    }

    [Trait("Category", TestCategories.ShaderCompile)]
    [Theory]
    [MemberData(nameof(PlainBlendQuadCounts))]
    public void ThePlainVariantKeepsItsSixteenBytePerModeBlock(int blendQuadCount)
    {
        ShaderCompileTestGuard.SkipUnlessEnabled();

        var bytecode = TerrainPipelineFactory12.CompileVertexShader(blendQuadCount);
        using var reflection = Compiler.Reflect<ID3D12ShaderReflection>(bytecode.Span);

        using var perMode = reflection.GetConstantBufferByName("PerMode");
        Assert.Equal(16, (int)perMode.Description.Size);
        Assert.Equal(1, (int)perMode.Description.VariableCount);
        Assert.Equal(blendQuadCount, CountWeightInputs(reflection));
    }

    /// <summary>
    ///     Splits the shader into its <c>#if TERRAIN_LOD_FOLD</c> blocks (the directive spelled with the factory's macro
    ///     name, alone on its line) and the text outside them. A fold block must hold no other directive, so removing
    ///     it is exactly what the preprocessor does without the macro.
    /// </summary>
    private static (List<string> Blocks, string Outside) SplitFoldBlocks(string shader)
    {
        var directive = "#if " + TerrainPipelineFactory12.LodFoldMacro;
        var blocks = new List<string>();
        var outside = new StringBuilder();
        StringBuilder? block = null;
        foreach (var line in shader.Split('\n'))
        {
            var trimmed = line.Trim();
            if (block is null)
            {
                if (string.Equals(trimmed, directive, StringComparison.Ordinal))
                {
                    block = new StringBuilder();
                }
                else
                {
                    outside.Append(line).Append('\n');
                }

                continue;
            }

            if (trimmed.StartsWith("#endif", StringComparison.Ordinal))
            {
                blocks.Add(block.ToString());
                block = null;
                continue;
            }

            Assert.False(trimmed.StartsWith('#'), $"A fold block holds another directive: {trimmed}");
            block.Append(line).Append('\n');
        }

        Assert.True(block is null, "A fold block is not closed by #endif.");
        return (blocks, outside.ToString());
    }

    /// <summary>The layer-weight inputs (TEXCOORD3 to TEXCOORD6) of a compiled vertex shader.</summary>
    private static int CountWeightInputs(ID3D12ShaderReflection reflection)
    {
        var count = 0;
        for (var i = 0u; i < reflection.Description.InputParameters; i++)
        {
            var parameter = reflection.GetInputParameterDescription(i);
            if (parameter.SystemValueType == SystemValueType.Undefined &&
                string.Equals(parameter.SemanticName, "TEXCOORD", StringComparison.OrdinalIgnoreCase) &&
                parameter.SemanticIndex is >= 3 and <= 6)
            {
                count++;
            }
        }

        return count;
    }
}
