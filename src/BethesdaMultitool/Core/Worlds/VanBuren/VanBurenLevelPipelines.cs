using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.WinUI.Direct3D12.Shaders;
using Vortice.Direct3D12;
using Vortice.DXGI;

namespace BethesdaMultitool.Core.Worlds.VanBuren;

/// <summary>What one draw of a Van Buren surface is for.</summary>
internal enum VanBurenLevelPass
{
    /// <summary>The whole surface in one draw.</summary>
    Whole,

    /// <summary>The opaque pixels of a blended surface.</summary>
    OpaquePart,

    /// <summary>The see-through pixels of a blended surface, over everything opaque.</summary>
    SoftPart,

    /// <summary>Which draw and triangle each pixel shows.</summary>
    Inspection
}

/// <summary>
///     The Direct3D 12 pipelines of the Van Buren surfaces and the constants of a draw: what the 3D view's draw route
///     records with. The route itself needs the Windows build; everything here can be tested without a window.
/// </summary>
/// <remarks>
///     The root signature has 20 constants (the view and projection, then <see cref="Constants" />), one table each for
///     the texture and the light map, and one for each sampler. A pipeline belongs to a depth format and a variant: its
///     output (solid, blended or inspection), the winding, the sides that are drawn and whether only lines are.
/// </remarks>
internal static class VanBurenLevelPipelines
{
    /// <summary>The vertex shader's file.</summary>
    public const string VertexShader = "level_vanburen.vert.hlsl";

    /// <summary>The pixel shader's file.</summary>
    public const string PixelShader = "level_vanburen.frag.hlsl";

    /// <summary>The pixel shader's entry that names draws and triangles.</summary>
    public const string InspectionEntry = "mainInspection";

    /// <summary>The root parameter of the constants.</summary>
    public const uint ConstantsRoot = 0;

    /// <summary>The root parameter of the texture.</summary>
    public const uint TextureRoot = 1;

    /// <summary>The root parameter of the texture's sampler.</summary>
    public const uint TextureSamplerRoot = 2;

    /// <summary>The root parameter of the light map.</summary>
    public const uint LightMapRoot = 3;

    /// <summary>The root parameter of the light map's sampler.</summary>
    public const uint LightMapSamplerRoot = 4;

    /// <summary>How many 32-bit constants a draw has.</summary>
    public const int ConstantCount = 20;

    /// <summary>The pipelines of one depth format.</summary>
    public const int Variants = 24;

    private const uint TextureAlpha = 1;
    private const uint AlphaTest = 2;
    private const uint Blended = 4;
    private const uint OpaquePart = 8;
    private const uint SoftPart = 16;
    private const uint FrontOnly = 32;

    /// <summary>The root signature.</summary>
    /// <returns>Its description.</returns>
    public static RootSignatureDescription1 RootSignature()
    {
        return new RootSignatureDescription1(RootSignatureFlags.AllowInputAssemblerInputLayout,
        [
            new RootParameter1(new RootConstants(0, 0, ConstantCount), ShaderVisibility.All),
            Table(DescriptorRangeType.ShaderResourceView, 0),
            Table(DescriptorRangeType.Sampler, 0),
            Table(DescriptorRangeType.ShaderResourceView, 1),
            Table(DescriptorRangeType.Sampler, 1)
        ], []);
    }

    /// <summary>The vertex stream of slot 0, whose offsets belong to the scene renderer.</summary>
    /// <param name="position">The offset of the position.</param>
    /// <param name="color">The offset of the color, linear light and alpha.</param>
    /// <param name="texture">The offset of the texture's coordinate.</param>
    /// <param name="light">The offset of the light map's coordinate.</param>
    /// <returns>The elements.</returns>
    public static InputElementDescription[] Input(int position, int color, int texture, int light)
    {
        return
        [
            new InputElementDescription("POSITION", 0, Format.R32G32B32_Float, (uint)position, 0),
            new InputElementDescription("COLOR", 0, Format.R32G32B32A32_Float, (uint)color, 0),
            new InputElementDescription("TEXCOORD", 0, Format.R32G32_Float, (uint)texture, 0),
            new InputElementDescription("TEXCOORD", 1, Format.R32G32_Float, (uint)light, 0)
        ];
    }

    /// <summary>Creates every pipeline.</summary>
    /// <param name="pipelines">Their owner, with room for <see cref="Variants" /> for each depth format.</param>
    /// <param name="input">The vertex stream.</param>
    /// <param name="depthFormats">The depth formats.</param>
    /// <param name="samples">The samples of a pixel in the color passes.</param>
    public static void Create(ShaderPipelineResources pipelines, InputElementDescription[] input,
        IReadOnlyList<Format> depthFormats, uint samples)
    {
        ArgumentNullException.ThrowIfNull(pipelines);
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(depthFormats);
        var vertex = GpuShaderCompiler12.Compile(VertexShader, "main", "vs_5_1");
        var color = GpuShaderCompiler12.Compile(PixelShader, "main", "ps_5_1");
        var inspection = GpuShaderCompiler12.Compile(PixelShader, InspectionEntry, "ps_5_1");
        pipelines.Initialize(new VersionedRootSignatureDescription(RootSignature()));
        for (var depth = 0; depth < depthFormats.Count; depth++)
        {
            for (var variant = 0; variant < Variants; variant++)
            {
                var description = Describe(variant, samples, depthFormats[depth]);
                description.RootSignature = pipelines.RootSignature;
                description.VertexShader = vertex;
                description.PixelShader = IsInspection(variant) ? inspection : color;
                description.InputLayout = new InputLayoutDescription(input);
                pipelines.CreateGraphics(depth * Variants + variant, description);
            }
        }
    }

    /// <summary>The pipeline a draw uses, within its depth format's.</summary>
    /// <param name="pass">What the draw is for.</param>
    /// <param name="blended">Whether the surface is blended.</param>
    /// <param name="clockwise">Whether a front face is clockwise on the screen.</param>
    /// <param name="twoSided">Whether both faces are drawn.</param>
    /// <param name="wireframe">Whether only lines are drawn.</param>
    /// <returns>The variant.</returns>
    public static int Variant(VanBurenLevelPass pass, bool blended, bool clockwise, bool twoSided, bool wireframe)
    {
        var output = pass switch
        {
            VanBurenLevelPass.Inspection => 16,
            VanBurenLevelPass.OpaquePart => 0,
            _ => blended ? 8 : 0
        };
        return output + (clockwise ? 4 : 0) + (twoSided ? 2 : 0) + (wireframe ? 1 : 0);
    }

    /// <summary>The fixed state of a variant, without its shaders, root signature and vertex stream.</summary>
    /// <param name="variant">The variant.</param>
    /// <param name="samples">The samples of a pixel in the color passes; inspection has one.</param>
    /// <param name="depthFormat">The depth format.</param>
    /// <returns>The description.</returns>
    public static GraphicsPipelineStateDescription Describe(int variant, uint samples, Format depthFormat)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(variant);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(variant, Variants);
        var inspection = IsInspection(variant);
        var blends = !inspection && (variant & 8) != 0;
        var wireframe = (variant & 1) != 0;
        var count = inspection ? 1 : samples;
        var blend = new BlendDescription { AlphaToCoverageEnable = false, IndependentBlendEnable = false };
        blend.RenderTarget[0] = new RenderTargetBlendDescription
        {
            BlendEnable = blends,
            SourceBlend = blends ? Blend.SourceAlpha : Blend.One,
            DestinationBlend = blends ? Blend.InverseSourceAlpha : Blend.Zero,
            BlendOperation = BlendOperation.Add,
            SourceBlendAlpha = Blend.One,
            DestinationBlendAlpha = blends ? Blend.InverseSourceAlpha : Blend.Zero,
            BlendOperationAlpha = BlendOperation.Add,
            RenderTargetWriteMask = ColorWriteEnable.All
        };
        return new GraphicsPipelineStateDescription
        {
            BlendState = blend,
            RasterizerState = new RasterizerDescription
            {
                FillMode = wireframe ? FillMode.Wireframe : FillMode.Solid,
                CullMode = wireframe || (variant & 2) != 0 ? CullMode.None : CullMode.Back,
                FrontCounterClockwise = (variant & 4) == 0,
                DepthClipEnable = true,
                MultisampleEnable = count > 1,
                AntialiasedLineEnable = wireframe && count == 1
            },
            DepthStencilState = new DepthStencilDescription
            {
                DepthEnable = true,
                DepthWriteMask = blends ? DepthWriteMask.Zero : DepthWriteMask.All,
                DepthFunc = ComparisonFunction.LessEqual,
                StencilEnable = false
            },
            PrimitiveTopologyType = PrimitiveTopologyType.Triangle,
            RenderTargetFormats = [inspection ? Format.R32G32B32A32_UInt : Format.B8G8R8A8_UNorm_SRgb],
            DepthStencilFormat = depthFormat,
            SampleDescription = new SampleDescription(count, 0),
            SampleMask = uint.MaxValue
        };
    }

    /// <summary>The constants of a draw.</summary>
    /// <param name="viewProjection">The view and projection.</param>
    /// <param name="material">The surface's material.</param>
    /// <param name="shading">What <see cref="VanBurenLevelShading.TryRead" /> read from it.</param>
    /// <param name="pass">What the draw is for.</param>
    /// <param name="faces">The faces an inspection keeps: 0 both, 1 front, 2 back.</param>
    /// <param name="instance">The number an inspection writes for the draw.</param>
    /// <returns>The <see cref="ConstantCount" /> words.</returns>
    public static uint[] Constants(Matrix4x4 viewProjection, SceneMaterial material, VanBurenLevelShading shading,
        VanBurenLevelPass pass, int faces, uint instance)
    {
        ArgumentNullException.ThrowIfNull(material);
        var m = viewProjection;
        var flags = shading.TextureAlpha ? TextureAlpha : 0;
        flags |= material.AlphaMode switch
        {
            SceneAlphaMode.Mask => AlphaTest,
            SceneAlphaMode.Blend => Blended,
            _ => 0
        };
        flags |= pass switch
        {
            VanBurenLevelPass.OpaquePart => OpaquePart,
            VanBurenLevelPass.SoftPart => SoftPart,
            VanBurenLevelPass.Inspection when faces is 1 or 2 => FrontOnly << (faces - 1),
            _ => 0
        };
        return
        [
            Word(m.M11), Word(m.M12), Word(m.M13), Word(m.M14), Word(m.M21), Word(m.M22), Word(m.M23), Word(m.M24),
            Word(m.M31), Word(m.M32), Word(m.M33), Word(m.M34), Word(m.M41), Word(m.M42), Word(m.M43), Word(m.M44),
            Word(shading.Scale), Word(material.AlphaCutoff), flags, instance
        ];
    }

    private static bool IsInspection(int variant)
    {
        return variant >= 16;
    }

    private static uint Word(float value)
    {
        return BitConverter.SingleToUInt32Bits(value);
    }

    private static RootParameter1 Table(DescriptorRangeType type, uint register)
    {
        return new RootParameter1(new RootDescriptorTable1(new DescriptorRange1(type, 1, register)),
            ShaderVisibility.Pixel);
    }
}
