using System.Buffers.Binary;
using System.Globalization;
using System.Text.RegularExpressions;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.WorldData.TerrainClipmap;
using BethesdaMultitool.Tests.Helpers;
using Vortice.D3DCompiler;
using Vortice.Direct3D;
using Vortice.Direct3D12.Shader;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Shaders;

/// <summary>
///     The two programs of the Fallout 76 terrain grids (<c>fo76_clipmap.vert.hlsl</c>, <c>fo76_clipmap.frag.hlsl</c>;
///     FO76-CLIPMAP-DRAW K2). Default suite: every constant the programs share with C# is the C# one, the two programs
///     declare one identical per-draw block, the block writer puts every term at its offset, the bytecode pack lists
///     both programs, the near terrain's program holds no fold, and the pixel program clips the finer window per
///     sample (FO76-GROUND-SEAMS). <c>RUN_SHADER_COMPILE_TESTS=1</c>: both compile, the compiled block has the C#
///     layout in both stages, the vertex program reads no input element, and the pixel program writes coverage and
///     takes no sample index.
/// </summary>
public sealed class TerrainClipmapShaderCompileTests
{
    private const string VertexFile = TerrainPipelineFactory12.ClipmapVertexShaderFile;
    private const string PixelFile = TerrainPipelineFactory12.ClipmapPixelShaderFile;
    private const string DrawBlockStart = "cbuffer ClipmapDraw : register(b1)";

    private static readonly Regex DefinePattern = new(
        @"^#define\s+(\w+)\s+(\S+)\s*$", RegexOptions.Compiled | RegexOptions.Multiline);

    /// <summary>The per-draw block's variables and their offsets in bytes, pinned as literals (Ours).</summary>
    private static readonly (string Name, int Offset)[] DrawBlockLayout =
    [
        ("uLevelOrigin", 0),
        ("uLevelWindow", 80),
        ("uLevelLinks", 160),
        ("uLevelTextures", 240),
        ("uHeightRange", 320),
        ("uWorldTextures", 336),
        ("uSlots", 352),
        ("uSlotDiffuse", 368)
    ];

    /// <summary>The C# offset of every block variable, in the order of <see cref="DrawBlockLayout" />.</summary>
    private static readonly int[] CSharpOffsets =
    [
        TerrainPipelineFactory12.ClipmapLevelOriginOffset,
        TerrainPipelineFactory12.ClipmapLevelWindowOffset,
        TerrainPipelineFactory12.ClipmapLevelLinksOffset,
        TerrainPipelineFactory12.ClipmapLevelTexturesOffset,
        TerrainPipelineFactory12.ClipmapHeightRangeOffset,
        TerrainPipelineFactory12.ClipmapWorldTexturesOffset,
        TerrainPipelineFactory12.ClipmapSlotsOffset,
        TerrainPipelineFactory12.ClipmapSlotDiffuseOffset
    ];

    /// <summary>Every <c>#define</c> a grid program shares with C#, and its C# value.</summary>
    private static readonly (string File, string Name, double Value)[] SharedDefines =
    [
        (VertexFile, "CLIPMAP_LEVELS", TerrainClipmapLayout.LevelCount),
        (VertexFile, "CLIPMAP_COARSEST_LEVEL", TerrainClipmapLayout.CoarsestLevel),
        (VertexFile, "CLIPMAP_PATCH_TEXELS", TerrainClipmapLayout.PatchTexels),
        (VertexFile, "CLIPMAP_PATCH_VERTICES", GpuTerrainClipmapStore12.PatchVerticesPerSide),
        (VertexFile, "CLIPMAP_GAME_PATCHES", TerrainClipmapLayout.PatchesPerSide),
        (VertexFile, "CLIPMAP_COORDINATE_BITS", TerrainClipmapViewCut.CoordinateBits),
        (VertexFile, "CLIPMAP_COORDINATE_MASK", (1 << TerrainClipmapViewCut.CoordinateBits) - 1),
        (VertexFile, "CLIPMAP_LEVEL_SHIFT", TerrainClipmapViewCut.LevelShift),
        (VertexFile, "CLIPMAP_TEXTURE_SLOTS", TerrainPipelineFactory12.ClipmapTextureSlotLimit),
        (PixelFile, "CLIPMAP_LEVELS", TerrainClipmapLayout.LevelCount),
        (PixelFile, "CLIPMAP_PATCH_TEXELS", TerrainClipmapLayout.PatchTexels),
        (PixelFile, "CLIPMAP_TEXTURE_SLOTS", TerrainPipelineFactory12.ClipmapTextureSlotLimit),
        (PixelFile, "CLIPMAP_TEXEL_UNITS", TerrainClipmapLayout.UnitsPerSample),
        (PixelFile, "CLIPMAP_QUADRANT_SHIFT", 6),
        (PixelFile, "CLIPMAP_ENTRIES_PER_SET", TerrainClipmapTextureSets.EntriesPerSet),
        (PixelFile, "CLIPMAP_LAYERS", Fallout76LandTextureWord.LayerCount),
        (PixelFile, "CLIPMAP_BITS_PER_LAYER", Fallout76LandTextureWord.BitsPerLayer),
        (PixelFile, "CLIPMAP_WEIGHT_MAX", Fallout76LandTextureWord.WeightMax),
        // Fallout76LandTextureWord's private RenormalizeTolerance (CellLayerWeightTable's 1e-4).
        (PixelFile, "CLIPMAP_RENORMALIZE_TOLERANCE", 1e-4)
    ];

    /// <summary>Every grid program.</summary>
    public static TheoryData<string> GridPrograms => [VertexFile, PixelFile];

    [Fact]
    public void SharedDefines_AreTheCSharpConstants()
    {
        // 64 file samples a quadrant: the shader shifts by 6.
        Assert.Equal(TerrainClipmapTextureSets.SamplesPerQuadrant, 1 << 6);
        foreach (var (file, name, value) in SharedDefines)
        {
            var defines = Defines(SourceContract.ReadShaderSource(file));
            Assert.True(defines.TryGetValue(name, out var actual), $"{file} defines no {name}");
            Assert.Equal(value, actual, 9);
        }
    }

    [Fact]
    public void BothProgramsDeclareOneIdenticalDrawBlock()
    {
        var vertex = Normalize(
            SourceContract.Extract(SourceContract.ReadShaderSource(VertexFile), DrawBlockStart, "};"));
        var pixel = Normalize(
            SourceContract.Extract(SourceContract.ReadShaderSource(PixelFile), DrawBlockStart, "};"));

        Assert.Equal(vertex, pixel);
        SourceContract.AssertOrder(vertex,
            "float4 uLevelOrigin[CLIPMAP_LEVELS];",
            "int4 uLevelWindow[CLIPMAP_LEVELS];",
            "int4 uLevelLinks[CLIPMAP_LEVELS];",
            "uint4 uLevelTextures[CLIPMAP_LEVELS];",
            "float4 uHeightRange;",
            "uint4 uWorldTextures;",
            "int4 uSlots;",
            "uint4 uSlotDiffuse[CLIPMAP_TEXTURE_SLOTS / 4];");
    }

    [Fact]
    public void DrawBlockOffsets_AreTheLayoutsRows()
    {
        // HLSL packs these arrays of 16-byte rows back to back: five level rows a member, then three single rows.
        for (var i = 0; i < DrawBlockLayout.Length; i++)
        {
            Assert.Equal(DrawBlockLayout[i].Offset, CSharpOffsets[i]);
        }

        Assert.Equal(1392, TerrainPipelineFactory12.ClipmapDrawConstantsBytes);
        Assert.Equal(16, TerrainPipelineFactory12.ClipmapRowBytes);
    }

    [Fact]
    public void PixelProgram_DecodesTheWordAsTheReader()
    {
        var pixel = SourceContract.ReadShaderSource(PixelFile);

        // Fallout76LandTextureWord.Decode's two steps, mask for mask (the near miss: one step, or bit 15 kept).
        SourceContract.AssertOrder(pixel,
            "word = ((word & 0x7E00u) >> 9) | (word & 0x01C0u) | ((word & 0x003Fu) << 9);",
            "word = ((word & 0x7038u) >> 3) | (word & 0x01C0u) | ((word & 0x0E07u) << 3);");
        Assert.Equal((ushort)0x0249, Fallout76LandTextureWord.Decode(0x1248));
    }

    /// <summary>
    ///     FO76-GROUND-SEAMS D2: a linked level tests the finer window at each of the pixel's samples
    ///     (EvaluateAttributeAtSample of vTexel) and writes the kept samples as its output coverage, discarding only
    ///     when none is kept; at 1x it keeps the center test. Why a text pin: the defect is a rasterization behavior
    ///     only a D3D device shows and the device tests are opt-in, so without it the default suite would let each of
    ///     three plausible programs pass silently. Near misses: a discard by the pixel center (the dotted level edges
    ///     under 4x), a centroid modifier on vTexel (moves the mip selection at every triangle edge), sample-rate
    ///     shading (SV_SampleIndex or a sample interpolant: four times the shading of the whole ground).
    /// </summary>
    [Fact]
    public void PixelProgram_ClipsTheFinerWindowPerSample()
    {
        var pixel = SourceContract.ReadShaderSource(PixelFile);
        var mainStart = pixel.IndexOf("PSOutput main(PSInput input)", StringComparison.Ordinal);
        Assert.True(mainStart >= 0, "the pixel program's main does not return PSOutput");
        var main = pixel[mainStart..];

        SourceContract.AssertOrder(main,
            "float2 uvDy = ddy(uv);",
            "clip(dot(input.vWorldPos, uClipPlane.xyz) + uClipPlane.w);",
            "uint sampleCount = max(GetRenderTargetSampleCount(), 1u);",
            "int finer = uLevelLinks[level].x;",
            "float2 sampleTexel = EvaluateAttributeAtSample(input.vTexel, sampleIndex);",
            "if (!InsideWindow(sampleTexel * levelScale, low, high))",
            "kept |= 1u << sampleIndex;",
            "if (coverage == 0u)",
            "discard;",
            "output.coverage = coverage;");
        Assert.Contains("coverage = InsideWindow(fileSamples, low, high) ? 0u : coverage;", main,
            StringComparison.Ordinal);
        Assert.DoesNotContain("if (all(fileSamples > low) && all(fileSamples < high))", main,
            StringComparison.Ordinal);

        Assert.Contains("uint coverage : SV_Coverage;", SourceContract.Extract(pixel, "struct PSOutput", "};"),
            StringComparison.Ordinal);
        Assert.Contains("\n    float2 vTexel : TEXCOORD1;\n", SourceContract.Extract(pixel, "struct PSInput", "};"),
            StringComparison.Ordinal);
        Assert.DoesNotContain("centroid", pixel, StringComparison.Ordinal);
        Assert.DoesNotContain("SV_SampleIndex", pixel, StringComparison.Ordinal);
        Assert.DoesNotContain("sample float", pixel, StringComparison.Ordinal);
        Assert.DoesNotContain("sample float2", pixel, StringComparison.Ordinal);
    }

    [Fact]
    public void VertexProgram_ReadsItsListFromTheInstanceSlotsRegister_AndTheNextDrawnCoarserLevel()
    {
        var vertex = SourceContract.ReadShaderSource(VertexFile);

        Assert.Equal(5, GpuRootSignature12.Slots.ReferenceInstanceSrv);
        Assert.Contains("StructuredBuffer<uint> gPatchList : register(t8, space0);", vertex, StringComparison.Ordinal);
        Assert.Contains("uint entry = gPatchList[instanceId];", vertex, StringComparison.Ordinal);

        // The seam samples the level the renderer names (uLevelWindow[L].w), never "level + 1" (hidden levels).
        Assert.Contains("height = CoarserHeight(window.w, level, texel);", vertex, StringComparison.Ordinal);
        Assert.DoesNotContain("level + 1", vertex, StringComparison.Ordinal);
    }

    /// <summary>
    ///     No height read wraps (review C-2, C-3): the coarser level's two texels a side are clamped to its drawn
    ///     window, and a level's own height is read at its last texel at most, before the seam rule. Near misses: the
    ///     coarser reads at i0 + 1 unclamped (walls along level 0's outer edge at 64 cells), or the own height read at
    ///     the raw texel (the coarsest drawn level's east and north edges read the window's first column or row).
    /// </summary>
    [Fact]
    public void VertexProgram_ClampsEveryHeightReadToItsWindow()
    {
        var vertex = SourceContract.ReadShaderSource(VertexFile);
        var coarser = SourceContract.Extract(vertex, "float CoarserHeight(", "return lerp(");

        SourceContract.AssertOrder(coarser,
            "int4 coarserWindow = uLevelWindow[coarser];",
            "int2 windowLast = coarserWindow.xy + int2(coarserWindow.z, coarserWindow.z) * CLIPMAP_PATCH_TEXELS - " +
            "int2(1, 1);",
            "int2 i0 = clamp(int2(first), windowFirst, windowLast);",
            "int2 i1 = clamp(int2(first) + int2(1, 1), windowFirst, windowLast);",
            "float h00 = LoadPlane(heightIndex, wrapMask, i0);",
            "float h11 = LoadPlane(heightIndex, wrapMask, i1);");
        Assert.DoesNotContain("i0 + int2(1, 0)", coarser, StringComparison.Ordinal);

        SourceContract.AssertOrder(vertex,
            "int2 lastTexel = window.xy + int2(window.z, window.z) * CLIPMAP_PATCH_TEXELS - int2(1, 1);",
            "float height = LoadPlane(planes.x, planes.w, min(texel, lastTexel));",
            "height = CoarserHeight(window.w, level, texel);",
            "uint2 normalAt = asuint(min(texel, lastTexel)) & planes.w;");
        Assert.DoesNotContain("LoadPlane(planes.x, planes.w, texel)", vertex, StringComparison.Ordinal);
    }

    [Fact]
    public void Permutations_ListBothProgramsWithoutMacros_AndTheFoldIsGone()
    {
        var keys = GpuShaderBytecodePack12.CurrentPermutationKeys();
        Assert.Contains(GpuShaderCompiler12.BuildCacheKey(VertexFile, "main", "vs_5_1", []), keys);
        Assert.Contains(GpuShaderCompiler12.BuildCacheKey(PixelFile, "main", "ps_5_1", []), keys);
        Assert.DoesNotContain(ShaderPermutations.All,
            permutation => permutation.Macros.Any(macro => macro.Name == "TERRAIN_LOD_FOLD"));

        var nearTerrain = SourceContract.ReadShaderSource("terrain_textured.vert.hlsl");
        Assert.DoesNotContain("TERRAIN_LOD_FOLD", nearTerrain, StringComparison.Ordinal);
        Assert.DoesNotContain("uFoldRect", nearTerrain, StringComparison.Ordinal);
    }

    [Fact]
    public void WriteClipmapDrawConstants_PutsEveryTermAtItsOffset()
    {
        var levels = new TerrainClipmapLevelConstants[TerrainClipmapLayout.LevelCount];
        for (var level = 0; level < levels.Length; level++)
        {
            levels[level] = new TerrainClipmapLevelConstants(
                OriginX: -1000.5f - level,
                OriginY: 2000.25f + level,
                Spacing: 32 << level,
                TexelX: 12416 - level,
                TexelY: -5 - level,
                PatchesPerSide: 64,
                CoarserLevel: level == 4 ? -1 : level + 1,
                FinerLevel: level - 1,
                Drawn: level != 1,
                HeightIndex: (uint)(100 + level),
                NormalIndex: (uint)(200 + level),
                LandTextureIndex: (uint)(300 + level),
                WrapMask: 1023);
        }

        var world = new TerrainClipmapDrawWorld(
            HeightBase: -828f,
            HeightRange: 38909.996f,
            UvScale: 1f / 512f,
            ShowTextures: true,
            QuadrantMapIndex: 7,
            SetTableIndex: 8,
            QuadrantsX: 402,
            QuadrantsY: 401,
            SlotCount: 3,
            DefaultSlot: 2,
            HalfResolutionX: 12864,
            HalfResolutionY: 12800);
        uint[] slots = [41, 42, 43];
        var block = new byte[TerrainPipelineFactory12.ClipmapDrawConstantsBytes + 16];
        Array.Fill(block, (byte)0xCD);

        TerrainPipelineFactory12.WriteClipmapDrawConstants(block, levels, world, slots);

        // Level 3's row in every array (the near miss: one struct a level, rows interleaved).
        Assert.Equal(-1003.5f, BinaryPrimitives.ReadSingleLittleEndian(block.AsSpan(48)));
        Assert.Equal(2003.25f, BinaryPrimitives.ReadSingleLittleEndian(block.AsSpan(52)));
        Assert.Equal(256f, BinaryPrimitives.ReadSingleLittleEndian(block.AsSpan(56)));
        Assert.Equal(12413, BinaryPrimitives.ReadInt32LittleEndian(block.AsSpan(80 + 48)));
        Assert.Equal(-8, BinaryPrimitives.ReadInt32LittleEndian(block.AsSpan(80 + 52)));
        Assert.Equal(64, BinaryPrimitives.ReadInt32LittleEndian(block.AsSpan(80 + 56)));
        Assert.Equal(4, BinaryPrimitives.ReadInt32LittleEndian(block.AsSpan(80 + 60)));
        Assert.Equal(-1, BinaryPrimitives.ReadInt32LittleEndian(block.AsSpan(80 + 64 + 12)));
        Assert.Equal(2, BinaryPrimitives.ReadInt32LittleEndian(block.AsSpan(160 + 48)));
        Assert.Equal(1, BinaryPrimitives.ReadInt32LittleEndian(block.AsSpan(160 + 52)));
        Assert.Equal(0, BinaryPrimitives.ReadInt32LittleEndian(block.AsSpan(160 + 16 + 4)));
        Assert.Equal(103u, BinaryPrimitives.ReadUInt32LittleEndian(block.AsSpan(240 + 48)));
        Assert.Equal(203u, BinaryPrimitives.ReadUInt32LittleEndian(block.AsSpan(240 + 52)));
        Assert.Equal(303u, BinaryPrimitives.ReadUInt32LittleEndian(block.AsSpan(240 + 56)));
        Assert.Equal(1023u, BinaryPrimitives.ReadUInt32LittleEndian(block.AsSpan(240 + 60)));

        Assert.Equal(-828f, BinaryPrimitives.ReadSingleLittleEndian(block.AsSpan(320)));
        Assert.Equal(1f, BinaryPrimitives.ReadSingleLittleEndian(block.AsSpan(332)));
        Assert.Equal(7u, BinaryPrimitives.ReadUInt32LittleEndian(block.AsSpan(336)));
        Assert.Equal(401u, BinaryPrimitives.ReadUInt32LittleEndian(block.AsSpan(348)));
        Assert.Equal(3, BinaryPrimitives.ReadInt32LittleEndian(block.AsSpan(352)));
        Assert.Equal(12800, BinaryPrimitives.ReadInt32LittleEndian(block.AsSpan(364)));
        Assert.Equal(42u, BinaryPrimitives.ReadUInt32LittleEndian(block.AsSpan(372)));
        Assert.Equal(0u, BinaryPrimitives.ReadUInt32LittleEndian(block.AsSpan(380)));
        Assert.Equal(0u, BinaryPrimitives.ReadUInt32LittleEndian(block.AsSpan(1388)));

        // Nothing past the block is written.
        Assert.Equal(0xCD, block[1392]);
    }

    [Fact]
    public void WriteClipmapDrawConstants_RefusesWrongSpans()
    {
        var levels = new TerrainClipmapLevelConstants[TerrainClipmapLayout.LevelCount];
        var world = new TerrainClipmapDrawWorld(0f, 1f, 1f, true, 0, 0, 1, 1, 1, 0, 0, 0);
        uint[] slots = [1];

        Assert.Throws<ArgumentException>(() => TerrainPipelineFactory12.WriteClipmapDrawConstants(
            new byte[TerrainPipelineFactory12.ClipmapDrawConstantsBytes - 1], levels, world, slots));
        Assert.Throws<ArgumentException>(() => TerrainPipelineFactory12.WriteClipmapDrawConstants(
            new byte[TerrainPipelineFactory12.ClipmapDrawConstantsBytes], levels.AsSpan(0, 4), world, slots));
        Assert.Throws<ArgumentException>(() => TerrainPipelineFactory12.WriteClipmapDrawConstants(
            new byte[TerrainPipelineFactory12.ClipmapDrawConstantsBytes], levels, world, new uint[2]));
    }

    [Trait("Category", TestCategories.ShaderCompile)]
    [Theory]
    [MemberData(nameof(GridPrograms))]
    public void BothProgramsCompile_WithTheCSharpDrawBlock(string file)
    {
        ShaderCompileTestGuard.SkipUnlessEnabled();

        var bytecode = file == VertexFile
            ? TerrainPipelineFactory12.CompileClipmapVertexShader()
            : TerrainPipelineFactory12.CompileClipmapPixelShader();
        Assert.False(bytecode.IsEmpty);
        using var reflection = Compiler.Reflect<ID3D12ShaderReflection>(bytecode.Span);

        using var block = reflection.GetConstantBufferByName("ClipmapDraw");
        Assert.Equal(TerrainPipelineFactory12.ClipmapDrawConstantsBytes, (int)block.Description.Size);
        foreach (var (name, offset) in DrawBlockLayout)
        {
            using var variable = block.GetVariableByName(name);
            Assert.Equal(offset, (int)variable.Description.StartOffset);
        }
    }

    [Trait("Category", TestCategories.ShaderCompile)]
    [Fact]
    public void VertexProgram_ReadsOnlySystemValues()
    {
        ShaderCompileTestGuard.SkipUnlessEnabled();

        var bytecode = TerrainPipelineFactory12.CompileClipmapVertexShader();
        using var reflection = Compiler.Reflect<ID3D12ShaderReflection>(bytecode.Span);

        // SV_VertexID and SV_InstanceID only: the grid pipelines bind no input layout.
        Assert.Equal(2, (int)reflection.Description.InputParameters);
        for (var i = 0u; i < reflection.Description.InputParameters; i++)
        {
            Assert.NotEqual(SystemValueType.Undefined, reflection.GetInputParameterDescription(i).SystemValueType);
        }
    }

    /// <summary>
    ///     FO76-GROUND-SEAMS D2 as compiled: the pixel program writes one coverage output and takes no sample index
    ///     (sample-frequency execution would show there). Near misses: the coverage output dropped by a refactor; an
    ///     SV_SampleIndex input that makes the whole ground shade per sample.
    /// </summary>
    [Trait("Category", TestCategories.ShaderCompile)]
    [Fact]
    public void PixelProgram_WritesCoverage_AndRunsPerPixel()
    {
        ShaderCompileTestGuard.SkipUnlessEnabled();

        var bytecode = TerrainPipelineFactory12.CompileClipmapPixelShader();
        Assert.False(bytecode.IsEmpty);
        using var reflection = Compiler.Reflect<ID3D12ShaderReflection>(bytecode.Span);

        var coverageOutputs = 0;
        for (var i = 0u; i < reflection.Description.OutputParameters; i++)
        {
            if (reflection.GetOutputParameterDescription(i).SystemValueType == SystemValueType.Coverage)
            {
                coverageOutputs++;
            }
        }

        Assert.Equal(1, coverageOutputs);
        for (var i = 0u; i < reflection.Description.InputParameters; i++)
        {
            Assert.NotEqual(SystemValueType.SampleIndex, reflection.GetInputParameterDescription(i).SystemValueType);
        }
    }

    private static Dictionary<string, double> Defines(string shader)
    {
        var defines = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (Match match in DefinePattern.Matches(shader))
        {
            var text = match.Groups[2].Value;
            defines[match.Groups[1].Value] = text.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
                ? Convert.ToInt64(text[2..], 16)
                : double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);
        }

        return defines;
    }

    private static string Normalize(string text)
    {
        return text.Replace("\r\n", "\n", StringComparison.Ordinal);
    }
}
