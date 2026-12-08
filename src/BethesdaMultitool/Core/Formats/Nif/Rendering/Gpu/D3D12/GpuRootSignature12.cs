using Slfx77.Multitool.WinUI.Direct3D12.Shaders;
using Vortice.Direct3D12;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;

/// <summary>
///     Shared root signature for the D3D12 live renderers. Lays out the binding contract
///     that all renderer shaders compile against.
///     <para>
///         Slot layout (see <see cref="Slots" />):
///     </para>
///     <list type="bullet">
///         <item>0: root CBV at <c>b0</c> — per-frame uniforms (viewProj). VS + PS.</item>
///         <item>1: root CBV at <c>b1</c> — per-draw uniforms (world matrix + flags). VS + PS.</item>
///         <item>2: root CBV at <c>b2</c> — per-mode/debug uniforms. VS + PS.</item>
///         <item>3: legacy descriptor table for <c>t0..t7, space0</c> — water and transition SRVs. VS + PS.</item>
///         <item>
///             4: unbounded descriptor table for <c>t0..</c> in space 1 — bindless Texture2D
///             views. VS + PS. (The TextureCube space-2 and Texture2DMS space-3 aliases over the same
///             heap live in slots 9/10 — one unbounded range per table; see those slots.)
///         </item>
///         <item>5: root SRV at <c>t8, space0</c> — reference instance structured buffer. VS.</item>
///         <item>6: root CBV at <c>b3</c> — shared scene atmosphere. VS + PS.</item>
///         <item>7: root SRV at <c>t9, space0</c> — placed point-light buffer. PS.</item>
///         <item>
///             8: one-descriptor UAV table at <c>u0, space0</c> — water prepass output
///             (classic noise or opt-in FO4/FO76 dynamic maps). Compute only.
///         </item>
///         <item>
///             13: root SRV at <c>t11, space0</c>: the Starfield layer-stack records (448 bytes each, record 0 a
///             zero record; bound every frame, to the frame constants when the ring is full;
///             <c>starfield_layer_stack_draw.hlsli</c>). PS.
///         </item>
///     </list>
///     <para>
///         Root CBVs at slots 0/1 are faster than descriptor tables for the
///         frequently-updated uniforms — no indirection.
///     </para>
///     <para>
///         v3 Pass 4 Step 4a — SRV table is now UNBOUNDED (`numDescriptors = uint.MaxValue`),
///         which needs only Resource Binding Tier 2 (feature level 12_0). Textures live
///         at stable slot indices in a shader-visible persistent SRV heap; shaders sample
///         via <c>Texture2D textures[] : register(t0, space1)</c> + <c>NonUniformResourceIndex</c>
///         lookup keyed by a per-instance/per-cell <c>TexIndices</c> uint passed through
///         the per-draw or per-instance constant data. Per-batch
///         <c>CopyDescriptorsSimple + SetGraphicsRootDescriptorTable</c> goes away;
///         the table is bound once per frame at the heap start.
///     </para>
///     <para>
///         <c>AllowInputAssemblerInputLayout</c> is on — D3D12's spec requires it when
///         shaders bind an input layout via IA.
///     </para>
/// </summary>
internal sealed class GpuRootSignature12 : IDisposable
{
    /// <summary>
    ///     SRV slots <c>t0..t(N-1)</c> reserved in the legacy table at slot
    ///     <see cref="Slots.SrvTable" /> (space 0). Water still uses this path for its per-frame
    ///     structured-buffer SRV. 4a's bindless texture array lives in
    ///     <see cref="Slots.BindlessSrvTable" /> at space 1 — orthogonal to this range, so the two
    ///     coexist during the transition.
    /// </summary>
    public const uint SrvTableSize = 8;

    /// <summary>
    ///     DWORDs in the <see cref="Slots.TerrainCellGridConstants" /> block: <c>origin.x</c>,
    ///     <c>origin.y</c>, <c>spacing</c>, <c>gridSize</c>, <c>squareQuads</c> (Morrowind's square-by-square
    ///     mesh, 0 elsewhere). Root constants cost one DWORD each of
    ///     the 64-DWORD root-signature budget, of which this signature now uses 26.
    /// </summary>
    public const int TerrainCellGridConstantCount = 5;

    private readonly ID3D12Device _device;
    private readonly ShaderPipelineResources _resources;

    /// <summary>Retains the initialized shared signature owner and its borrowed device.</summary>
    /// <param name="device">Device whose lifetime encloses this signature and every dependent family.</param>
    /// <param name="resources">Initialized root-only owner transferred from the factory.</param>
    private GpuRootSignature12(ID3D12Device device, ShaderPipelineResources resources)
    {
        _device = device;
        _resources = resources;
    }

    /// <summary>
    ///     The underlying D3D12 root signature. Bind via
    ///     <c>commandList.SetGraphicsRootSignature(rs.RootSignature)</c> at frame start.
    /// </summary>
    public ID3D12RootSignature RootSignature => _resources.RootSignature;

    /// <summary>Releases the caller-retired root after dependent pipeline families have released their ownership.</summary>
    /// <exception cref="InvalidOperationException">Called outside the creating thread.</exception>
    /// <exception cref="AggregateException">Dependents remain or release failed; retain this owner and retry.</exception>
    public void Dispose()
    {
        _resources.Dispose();
    }

    /// <summary>Creates an independent pipeline owner that retains this exact world root until its pipelines are released.</summary>
    /// <param name="capacity">Explicit maximum graphics and compute pipeline count for the dependent family.</param>
    /// <returns>The caller-owned family, ready for native creation on the current rendering thread.</returns>
    /// <remarks>Retain the returned owner before creating pipelines; dispose it after GPU retirement and before this root.</remarks>
    internal ShaderPipelineResources CreatePipelineResources(int capacity)
    {
        var family = new ShaderPipelineResources(_device, capacity);
        family.InitializeSharedRoot(_resources);
        return family;
    }

    /// <summary>Creates an empty keyed cache whose future entries independently retain this world root.</summary>
    /// <typeparam name="TKey">Application-owned shader permutation identity.</typeparam>
    /// <returns>A caller-owned cache with no native allocations until the first miss.</returns>
    /// <remarks>The caller retains the cache before creation and retires all GPU users before clearing or disposal.</remarks>
    internal ShaderPipelineCache<TKey> CreatePipelineCache<TKey>() where TKey : notnull =>
        new(_device, _resources);

    /// <summary>
    ///     Binds all three bindless alias tables (space1 Texture2D, space2 TextureCube, space3
    ///     Texture2DMS scene depth) to <paramref name="heapStart" /> on the GRAPHICS root. The
    ///     aliases live in separate root parameters (one unbounded range per table — see
    ///     <see cref="Slots.BindlessCubeSrvTable" />), so every pass that previously bound
    ///     <see cref="Slots.BindlessSrvTable" /> alone must bind the trio together.
    /// </summary>
    public static void SetGraphicsBindlessTables(
        ID3D12GraphicsCommandList cmd, GpuDescriptorHandle heapStart)
    {
        cmd.SetGraphicsRootDescriptorTable(Slots.BindlessSrvTable, heapStart);
        cmd.SetGraphicsRootDescriptorTable(Slots.BindlessCubeSrvTable, heapStart);
        cmd.SetGraphicsRootDescriptorTable(Slots.BindlessDepthMsaaSrvTable, heapStart);
    }

    /// <summary>Creates the established world binding layout through Shared's checked native signature owner.</summary>
    /// <param name="gpu">Borrowed rendering device retained through signature and dependent-family disposal.</param>
    /// <returns>An owning adapter for the same registers, spaces, flags and static samplers.</returns>
    public static GpuRootSignature12 Create(GpuDevice12 gpu)
    {
        // Slot 0: root CBV b0 (per-frame). Visible to VS + PS — both stages read viewProj.
        var perFrame = new RootParameter1(
            RootParameterType.ConstantBufferView,
            new RootDescriptor1(0, 0),
            ShaderVisibility.All);

        // Slot 1: root CBV b1 (per-draw). Visible to VS + PS — PS reads alpha-test flags.
        var perDraw = new RootParameter1(
            RootParameterType.ConstantBufferView,
            new RootDescriptor1(1, 0),
            ShaderVisibility.All);

        // Slot 2: root CBV b2 (per-mode / debug toggle). Used by TerrainRenderer for the
        // VCLR-only mode flag; CellGrid + Reference + Water leave it unbound (legal).
        var perMode = new RootParameter1(
            RootParameterType.ConstantBufferView,
            new RootDescriptor1(2, 0),
            ShaderVisibility.All);

        // Slot 3: legacy SRV table t0..t(SrvTableSize-1) in space 0. Water still uses the
        // CopyDescriptorsSimple path here. DescriptorsVolatile so per-frame
        // CopyDescriptorsSimple writes are visible to the GPU mid-frame.
        var srvRange = new DescriptorRange1
        {
            RangeType = DescriptorRangeType.ShaderResourceView,
            NumDescriptors = SrvTableSize,
            BaseShaderRegister = 0,
            RegisterSpace = 0,
            Flags = DescriptorRangeFlags.DescriptorsVolatile,
            OffsetInDescriptorsFromTableStart = 0
        };
        var srvTable = new RootParameter1(
            new RootDescriptorTable1(srvRange),
            ShaderVisibility.All);

        // Slot 4: UNBOUNDED bindless SRV table t0.. in space 1. Bound ONCE per frame to
        // the persistent region of the shared shader-visible heap (heap slot 0). Shaders
        // declare `Texture2D textures[] : register(t0, space1)` and sample via
        // `textures[NonUniformResourceIndex(idx)]` keyed on the per-instance/per-cell
        // TexIndices. Space 1 keeps the array orthogonal to slot 3's space-0 bindings.
        var bindlessTextures = new DescriptorRange1
        {
            RangeType = DescriptorRangeType.ShaderResourceView,
            NumDescriptors = uint.MaxValue,
            BaseShaderRegister = 0,
            RegisterSpace = 1,
            Flags = DescriptorRangeFlags.DescriptorsVolatile,
            OffsetInDescriptorsFromTableStart = 0
        };
        // Second unbounded range ALIASING the same heap slots as space 1, declared in HLSL as
        // `TextureCube cubemaps[] : register(t0, space2)`. A descriptor heap is typeless — the SRV
        // written into a slot decides the view dimension, so a slot holding a TextureCube SRV
        // (environment maps) is indexed through this alias with the SAME bindless index while every
        // other slot keeps sampling through the 2D array. Overlapping ranges are legal under
        // DescriptorsVolatile; shaders must only index a slot through the matching declaration.
        var bindlessCubemaps = new DescriptorRange1
        {
            RangeType = DescriptorRangeType.ShaderResourceView,
            NumDescriptors = uint.MaxValue,
            BaseShaderRegister = 0,
            RegisterSpace = 2,
            Flags = DescriptorRangeFlags.DescriptorsVolatile,
            OffsetInDescriptorsFromTableStart = 0
        };
        // Third alias over the same bindless slots for multisampled scene depth. A depth slot is
        // addressed through `Texture2DMS<float> depthTexturesMsaa[] : register(t0, space3)` only
        // when its per-draw binding says sampleCount > 1; ordinary 2D and cube descriptors never
        // index this declaration.
        var bindlessDepthMsaa = new DescriptorRange1
        {
            RangeType = DescriptorRangeType.ShaderResourceView,
            NumDescriptors = uint.MaxValue,
            BaseShaderRegister = 0,
            RegisterSpace = 3,
            Flags = DescriptorRangeFlags.DescriptorsVolatile,
            OffsetInDescriptorsFromTableStart = 0
        };
        // One unbounded range per descriptor table. The three aliases used to share ONE table
        // (ranges space1+space2+space3, all at table offset 0); reflection and layout were legal
        // (explicit offsets), but in practice the LATER unbounded aliases misresolved — the water
        // shader's space3 Texture2DMS loads returned unrelated low heap slots (live depth/snapshot
        // descriptors) instead of the indexed slot, nondeterministically, while space1 always
        // worked. Splitting each alias into its own root parameter (all bound to the same heap
        // start) is the robust, driver-proof shape. See Slots.BindlessCubeSrvTable.
        var bindlessTable = new RootParameter1(
            new RootDescriptorTable1(bindlessTextures),
            ShaderVisibility.All);
        var bindlessCubeTable = new RootParameter1(
            new RootDescriptorTable1(bindlessCubemaps),
            ShaderVisibility.All);
        var bindlessDepthMsaaTable = new RootParameter1(
            new RootDescriptorTable1(bindlessDepthMsaa),
            ShaderVisibility.All);

        // Slot 5: reference instance structured buffer root SRV. It lives at t8, space 0 so
        // it does not overlap slot 3's legacy t0..t7 table while terrain/water transition.
        var referenceInstanceSrv = new RootParameter1(
            RootParameterType.ShaderResourceView,
            new RootDescriptor1(8, 0),
            ShaderVisibility.Vertex);

        // Slot 6: root CBV b3 (scene atmosphere — sun dir + sky/ambient/fog colors). Uploaded once
        // per frame by the host and bound for the whole scene; the lighting/sky/water shaders read it.
        // Additive: shaders that don't declare the b3 cbuffer are unaffected, and binding a CBV no
        // shader reads is legal — so it is a no-op for shaders that do not read the atmosphere buffer.
        var atmosphere = new RootParameter1(
            RootParameterType.ConstantBufferView,
            new RootDescriptor1(3, 0),
            ShaderVisibility.All);

        // Slot 7: global per-frame local-light structured buffer at t9, space 0. Pixel-only: terrain
        // and reference fragment shaders loop it; vertex/depth-only PSOs are unaffected. The host
        // always binds at least one zeroed dummy element and carries the active count in b3.
        var pointLights = new RootParameter1(
            RootParameterType.ShaderResourceView,
            new RootDescriptor1(9, 0),
            ShaderVisibility.Pixel);

        // Slot 12: one uint2 header plus a uint2 64-light mask per 16x16 screen tile at t10.
        // Appended so every established slot keeps its ABI. Pixel-only: only the two forward-lit
        // terrain/reference shaders read it; all other PSOs legally ignore the bound root SRV.
        var pointLightTiles = new RootParameter1(
            RootParameterType.ShaderResourceView,
            new RootDescriptor1(10, 0),
            ShaderVisibility.Pixel);

        // Slot 13: the Starfield layer-stack records at t11, space 0 (SF-LAYERS Part B; 448 bytes each). Appended so
        // every established slot keeps its ABI. Pixel-only: only the Starfield diffuse-lit reference family reads it,
        // through starfield_layer_stack_draw.hlsli. The frame binds a ring allocation whose record 0 is a zero record
        // every frame, whether or not a stack is drawn (the frame's constant buffer, which no draw reads, when the
        // ring cannot hold it); every other PSO legally ignores the bound root SRV.
        var starfieldLayerStacks = new RootParameter1(
            RootParameterType.ShaderResourceView,
            new RootDescriptor1(11, 0),
            ShaderVisibility.Pixel);

        // Slot 8: one transient UAV descriptor for classic and modern water compute prepasses.
        // The compute and graphics root bindings are independent even when they share this root
        // signature, so dispatching the prepass does not invalidate the scene's graphics b3 binding.
        var waterNoiseUavRange = new DescriptorRange1
        {
            RangeType = DescriptorRangeType.UnorderedAccessView,
            NumDescriptors = 1,
            BaseShaderRegister = 0,
            RegisterSpace = 0,
            Flags = DescriptorRangeFlags.DescriptorsVolatile,
            OffsetInDescriptorsFromTableStart = 0
        };
        var waterNoiseUav = new RootParameter1(
            new RootDescriptorTable1(waterNoiseUavRange),
            ShaderVisibility.All);

        // Slot 11: five 32-bit root constants at b4 — the terrain cell's grid (origin.xy, spacing,
        // gridSize, squareQuads). ROOT CONSTANTS, not a ring CBV, because the shadow and depth-only terrain passes
        // deliberately bind no per-cell constant buffer: giving them one would put a ring allocation
        // back on every cell of every cascade, which is the streaming pressure that path was written
        // to avoid. Five DWORDs written straight into the command list cost nothing by comparison.
        // Vertex-only: no pixel shader reads the grid.
        var terrainCellGrid = new RootParameter1(
            new RootConstants(4, 0, TerrainCellGridConstantCount),
            ShaderVisibility.Vertex);

        var staticSamplers = new[]
        {
            new StaticSamplerDescription(
                0,
                Filter.Anisotropic,
                TextureAddressMode.Wrap,
                TextureAddressMode.Wrap,
                TextureAddressMode.Wrap,
                0f,
                16,
                ComparisonFunction.Never,
                StaticBorderColor.OpaqueBlack),
            new StaticSamplerDescription(
                1,
                Filter.Anisotropic,
                TextureAddressMode.Wrap,
                TextureAddressMode.Wrap,
                TextureAddressMode.Wrap,
                0f,
                16,
                ComparisonFunction.Never,
                StaticBorderColor.OpaqueBlack,
                0f,
                float.MaxValue,
                ShaderVisibility.Pixel),
            // s2: linear CLAMP — the FO4/FO76 grayscale-to-palette lookup. Palette rows are selected
            // by v = GradientMapV × vertexColor.R, and GradientMapV is commonly exactly 1.0 (bottom
            // row): the wrap samplers above would wrap v=1.0 back to row 0, which in shipped palettes
            // is a rainbow hue strip (ShippingCrates01Grad_d.dds) — the engine clamps
            // (fo76utils getPixelBC).
            new StaticSamplerDescription(
                2,
                Filter.MinMagMipLinear,
                TextureAddressMode.Clamp,
                TextureAddressMode.Clamp,
                TextureAddressMode.Clamp,
                0f,
                1,
                ComparisonFunction.Never,
                StaticBorderColor.OpaqueBlack,
                0f,
                float.MaxValue,
                ShaderVisibility.Pixel),
            // s3: point CLAMP — the sun-shadow-map depth taps. PCF compares each texel's stored
            // depth individually, so the taps must be unfiltered (a linear fetch would average
            // depth across a silhouette edge before the compare and smear occluders); clamp keeps
            // out-of-footprint taps from wrapping to the far side of the map.
            new StaticSamplerDescription(
                3,
                Filter.MinMagMipPoint,
                TextureAddressMode.Clamp,
                TextureAddressMode.Clamp,
                TextureAddressMode.Clamp,
                0f,
                1,
                ComparisonFunction.Never,
                StaticBorderColor.OpaqueBlack,
                0f,
                float.MaxValue,
                ShaderVisibility.Pixel),
            // s7: opt-in comparison-linear PCF sampler. Kept separate from legacy s3 so the
            // default GatherRed path is unchanged. SampleCmp's comparison value is the source;
            // reversed-Z visibility is therefore strict GREATER (reference > stored), matching
            // `1 - step(reference, stored)` including its shadowed equality case.
            new StaticSamplerDescription(
                7,
                Filter.ComparisonMinMagLinearMipPoint,
                TextureAddressMode.Clamp,
                TextureAddressMode.Clamp,
                TextureAddressMode.Clamp,
                0f,
                1,
                ComparisonFunction.Greater,
                StaticBorderColor.OpaqueBlack,
                0f,
                0f,
                ShaderVisibility.Pixel),
            // s9: Morrowind's NiTextureEffect sphere pass (TRILERP, WRAP/WRAP).
            new StaticSamplerDescription(
                9, Filter.MinMagMipLinear,
                TextureAddressMode.Wrap, TextureAddressMode.Wrap, TextureAddressMode.Wrap,
                0f, 1, ComparisonFunction.Never, StaticBorderColor.OpaqueBlack, 0f, float.MaxValue,
                ShaderVisibility.Pixel),
            // s8: Oblivion WATER007 NormalMap / DetailMap sampler. The retail D3D9 water-stage
            // constructor selects NiTexturingProperty FILTER_BILERP for all five water samplers;
            // FUN_00771640(1) resolves to MIN=LINEAR, MAG=LINEAR, MIP=NONE, while the normal and
            // detail stages resolve to WRAP/WRAP. Keeping this separate from s0 is important at a
            // grazing camera: 16x anisotropic sampling averages away the fine WATERHMAP wavelets.
            new StaticSamplerDescription(
                8,
                Filter.MinMagLinearMipPoint,
                TextureAddressMode.Wrap,
                TextureAddressMode.Wrap,
                TextureAddressMode.Wrap,
                0f,
                1,
                ComparisonFunction.Never,
                StaticBorderColor.OpaqueBlack,
                0f,
                0f,
                ShaderVisibility.Pixel),
            // s4-s6: material-addressing permutations selected from BGSM/BGEM TileU/TileV.
            // They otherwise match the anisotropic wrap sampler so changing an address bit cannot
            // silently change filtering quality.
            new StaticSamplerDescription(
                4,
                Filter.Anisotropic,
                TextureAddressMode.Clamp,
                TextureAddressMode.Wrap,
                TextureAddressMode.Wrap,
                0f,
                16,
                ComparisonFunction.Never,
                StaticBorderColor.OpaqueBlack,
                0f,
                float.MaxValue,
                ShaderVisibility.Pixel),
            new StaticSamplerDescription(
                5,
                Filter.Anisotropic,
                TextureAddressMode.Wrap,
                TextureAddressMode.Clamp,
                TextureAddressMode.Wrap,
                0f,
                16,
                ComparisonFunction.Never,
                StaticBorderColor.OpaqueBlack,
                0f,
                float.MaxValue,
                ShaderVisibility.Pixel),
            new StaticSamplerDescription(
                6,
                Filter.Anisotropic,
                TextureAddressMode.Clamp,
                TextureAddressMode.Clamp,
                TextureAddressMode.Wrap,
                0f,
                16,
                ComparisonFunction.Never,
                StaticBorderColor.OpaqueBlack,
                0f,
                float.MaxValue,
                ShaderVisibility.Pixel)
        };

        // Shared checks serialization and retains the root independently of its pipeline families.
        // Do NOT set CbvSrvUavHeapDirectlyIndexed here. That flag exists solely to enable the
        // Shader Model 6.6 dynamic-resources syntax (`ResourceDescriptorHeap[]` /
        // `SamplerDescriptorHeap[]`), which nothing in this renderer uses — every shader is
        // vs_5_1/ps_5_1/cs_5_1 built with FXC, which cannot even express it. The unbounded
        // arrays below (`Texture2D textures[] : register(t0, space1)` sampled through
        // NonUniformResourceIndex) are ordinary unbounded descriptor RANGES: they need only
        // Resource Binding Tier 2, guaranteed at feature level 12_0, plus the
        // D3DCOMPILE_ENABLE_UNBOUNDED_DESCRIPTOR_TABLES flag GpuShaderCompiler12 already
        // applies to every shader.
        //
        // Setting it made CreateRootSignature fail with E_INVALIDARG on EVERY Windows 10 build
        // (their in-box D3D12 runtime caps at SM 6.5 and we ship no Agility SDK), and on
        // Windows 11 with pre-2021 drivers — at any feature level, on any GPU. The device,
        // queue and fence all created fine first, so the failure surfaced as a blank 3D view.
        var desc = new RootSignatureDescription1(
            RootSignatureFlags.AllowInputAssemblerInputLayout,
            new[]
            {
                perFrame, perDraw, perMode, srvTable, bindlessTable, referenceInstanceSrv,
                atmosphere, pointLights, waterNoiseUav, bindlessCubeTable, bindlessDepthMsaaTable,
                terrainCellGrid, pointLightTiles, starfieldLayerStacks
            },
            staticSamplers);
        var resources = new ShaderPipelineResources(gpu.Device, 0);
        try
        {
            resources.Initialize(new VersionedRootSignatureDescription(desc));
            return new GpuRootSignature12(gpu.Device, resources);
        }
        catch
        {
            resources.Dispose();
            throw;
        }
    }

    /// <summary>Root-parameter slot indices, in the order they are declared in the root signature.</summary>
    public static class Slots
    {
        public const int PerFrameCbv = 0;
        public const int PerDrawCbv = 1;
        public const int PerModeCbv = 2;
        public const int SrvTable = 3;
        public const int BindlessSrvTable = 4;
        public const int ReferenceInstanceSrv = 5;

        /// <summary>
        ///     Root CBV at <c>b3</c> — the shared scene atmosphere (sun direction + sky / ambient
        ///     / fog colors), uploaded once per frame and read by the lighting / sky / water shaders.
        /// </summary>
        public const int AtmosphereCbv = 6;

        /// <summary>Root SRV at <c>t9, space0</c> — per-frame placed point lights.</summary>
        public const int PointLightsSrv = 7;

        /// <summary>
        ///     One-UAV descriptor table used by water compute prepasses. Existing graphics
        ///     root slots retain their original indices.
        /// </summary>
        public const int WaterNoiseUavTable = 8;

        /// <summary>
        ///     Unbounded <c>TextureCube cubemaps[] : register(t0, space2)</c> alias over the same
        ///     bindless heap. Split into its own root parameter (appended, so existing slots keep
        ///     their indices): stacking three OVERLAPPING unbounded ranges inside ONE descriptor
        ///     table put the later aliases into undefined-behavior territory in practice — the
        ///     water shader's space3 MSAA depth loads resolved to unrelated low heap slots (the
        ///     live view's depth/snapshot descriptors) instead of the indexed slot, nondeterministically,
        ///     while the FIRST range (space1) always worked. Reflection and root-signature layout
        ///     both looked correct; one-unbounded-range-per-table is the robust shape. Bind alongside
        ///     <see cref="BindlessSrvTable" /> at the heap start.
        /// </summary>
        public const int BindlessCubeSrvTable = 9;

        /// <summary>
        ///     Unbounded <c>Texture2DMS&lt;float&gt; ... : register(t0, space3)</c> multisampled
        ///     scene-depth alias — own root parameter for the same reason as
        ///     <see cref="BindlessCubeSrvTable" />. Bind alongside <see cref="BindlessSrvTable" />.
        /// </summary>
        public const int BindlessDepthMsaaSrvTable = 10;

        /// <summary>
        ///     Five 32-bit root constants at <c>b4</c> (VS only) — the terrain cell's
        ///     <c>origin.x, origin.y, spacing, gridSize, squareQuads</c>, from which the vertex shader rebuilds
        ///     each vertex's world X and Y using <c>SV_VertexID</c>. Set per cell with
        ///     <c>SetGraphicsRoot32BitConstants</c>; see
        ///     <see cref="TerrainCellGridConstantCount" /> and the parameter's construction comment
        ///     for why these are root constants rather than a per-cell CBV.
        /// </summary>
        public const int TerrainCellGridConstants = 11;

        /// <summary>
        ///     Root SRV at <c>t10, space0</c> — header + exact conservative 64-bit placed-light
        ///     masks for 16x16 screen tiles. Appended so all prior slot numbers stay stable.
        /// </summary>
        public const int PointLightTilesSrv = 12;

        /// <summary>
        ///     Root SRV at <c>t11, space0</c>: the Starfield layer-stack records (SF-LAYERS Part B), 448 bytes each;
        ///     record 0 is a zero record, the slot is bound every frame (to the frame constants when the ring cannot
        ///     hold the zero record, every index 0 then) and index i reads record i. Appended so all prior slot
        ///     numbers stay stable.
        /// </summary>
        public const int StarfieldLayerStacksSrv = 13;
    }
}
