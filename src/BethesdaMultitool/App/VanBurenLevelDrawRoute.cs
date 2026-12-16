using BethesdaMultitool.Core.Worlds.VanBuren;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.WinUI.Direct3D12;
using Slfx77.Multitool.WinUI.Direct3D12.Scenes;
using Slfx77.Multitool.WinUI.Direct3D12.Shaders;
using Vortice.Direct3D;
using Vortice.DXGI;

namespace BethesdaMultitool;

/// <summary>
///     Draws a Van Buren level's surfaces as <c>F3.exe</c> does: texture x light map x vertex color in the pictures'
///     stored bytes (<see cref="VanBurenLevelPipelines" />). It takes every primitive whose material carries a
///     <see cref="VanBurenLevelShading" />. The edges of see-through surfaces are blended in linear light, as the whole
///     view is, where the game blends stored bytes.
/// </summary>
internal sealed class VanBurenLevelDrawRoute : IDirect3D12NativeSceneDrawRoute
{
    /// <summary>The formats of the host's two depth declarations, <see cref="NativeSceneDepthFormat" />.</summary>
    private static readonly Format[] DepthFormats = [Format.D32_Float, Format.D24_UNorm_S8_UInt];

    private readonly VanBurenLevelShading?[] _shadings;
    private bool _initialized;
    private ShaderPipelineResources? _pipelines;
    private uint _sampleCount;

    private VanBurenLevelDrawRoute(ModelDocument document, VanBurenLevelShading?[] shadings)
    {
        Document = document;
        _shadings = shadings;
        var primitives = new List<NativeScenePrimitiveDrawRoute>();
        for (var mesh = 0; mesh < document.Meshes.Count; mesh++)
        {
            for (var index = 0; index < document.Meshes[mesh].Primitives.Count; index++)
            {
                if (document.Meshes[mesh].Primitives[index].MaterialIndex is { } material &&
                    shadings[material] is not null)
                {
                    primitives.Add(new NativeScenePrimitiveDrawRoute(mesh, index, []));
                }
            }
        }

        Primitives = primitives.AsReadOnly();
    }

    /// <inheritdoc />
    public ModelDocument Document { get; }

    /// <inheritdoc />
    public IReadOnlyList<NativeScenePrimitiveDrawRoute> Primitives { get; }

    /// <summary>The route of a document that holds Van Buren surfaces.</summary>
    /// <param name="document">The composed document the view prepares.</param>
    /// <returns>The route, or null for any other document.</returns>
    public static VanBurenLevelDrawRoute? For(ModelDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var shadings = document.Materials.Select(static material =>
            VanBurenLevelShading.TryRead(material, out var shading) ? shading : (VanBurenLevelShading?)null).ToArray();
        return Array.Exists(shadings, static shading => shading is not null)
            ? new VanBurenLevelDrawRoute(document, shadings)
            : null;
    }

    /// <inheritdoc />
    public void Initialize(in Direct3D12PreparationContext context, uint sampleCount)
    {
        if (_initialized)
        {
            throw new InvalidOperationException("The Van Buren draw route initializes once.");
        }

        ArgumentOutOfRangeException.ThrowIfZero(sampleCount);
        _initialized = true;
        _sampleCount = sampleCount;
        _pipelines = new ShaderPipelineResources(context.Device, DepthFormats.Length * VanBurenLevelPipelines.Variants,
            context.PipelineLibrary);
        VanBurenLevelPipelines.Create(_pipelines,
            VanBurenLevelPipelines.Input(NativeSceneVertexLayout.PositionOffset, NativeSceneVertexLayout.ColorOffset,
                NativeSceneVertexLayout.BaseColorTexCoordOffset, NativeSceneVertexLayout.OcclusionTexCoordOffset),
            DepthFormats, sampleCount);
    }

    /// <inheritdoc />
    public void RecordColor(in NativeSceneDrawContext context)
    {
        if (context.ColorDomain != NativeSceneColorDomain.LinearLightSrgb)
        {
            throw new NotSupportedException("The Van Buren draw route draws in the default color domain only.");
        }

        Record(in context, context.Pass switch
        {
            NativeSceneDrawPass.Color => VanBurenLevelPass.Whole,
            NativeSceneDrawPass.OpaqueOnly => VanBurenLevelPass.OpaquePart,
            NativeSceneDrawPass.SoftOnly => VanBurenLevelPass.SoftPart,
            _ => throw new ArgumentException("The inspection pass has its own entry.", nameof(context))
        });
    }

    /// <inheritdoc />
    public void RecordInspection(in NativeSceneDrawContext context)
    {
        if (context.Pass != NativeSceneDrawPass.Inspection)
        {
            throw new ArgumentException("The inspection entry needs the inspection pass.", nameof(context));
        }

        Record(in context, VanBurenLevelPass.Inspection);
    }

    /// <summary>Releases the pipelines after the host has retired its draws.</summary>
    public void Dispose()
    {
        _pipelines?.Dispose();
        _pipelines = null;
    }

    private void Record(in NativeSceneDrawContext context, VanBurenLevelPass pass)
    {
        if (_pipelines is null)
        {
            throw new InvalidOperationException("The Van Buren draw route is not initialized.");
        }

        if (!ReferenceEquals(context.Pose.Document, Document))
        {
            throw new ArgumentException("The callback does not describe this route's document.", nameof(context));
        }

        if (context.SampleCount != (pass == VanBurenLevelPass.Inspection ? 1u : _sampleCount))
        {
            throw new ArgumentException("The host's sample count is not the pipelines'.", nameof(context));
        }

        var depth = Array.IndexOf(DepthFormats, context.DepthFormat);
        if (depth < 0)
        {
            throw new NotSupportedException($"The Van Buren draw route has no {context.DepthFormat} pipelines.");
        }

        var primitive = context.Primitive;
        var index = primitive.MaterialIndex!.Value;
        var material = Document.Materials[index];
        var variant = VanBurenLevelPipelines.Variant(pass, material.AlphaMode == SceneAlphaMode.Blend,
            context.WindingClockwise, material.DoubleSided, context.Wireframe);
        var words = VanBurenLevelPipelines.Constants(context.ViewProjection, material, _shadings[index]!.Value, pass,
            (int)context.InspectionFaces, checked((uint)context.InstanceIndex + 1));
        var commands = context.Commands;
        commands.SetGraphicsRootSignature(_pipelines.RootSignature);
        commands.SetPipelineState(_pipelines.GetPipeline(depth * VanBurenLevelPipelines.Variants + variant));
        for (var word = 0; word < words.Length; word++)
        {
            commands.SetGraphicsRoot32BitConstant(VanBurenLevelPipelines.ConstantsRoot, words[word], (uint)word);
        }

        context.BindTextureAndSampler(VanBurenLevelPipelines.TextureRoot, VanBurenLevelPipelines.TextureSamplerRoot,
            material.Texture, linear: true);
        context.BindTextureAndSampler(VanBurenLevelPipelines.LightMapRoot, VanBurenLevelPipelines.LightMapSamplerRoot,
            material.OcclusionTexture, linear: true);
        commands.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        context.BindGeometry();
        commands.DrawIndexedInstanced(checked((uint)primitive.Indices.Count), 1, 0, 0, 0);
    }
}
