#if WINDOWS_GUI
using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using Vortice.Direct3D12;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12.Viewer;

/// <summary>
///     The light over a ghost: draws its glows over each part of the body, on top of what is already there. It holds the
///     textures of the glows until the scene's last GPU fence completes.
/// </summary>
internal sealed class BethesdaViewerGhostLayer12 : IDisposable
{
    private readonly GpuTextureCache12 _cache;
    private readonly GlowSource[] _glows;
    private readonly BethesdaGhostLook _look;
    private float _feet;
    private float _height;
    private bool _disposed;

    internal BethesdaViewerGhostLayer12(GpuTextureCache12 cache, BethesdaGhostLook look)
    {
        _cache = cache ?? throw new ArgumentNullException(nameof(cache));
        _look = look ?? throw new ArgumentNullException(nameof(look));
        _glows = [.. look.Glows.Select(glow => new GlowSource(glow,
            glow.TexturePath is { } texture ? cache.GetOrUpload(texture) : null,
            glow.ColorFromStrip || glow.OpacityFromStrip ? cache.GetOrUpload(glow.StripPath!) : null))];
    }

    /// <summary>The opacity of the body below the glow.</summary>
    internal float BodyOpacity => _look.Opacity;

    /// <summary>Whether the body lets the light through.</summary>
    internal bool IsSeeThrough => _look.Opacity < 1f;

    /// <summary>Whether some glow looks different from one moment to the next.</summary>
    internal bool Moves => _look.Glows.Any(static glow => glow.Moves);

    /// <summary>Whether some glow adds light, so that a capture has to give it opacity where nothing is behind it.</summary>
    internal bool AddsLight => _look.Glows.Any(static glow =>
        ReferencePipelineRecipe12.AddsLight(glow.SourceBlend, glow.DestinationBlend));

    /// <summary>The first glow that a capture with opacity cannot hold, or null.</summary>
    internal BethesdaBodyGlow? UnsupportedInCapture => _look.Glows.FirstOrDefault(static glow =>
        !ReferencePipelineRecipe12.AddsLight(glow.SourceBlend, glow.DestinationBlend) &&
        (glow.SourceBlend != 6 || glow.DestinationBlend != 7));

    internal bool IsReady => _glows.All(static glow => glow.Texture?.IsReady != false && glow.Strip?.IsReady != false);

    /// <summary>Whether a part belongs to the body: smoke, flames and cards that face the camera do not.</summary>
    internal static bool Covers(CachedSubmesh12 part) =>
        !part.IsEmissive && !part.IsBillboard && part.ParticleCenters is null && part.LiveParticles is null;

    /// <summary>Measures the person, for the glows whose texture goes from the feet to the head.</summary>
    /// <param name="posed">The person in its first pose.</param>
    /// <param name="parts">The parts of the person.</param>
    internal void Measure(BethesdaViewerPosedScene12 posed, IEnumerable<CachedSubmesh12> parts)
    {
        var low = new Vector3(float.PositiveInfinity);
        var high = new Vector3(float.NegativeInfinity);
        foreach (var vertex in parts.Where(Covers).SelectMany(part =>
                     posed.Mesh.Submeshes[part.MaterializationSourceIndex].Vertices))
        {
            low = Vector3.Min(low, vertex.Position);
            high = Vector3.Max(high, vertex.Position);
        }

        if (low.Z <= high.Z)
        {
            // The engine takes the sphere around the model.
            _height = Vector3.Distance(low, high);
            _feet = (low.Z + high.Z - _height) / 2f;
        }
    }

    /// <summary>Draws the glows over a part that is already there.</summary>
    /// <returns>The number of draws.</returns>
    internal unsafe int Draw(
        ID3D12GraphicsCommandList commandList,
        int frameIndex,
        GpuRingBuffer12 ringBuffer,
        ReferencePipelineFactory12 pipelines,
        CachedSubmesh12 part,
        float elapsedSeconds,
        bool capture,
        ref ID3D12PipelineState? currentPipeline)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        // As in the engine, a decal gets no glow of its own.
        if (part.IsDecal || part.EffectiveIndexCount <= 0 || !Covers(part))
        {
            return 0;
        }

        var draws = 0;
        foreach (var (glow, texture, strip) in _glows)
        {
            if (strip is { IsResident: false } || !ringBuffer.TryAllocate(
                    frameIndex, BodyGlowConstants12.ByteSize, out var allocation, GpuRingBuffer12.CbAlignment))
            {
                continue;
            }

            var constants = BodyGlowConstants12.At(glow, elapsedSeconds, _feet, _height);
            constants.FillTexture = texture?.BindlessIndex ?? 0;
            constants.Strip = strip?.BindlessIndex ?? 0;
            constants.NormalMap = part.Normal.BindlessIndex;
            constants.PartTexture = part.Diffuse.BindlessIndex;
            constants.Origin = new Vector4(0f, 0f, part.AlphaTestThreshold, 0f);
            constants.Flags |= PartFlags(part);
            if (texture is { IsResident: false })
            {
                constants.Flags &= ~BodyGlowFlags.HasTexture;
            }

            *(BodyGlowConstants12*)allocation.CpuPtr = constants;
            var pipeline = pipelines.GetBodyGlowPipeline(glow.SourceBlend, glow.DestinationBlend, capture);
            if (!ReferenceEquals(currentPipeline, pipeline))
            {
                commandList.SetPipelineState(pipeline);
                currentPipeline = pipeline;
            }

            commandList.SetGraphicsRootConstantBufferView(GpuRootSignature12.Slots.PerDrawCbv, allocation.GpuAddress);
            commandList.IASetVertexBuffers(0, part.EffectiveVertexBufferView);
            commandList.IASetIndexBuffer(part.EffectiveIndexBufferView);
            commandList.DrawIndexedInstanced((uint)part.EffectiveIndexCount, 1, 0, 0, 0);
            draws++;
        }

        return draws;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        foreach (var entry in _glows.SelectMany(static glow => new[] { glow.Texture, glow.Strip }).OfType<GpuTextureCache12.Entry>())
        {
            _cache.Release(entry);
        }
    }

    private static BodyGlowFlags PartFlags(CachedSubmesh12 part)
    {
        var flags = BodyGlowFlags.None;
        if (part.Normal.IsResident &&
            (part.UsesModelSpaceNormals || part.OriginalSkyrimSkin is { ModelSpaceNormals: true }))
        {
            flags |= BodyGlowFlags.ModelSpaceNormals;
        }

        if (part.AlphaTest)
        {
            flags |= BodyGlowFlags.TestsPartOpacity;
        }

        return part.AlphaBlend ? flags | BodyGlowFlags.TakesPartOpacity : flags;
    }

    private readonly record struct GlowSource(
        BethesdaBodyGlow Glow, GpuTextureCache12.Entry? Texture, GpuTextureCache12.Entry? Strip);
}
#endif
