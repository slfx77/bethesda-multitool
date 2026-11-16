using System.Buffers.Binary;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Terrain;
using BethesdaMultitool.Core.WorldData.TerrainClipmap;
using Slfx77.Multitool.WinUI.Direct3D12.Shaders;
using Vortice.D3DCompiler;
using Vortice.Direct3D;
using Vortice.Direct3D12;
using Vortice.DXGI;
using D12 = Vortice.Direct3D12;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
///     Compiles the embedded terrain HLSL shaders and builds the graphics pipeline states the
///     <c>TerrainRenderer12</c> uses: the textured color PSO and its mirror-winding twin, a
///     depth-only variant (same vertex path + depth state, no pixel shader, no render targets) for
///     the top-down overlay's depth pre-pass, and the sun-shadow depth PSO. Pure setup — holds no
///     state and issues no GPU commands.
///     <para>
///         Everything is keyed by <b>blend-quad count</b> since phase 3d: the shader permutation and
///         the input layout have to be chosen together, because D3D12 rejects a PSO whose vertex
///         shader declares an input the layout omits. The two depth passes compile at quad count 0
///         and so need no per-cell variants at all.
///     </para>
///     <para>
///         The Fallout 76 terrain grids (FO76-CLIPMAP-DRAW K2) have their own two programs
///         (<see cref="ClipmapVertexShaderFile" />, <see cref="ClipmapPixelShaderFile" />), no input layout (every
///         vertex is rebuilt from <c>SV_VertexID</c> and its patch's list entry), and their own family of three
///         pipelines: <see cref="BuildClipmapColorPipelineStates" /> (color and mirror) and
///         <see cref="BuildClipmapShadowPipelineState" />. Their per-draw block at <c>b1</c> is written by
///         <see cref="WriteClipmapDrawConstants" />.
///     </para>
/// </summary>
internal static class TerrainPipelineFactory12
{
    private const string VertexShaderFile = "terrain_textured.vert.hlsl";
    private const string PixelShaderFile = "terrain_textured.frag.hlsl";

    /// <summary>The macro both terrain shaders switch their layer-weight count on.</summary>
    public const string BlendQuadMacro = "TERRAIN_BLEND_QUADS";

    /// <summary>The terrain grids' vertex program (no macros; <c>ShaderPermutations.Terrain</c> lists it).</summary>
    public const string ClipmapVertexShaderFile = "fo76_clipmap.vert.hlsl";

    /// <summary>The terrain grids' pixel program (no macros; <c>ShaderPermutations.Terrain</c> lists it).</summary>
    public const string ClipmapPixelShaderFile = "fo76_clipmap.frag.hlsl";

    /// <summary>Pipelines in a terrain grid family: color, mirror, shadow.</summary>
    public const int ClipmapPipelineCapacity = 3;

    /// <summary>The terrain grid family's color pipeline slot.</summary>
    public const int ClipmapColorPipelineSlot = 0;

    /// <summary>The terrain grid family's mirror-winding pipeline slot.</summary>
    public const int ClipmapMirrorPipelineSlot = 1;

    /// <summary>The terrain grid family's sun-shadow pipeline slot.</summary>
    public const int ClipmapShadowPipelineSlot = 2;

    /// <summary>
    ///     Texture slots the grids' per-draw block maps to bindless indices: 256, because a quadrant's texture-set
    ///     entry is one byte (<c>BtdFile.GetCellTextureSet</c>: 1 to 255 name the file's table, the default slot is
    ///     one past it). Shader: <c>CLIPMAP_TEXTURE_SLOTS</c>.
    /// </summary>
    public const int ClipmapTextureSlotLimit = 256;

    /// <summary>Bytes of one level row in the per-draw block (one float4, int4 or uint4).</summary>
    public const int ClipmapRowBytes = 16;

    /// <summary>Byte offset of <c>uLevelOrigin[5]</c> (float4: origin x, y less the render origin; spacing).</summary>
    public const int ClipmapLevelOriginOffset = 0;

    /// <summary>Byte offset of <c>uLevelWindow[5]</c> (int4: first texel x, y; patches; next drawn coarser).</summary>
    public const int ClipmapLevelWindowOffset =
        ClipmapLevelOriginOffset + (TerrainClipmapLayout.LevelCount * ClipmapRowBytes);

    /// <summary>
    ///     Byte offset of <c>uLevelLinks[5]</c> (int4: the finer level whose window this level clips, or -1; drawn; 0;
    ///     0).
    /// </summary>
    public const int ClipmapLevelLinksOffset =
        ClipmapLevelWindowOffset + (TerrainClipmapLayout.LevelCount * ClipmapRowBytes);

    /// <summary>Byte offset of <c>uLevelTextures[5]</c> (uint4: height, normal, word indices; wrap mask).</summary>
    public const int ClipmapLevelTexturesOffset =
        ClipmapLevelLinksOffset + (TerrainClipmapLayout.LevelCount * ClipmapRowBytes);

    /// <summary>Byte offset of <c>uHeightRange</c> (float4: minH less origin z; maxH - minH; UV scale; on).</summary>
    public const int ClipmapHeightRangeOffset =
        ClipmapLevelTexturesOffset + (TerrainClipmapLayout.LevelCount * ClipmapRowBytes);

    /// <summary>Byte offset of <c>uWorldTextures</c> (uint4: quadrant map, table indices; quadrants x, y).</summary>
    public const int ClipmapWorldTexturesOffset = ClipmapHeightRangeOffset + ClipmapRowBytes;

    /// <summary>Byte offset of <c>uSlots</c> (int4: slots in use; default slot; res / 2 on x, y).</summary>
    public const int ClipmapSlotsOffset = ClipmapWorldTexturesOffset + ClipmapRowBytes;

    /// <summary>Byte offset of <c>uSlotDiffuse[64]</c> (uint4 rows, four slots a row).</summary>
    public const int ClipmapSlotDiffuseOffset = ClipmapSlotsOffset + ClipmapRowBytes;

    /// <summary>The whole per-draw block at <c>b1</c>: 1,392 bytes.</summary>
    public const int ClipmapDrawConstantsBytes = ClipmapSlotDiffuseOffset + (ClipmapTextureSlotLimit * sizeof(uint));

    /// <summary>Gets an embedded shader permutation through the application cache and Shared compiler.</summary>
    /// <param name="name">Embedded shader file name.</param>
    /// <param name="entryPoint">HLSL entry point.</param>
    /// <param name="profile">Native compiler target profile.</param>
    /// <returns>Read-only cached DXBC passed directly to native pipeline creation without a payload copy.</returns>
    public static ReadOnlyMemory<byte> CompileEmbeddedShader(string name, string entryPoint, string profile) =>
        GpuShaderCompiler12.Compile(name, entryPoint, profile);

    /// <summary>Terrain vertex shader reading <paramref name="blendQuadCount" /> layer-weight quads.</summary>
    /// <returns>Read-only cached vertex bytecode for the requested layer-weight layout.</returns>
    public static ReadOnlyMemory<byte> CompileVertexShader(int blendQuadCount) =>
        GpuShaderCompiler12.Compile(VertexShaderFile, "main", "vs_5_1", BlendQuadMacros(blendQuadCount));

    /// <summary>The terrain grids' vertex program (color, mirror and shadow passes).</summary>
    /// <returns>Read-only cached vertex bytecode.</returns>
    public static ReadOnlyMemory<byte> CompileClipmapVertexShader() =>
        GpuShaderCompiler12.Compile(ClipmapVertexShaderFile, "main", "vs_5_1");

    /// <summary>The terrain grids' pixel program.</summary>
    /// <returns>Read-only cached pixel bytecode.</returns>
    public static ReadOnlyMemory<byte> CompileClipmapPixelShader() =>
        GpuShaderCompiler12.Compile(ClipmapPixelShaderFile, "main", "ps_5_1");

    /// <summary>Terrain pixel shader for the same count. Never compiled at 0 — see the class remarks.</summary>
    /// <returns>Read-only cached pixel bytecode for the requested layer-weight layout.</returns>
    public static ReadOnlyMemory<byte> CompilePixelShader(int blendQuadCount) =>
        GpuShaderCompiler12.Compile(PixelShaderFile, "main", "ps_5_1", BlendQuadMacros(blendQuadCount));

    /// <summary>
    ///     Warms <see cref="GpuShaderCompiler12" />'s process-lifetime bytecode cache for a
    ///     permutation, so the render thread pays only <c>CreateGraphicsPipelineState</c> when the
    ///     first cell of that width uploads.
    ///     <para>
    ///         Called from the background cell-build tasks, which is where a permutation is first
    ///         KNOWN to be needed and the one place the FXC compile costs nothing visible. Safe off
    ///         the render thread: the compiler holds no GPU state, its cache is a
    ///         <c>ConcurrentDictionary</c>, and each compile now owns its include handler (a shared
    ///         one was the 2026-08-24 <c>X1505</c> race).
    ///     </para>
    /// </summary>
    public static void PrecompileBlendPermutation(int blendQuadCount)
    {
        CompileVertexShader(blendQuadCount);
        CompilePixelShader(blendQuadCount);
    }

    private static ShaderMacro[] BlendQuadMacros(int blendQuadCount) =>
        [new ShaderMacro(BlendQuadMacro, blendQuadCount.ToString(CultureInfo.InvariantCulture))];

    /// <summary>
    ///     Build the color pipeline state and its mirror-winding twin from the compiled shader
    ///     bytecode and the matching terrain input layout. Both share the reversed-Z depth state,
    ///     back-face cull, and MSAA settings.
    /// </summary>
    /// <param name="gpu">Borrowed device supplying the scene sample count.</param>
    /// <param name="pipelineResources">Retained family sharing the world root and owning the returned handles.</param>
    /// <param name="blendQuadCount">Layer-weight width, from one through the maximum supported terrain width.</param>
    /// <param name="vsBytecode">Compiled vertex shader matching the requested layer-weight width.</param>
    /// <param name="psBytecode">Compiled pixel shader matching the requested layer-weight width.</param>
    /// <param name="inputElements">Vertex layout matching both shader permutations.</param>
    /// <returns>Borrowed color and mirror handles, published together only after both are available.</returns>
    /// <remarks>A failed mirror allocation leaves the first handle owned for a retry using the same permutation.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">The layer-weight width is outside the supported range.</exception>
    public static (ID3D12PipelineState Pso, ID3D12PipelineState MirrorPso)
        BuildColorPipelineStates(
        GpuDevice12 gpu,
        ShaderPipelineResources pipelineResources,
        int blendQuadCount,
        ReadOnlyMemory<byte> vsBytecode,
        ReadOnlyMemory<byte> psBytecode,
        InputElementDescription[] inputElements)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(blendQuadCount, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(blendQuadCount, TerrainVertexLayout.MaxBlendQuads);
        var colorSlot = 2 + 2 * (blendQuadCount - 1);
        return BuildColorPair(gpu, pipelineResources, colorSlot, vsBytecode, psBytecode,
            new InputLayoutDescription(inputElements));
    }

    /// <summary>
    ///     The terrain grids' color pipeline and its mirror-winding twin (FO76-CLIPMAP-DRAW K2): the near terrain's
    ///     rasterizer, reversed-Z depth and opaque blend, the grid programs, and no input layout. Slots
    ///     <see cref="ClipmapColorPipelineSlot" /> and <see cref="ClipmapMirrorPipelineSlot" /> of a family of
    ///     <see cref="ClipmapPipelineCapacity" /> created from the world root.
    /// </summary>
    /// <param name="gpu">Borrowed device supplying the scene sample count.</param>
    /// <param name="pipelineResources">The grids' own family sharing the world root.</param>
    /// <returns>Borrowed color and mirror handles retained by the family.</returns>
    public static (ID3D12PipelineState Pso, ID3D12PipelineState MirrorPso) BuildClipmapColorPipelineStates(
        GpuDevice12 gpu,
        ShaderPipelineResources pipelineResources)
    {
        return BuildColorPair(gpu, pipelineResources, ClipmapColorPipelineSlot, CompileClipmapVertexShader(),
            CompileClipmapPixelShader(), new InputLayoutDescription(Array.Empty<InputElementDescription>()));
    }

    /// <summary>
    ///     The terrain grids' sun-shadow pipeline: the near terrain's shadow state (single sample, cull none, negative
    ///     bias) with the grid vertex program and no input layout, at <see cref="ClipmapShadowPipelineSlot" />.
    /// </summary>
    /// <param name="pipelineResources">The grids' own family sharing the world root.</param>
    /// <returns>The borrowed shadow handle retained by the family.</returns>
    public static ID3D12PipelineState BuildClipmapShadowPipelineState(ShaderPipelineResources pipelineResources)
    {
        return BuildShadow(pipelineResources, ClipmapShadowPipelineSlot, CompileClipmapVertexShader(),
            new InputLayoutDescription(Array.Empty<InputElementDescription>()));
    }

    /// <summary>
    ///     Writes the terrain grids' per-draw block (<c>cbuffer ClipmapDraw : register(b1)</c> of both grid programs)
    ///     in its HLSL layout: the offsets are the <c>Clipmap*Offset</c> constants, pinned against the compiled
    ///     programs by <c>TerrainClipmapShaderCompileTests</c>. Slots past <paramref name="slotDiffuse" /> are 0.
    /// </summary>
    /// <param name="destination">At least <see cref="ClipmapDrawConstantsBytes" /> bytes.</param>
    /// <param name="levels">Five rows, level 0 first; a level not drawn has <c>Drawn</c> false.</param>
    /// <param name="world">The world's terms.</param>
    /// <param name="slotDiffuse">The diffuse bindless index of every texture slot in use, slot 0 first.</param>
    /// <exception cref="ArgumentException">A span has the wrong length.</exception>
    internal static void WriteClipmapDrawConstants(Span<byte> destination,
        ReadOnlySpan<TerrainClipmapLevelConstants> levels, in TerrainClipmapDrawWorld world,
        ReadOnlySpan<uint> slotDiffuse)
    {
        if (destination.Length < ClipmapDrawConstantsBytes)
        {
            throw new ArgumentException("The terrain grid block needs 1,392 bytes.", nameof(destination));
        }

        if (levels.Length != TerrainClipmapLayout.LevelCount)
        {
            throw new ArgumentException("The terrain grid block holds five levels.", nameof(levels));
        }

        if (slotDiffuse.Length > ClipmapTextureSlotLimit || world.SlotCount != slotDiffuse.Length)
        {
            throw new ArgumentException("One diffuse index a texture slot in use, at most 256.", nameof(slotDiffuse));
        }

        var block = destination[..ClipmapDrawConstantsBytes];
        block.Clear();
        for (var level = 0; level < TerrainClipmapLayout.LevelCount; level++)
        {
            var row = levels[level];
            var at = level * ClipmapRowBytes;
            WriteFloats(block[(ClipmapLevelOriginOffset + at)..], row.OriginX, row.OriginY, row.Spacing, 0f);
            WriteInts(block[(ClipmapLevelWindowOffset + at)..], row.TexelX, row.TexelY, row.PatchesPerSide,
                row.CoarserLevel);
            WriteInts(block[(ClipmapLevelLinksOffset + at)..], row.FinerLevel, row.Drawn ? 1 : 0, 0, 0);
            WriteUInts(block[(ClipmapLevelTexturesOffset + at)..], row.HeightIndex, row.NormalIndex,
                row.LandTextureIndex, row.WrapMask);
        }

        WriteFloats(block[ClipmapHeightRangeOffset..], world.HeightBase, world.HeightRange, world.UvScale,
            world.ShowTextures ? 1f : 0f);
        WriteUInts(block[ClipmapWorldTexturesOffset..], world.QuadrantMapIndex, world.SetTableIndex,
            (uint)world.QuadrantsX, (uint)world.QuadrantsY);
        WriteInts(block[ClipmapSlotsOffset..], world.SlotCount, world.DefaultSlot, world.HalfResolutionX,
            world.HalfResolutionY);
        for (var slot = 0; slot < slotDiffuse.Length; slot++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(block[(ClipmapSlotDiffuseOffset + (slot * sizeof(uint)))..],
                slotDiffuse[slot]);
        }
    }

    private static void WriteFloats(Span<byte> destination, float x, float y, float z, float w)
    {
        BinaryPrimitives.WriteSingleLittleEndian(destination, x);
        BinaryPrimitives.WriteSingleLittleEndian(destination[4..], y);
        BinaryPrimitives.WriteSingleLittleEndian(destination[8..], z);
        BinaryPrimitives.WriteSingleLittleEndian(destination[12..], w);
    }

    private static void WriteInts(Span<byte> destination, int x, int y, int z, int w)
    {
        BinaryPrimitives.WriteInt32LittleEndian(destination, x);
        BinaryPrimitives.WriteInt32LittleEndian(destination[4..], y);
        BinaryPrimitives.WriteInt32LittleEndian(destination[8..], z);
        BinaryPrimitives.WriteInt32LittleEndian(destination[12..], w);
    }

    private static void WriteUInts(Span<byte> destination, uint x, uint y, uint z, uint w)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(destination, x);
        BinaryPrimitives.WriteUInt32LittleEndian(destination[4..], y);
        BinaryPrimitives.WriteUInt32LittleEndian(destination[8..], z);
        BinaryPrimitives.WriteUInt32LittleEndian(destination[12..], w);
    }

    /// <summary>
    ///     The color pipeline and its mirror-winding twin at <paramref name="colorSlot" /> and the slot after it: the
    ///     near terrain's rasterizer, reversed-Z depth and opaque blend at the scene's sample count. Internal for
    ///     TerrainClipmapCoverageGpuTests, which pairs the grids' pixel program with a test vertex program under this
    ///     state.
    /// </summary>
    /// <param name="gpu">Borrowed device supplying the scene sample count.</param>
    /// <param name="pipelineResources">Retained family sharing the world root and owning the returned handles.</param>
    /// <param name="colorSlot">The color pipeline's slot; the mirror twin takes the next one.</param>
    /// <param name="vsBytecode">Compiled vertex program.</param>
    /// <param name="psBytecode">Compiled pixel program.</param>
    /// <param name="inputLayout">The vertex layout the vertex program reads (empty for the grids).</param>
    /// <returns>Borrowed color and mirror handles retained by the family.</returns>
    internal static (ID3D12PipelineState Pso, ID3D12PipelineState MirrorPso) BuildColorPair(
        GpuDevice12 gpu,
        ShaderPipelineResources pipelineResources,
        int colorSlot,
        ReadOnlyMemory<byte> vsBytecode,
        ReadOnlyMemory<byte> psBytecode,
        InputLayoutDescription inputLayout)
    {
        var rasterizer = new D12.RasterizerDescription
        {
            FillMode = D12.FillMode.Solid,
            CullMode = D12.CullMode.Back,
            FrontCounterClockwise = true,
            DepthClipEnable = true,
            // Required for triangle edges to be antialiased on a multisampled RT: with this FALSE,
            // primitives render aliased even into an MSAA target. No-op when the scene isn't MSAA.
            MultisampleEnable = gpu.SceneSampleCount > 1,
        };

        var depth = new D12.DepthStencilDescription
        {
            DepthEnable = true,
            DepthWriteMask = D12.DepthWriteMask.All,
            DepthFunc = ComparisonFunction.GreaterEqual, // reversed-Z (near→1, far→0); depth clear = 0
            StencilEnable = false,
        };

        var blend = new D12.BlendDescription
        {
            AlphaToCoverageEnable = false,
            IndependentBlendEnable = false,
        };
        blend.RenderTarget[0] = new D12.RenderTargetBlendDescription
        {
            BlendEnable = false,
            RenderTargetWriteMask = D12.ColorWriteEnable.All,
        };

        var psoDesc = new GraphicsPipelineStateDescription
        {
            RootSignature = pipelineResources.RootSignature,
            VertexShader = vsBytecode,
            PixelShader = psBytecode,
            BlendState = blend,
            RasterizerState = rasterizer,
            DepthStencilState = depth,
            InputLayout = inputLayout,
            PrimitiveTopologyType = PrimitiveTopologyType.Triangle,
            RenderTargetFormats = new[] { Gpu.D3D12.GpuSceneFormats.SceneColor },
            DepthStencilFormat = Format.D32_Float,
            SampleDescription = new SampleDescription((uint)gpu.SceneSampleCount, 0),
            SampleMask = uint.MaxValue,
        };
        if (!pipelineResources.TryGetPipeline(colorSlot, out var pso))
        {
            pso = pipelineResources.CreateGraphics(colorSlot, psoDesc);
        }

        // Mirror-winding twin of the color PSO for the water-reflection pass: a mirrored
        // (negative-determinant) viewProj flips screen-space winding, so the mirror pass draws
        // terrain with the front-face orientation reversed instead of culling everything visible.
        var mirrorRasterizer = rasterizer;
        mirrorRasterizer.FrontCounterClockwise = false;
        var mirrorPsoDesc = psoDesc;
        mirrorPsoDesc.RasterizerState = mirrorRasterizer;
        if (!pipelineResources.TryGetPipeline(colorSlot + 1, out var mirrorPso))
        {
            mirrorPso = pipelineResources.CreateGraphics(colorSlot + 1, mirrorPsoDesc);
        }

        return (pso!, mirrorPso!);
    }

    /// <summary>
    ///     Depth-only PSO: the same vertex path and depth state as the color PSO, but no pixel
    ///     shader and no render targets, so it writes only the depth buffer. Used by the top-down
    ///     overlay pre-pass. Built from the quad-count-0 vertex shader and layout, so this pass
    ///     fetches no layer weights at all — it discarded every one of them before.
    /// </summary>
    /// <param name="gpu">Borrowed device supplying the scene sample count.</param>
    /// <param name="pipelineResources">Retained family sharing the world root and owning reserved slot zero.</param>
    /// <param name="vsBytecode">Compiled zero-quad vertex shader.</param>
    /// <param name="inputElements">Zero-quad terrain vertex layout.</param>
    /// <returns>The borrowed depth-only handle retained by the family.</returns>
    public static ID3D12PipelineState BuildDepthOnlyPipelineState(
        GpuDevice12 gpu,
        ShaderPipelineResources pipelineResources,
        ReadOnlyMemory<byte> vsBytecode,
        InputElementDescription[] inputElements)
    {
        var psoDesc = new GraphicsPipelineStateDescription
        {
            RootSignature = pipelineResources.RootSignature,
            VertexShader = vsBytecode,
            BlendState = D12.BlendDescription.Opaque,
            RasterizerState = new D12.RasterizerDescription
            {
                FillMode = D12.FillMode.Solid,
                CullMode = D12.CullMode.Back,
                FrontCounterClockwise = true,
                DepthClipEnable = true,
                MultisampleEnable = gpu.SceneSampleCount > 1,
            },
            DepthStencilState = new D12.DepthStencilDescription
            {
                DepthEnable = true,
                DepthWriteMask = D12.DepthWriteMask.All,
                DepthFunc = ComparisonFunction.GreaterEqual, // reversed-Z, same as the color PSO
                StencilEnable = false,
            },
            InputLayout = new InputLayoutDescription(inputElements),
            PrimitiveTopologyType = PrimitiveTopologyType.Triangle,
            RenderTargetFormats = Array.Empty<Format>(),
            DepthStencilFormat = Format.D32_Float,
            SampleDescription = new SampleDescription((uint)gpu.SceneSampleCount, 0),
            SampleMask = uint.MaxValue,
        };
        return pipelineResources.CreateGraphics(0, psoDesc);
    }

    /// <summary>
    ///     Sun-shadow depth PSO: like the depth-only variant but always SINGLE-sample (the shadow
    ///     map is never MSAA regardless of the scene), cull NONE (a grazing sun sees the back faces
    ///     of slopes — culling them leaks light through hills), and a NEGATIVE depth bias (reversed-Z
    ///     stores larger values nearer the light, so the acne fix pushes stored depth SMALLER).
    ///     Mirrors <c>ReferencePipelineFactory12.CreateShadowPipelineState</c>.
    /// </summary>
    /// <param name="pipelineResources">Retained family sharing the world root and owning reserved slot one.</param>
    /// <param name="vsBytecode">Compiled zero-quad vertex shader.</param>
    /// <param name="inputElements">Zero-quad terrain vertex layout.</param>
    /// <returns>The borrowed single-sample shadow handle retained by the family.</returns>
    public static ID3D12PipelineState BuildShadowPipelineState(
        ShaderPipelineResources pipelineResources,
        ReadOnlyMemory<byte> vsBytecode,
        InputElementDescription[] inputElements)
    {
        return BuildShadow(pipelineResources, 1, vsBytecode, new InputLayoutDescription(inputElements));
    }

    private static ID3D12PipelineState BuildShadow(
        ShaderPipelineResources pipelineResources,
        int slot,
        ReadOnlyMemory<byte> vsBytecode,
        InputLayoutDescription inputLayout)
    {
        var rasterizer = new D12.RasterizerDescription
        {
            FillMode = D12.FillMode.Solid,
            CullMode = D12.CullMode.None,
            FrontCounterClockwise = true,
            DepthClipEnable = true,
            DepthBias = -1000,
            DepthBiasClamp = 0f,
            SlopeScaledDepthBias = -2f,
        };

        var depth = new D12.DepthStencilDescription
        {
            DepthEnable = true,
            DepthWriteMask = D12.DepthWriteMask.All,
            DepthFunc = ComparisonFunction.GreaterEqual, // reversed-Z, same as the scene PSOs
            StencilEnable = false,
        };

        var psoDesc = new GraphicsPipelineStateDescription
        {
            RootSignature = pipelineResources.RootSignature,
            VertexShader = vsBytecode,
            BlendState = D12.BlendDescription.Opaque,
            RasterizerState = rasterizer,
            DepthStencilState = depth,
            InputLayout = inputLayout,
            PrimitiveTopologyType = PrimitiveTopologyType.Triangle,
            RenderTargetFormats = Array.Empty<Format>(),
            DepthStencilFormat = Format.D32_Float,
            SampleDescription = new SampleDescription(1, 0),
            SampleMask = uint.MaxValue,
        };
        return pipelineResources.CreateGraphics(slot, psoDesc);
    }
}

/// <summary>
///     One level's row of the terrain grids' per-draw block
///     (<see cref="TerrainPipelineFactory12.WriteClipmapDrawConstants" />), filled by the renderer from the DRAWN
///     frame of the pass.
/// </summary>
/// <param name="OriginX">World X of texel <paramref name="TexelX" /> less the render origin's X (in double).</param>
/// <param name="OriginY">World Y of texel <paramref name="TexelY" /> less the render origin's Y.</param>
/// <param name="Spacing">The level's texel spacing in world units: 32 x 2^L.</param>
/// <param name="TexelX">The drawn window's first texel on X (absolute, from file sample 0).</param>
/// <param name="TexelY">The drawn window's first texel on Y.</param>
/// <param name="PatchesPerSide">The level's patches a side (64; W0 / 16 at level 0).</param>
/// <param name="CoarserLevel">The next DRAWN coarser level (hidden and absent levels skipped), or -1.</param>
/// <param name="FinerLevel">
///     The finer drawn level whose window this level clips per sample (TerrainClipmapFrame.FinerClipLevel), or -1.
/// </param>
/// <param name="Drawn">Whether the pass draws the level.</param>
/// <param name="HeightIndex">The height texture's bindless index.</param>
/// <param name="NormalIndex">The normal texture's bindless index.</param>
/// <param name="LandTextureIndex">The land-texture word texture's bindless index.</param>
/// <param name="WrapMask">The texture side less 1.</param>
internal readonly record struct TerrainClipmapLevelConstants(
    float OriginX,
    float OriginY,
    float Spacing,
    int TexelX,
    int TexelY,
    int PatchesPerSide,
    int CoarserLevel,
    int FinerLevel,
    bool Drawn,
    uint HeightIndex,
    uint NormalIndex,
    uint LandTextureIndex,
    uint WrapMask);

/// <summary>The world's terms of the terrain grids' per-draw block.</summary>
/// <param name="HeightBase">minH less the render origin's Z.</param>
/// <param name="HeightRange">maxH - minH.</param>
/// <param name="UvScale">The diffuse UV scale (world units to texture repeats, as the near terrain's).</param>
/// <param name="ShowTextures">The "show textures" debug mode.</param>
/// <param name="QuadrantMapIndex">The quadrant map's bindless index.</param>
/// <param name="SetTableIndex">The texture-set table's bindless index.</param>
/// <param name="QuadrantsX">The map's quadrants on X.</param>
/// <param name="QuadrantsY">The map's quadrants on Y.</param>
/// <param name="SlotCount">Texture slots in use (<c>TextureSlotCount</c>), at most 256.</param>
/// <param name="DefaultSlot">The default slot (<c>TerrainClipmapTextureSets.DefaultTextureSlot</c>).</param>
/// <param name="HalfResolutionX">res / 2 on X in file samples (<c>TerrainClipmapLayout.HalfResolution</c>).</param>
/// <param name="HalfResolutionY">res / 2 on Y.</param>
internal readonly record struct TerrainClipmapDrawWorld(
    float HeightBase,
    float HeightRange,
    float UvScale,
    bool ShowTextures,
    uint QuadrantMapIndex,
    uint SetTableIndex,
    int QuadrantsX,
    int QuadrantsY,
    int SlotCount,
    int DefaultSlot,
    int HalfResolutionX,
    int HalfResolutionY);
