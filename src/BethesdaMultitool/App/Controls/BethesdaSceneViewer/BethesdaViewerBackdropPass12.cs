using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using Slfx77.Multitool.WinUI.Direct3D12.Shaders;
using Vortice.Direct3D;
using Vortice.Direct3D12;
using Vortice.DXGI;
using D12 = Vortice.Direct3D12;

namespace BethesdaMultitool;

/// <summary>
///     Draws the person's Viewer background picture (Settings, Viewer background, the image kind) behind a live
///     model preview: one full-target triangle into the scene target after the frame's clear and before the scene's
///     draws, depth test and writes off (the depth target stays bound, so every model draws over it), no blending, the
///     scene's sample count. The pixel shader (viewer_backdrop.frag.hlsl) samples the picture through the clamp
///     sampler (s2) over the fill crop (<see cref="ViewerBackdropImageRules.FillCrop" />) and writes, opaque, the scene
///     value the scene's canonical display transform (<see cref="BethesdaViewerDisplayTransformPolicy.Canonical" />)
///     shows as each texel: the inverse of GammaAces of the texel
///     (<see cref="BethesdaViewerPresentationPolicy.InverseGammaAces" />) under GammaAces, the texel itself under the
///     plain clamp of a Fallout 3 or New Vegas actor, so the tonemap shows the picture's own sRGB values. It inverts
///     the canonical transform, never a FALLOUT_VIEWER_TONEMAP override. Uses the viewer's own root signature and
///     bindless table, as the sky billboards draw (<c>SkyBillboardRenderer12</c>); nothing of Shared's renderer is
///     involved.
///     <para>
///         The picture's texture is made once per decoded picture, on the UI thread, through
///         <see cref="GpuSolidTextureFactory12.CreateFromMipChain" /> (one-shot upload on its own command list of the
///         box-filtered mip chain the decode task built); a replaced texture and its bindless slot retire through
///         the deletion queue, after
///         the frames that may still sample it. Only the live frame draws this pass: the app-scoped context makes it on
///         first use, and no capture context ever does.
///     </para>
/// </summary>
internal sealed class BethesdaViewerBackdropPass12 : IDisposable
{
    private readonly GpuDevice12 _gpu;
    private readonly GpuDescriptorHeapAllocator12 _heap;
    private readonly GpuDeletionQueue12 _deletionQueue;
    private readonly ShaderPipelineResources _pipelineResources;
    [SuppressMessage("Reliability", "CA2213:Disposable fields should be disposed",
        Justification = "_pipelineResources created this pipeline (CreateGraphics, slot 0) and releases it in " +
                        "its own Dispose.")]
    private readonly ID3D12PipelineState _pipeline;
    private readonly int _threadId = Environment.CurrentManagedThreadId;
    private GpuTextureCache12.Entry? _texture;
    private long _textureVersion = long.MinValue;
    private int _textureWidth;
    private int _textureHeight;
    private bool _disposed;

    /// <summary>Compiles the two shaders and creates the one pipeline on the UI thread.</summary>
    /// <param name="gpu">The viewer's device (its scene sample count).</param>
    /// <param name="rootSignature">The viewer's root signature; the pipeline family borrows it.</param>
    /// <param name="heap">The viewer's descriptor heap: the picture's persistent bindless slot.</param>
    /// <param name="deletionQueue">Retires a replaced picture after the frames in flight.</param>
    internal BethesdaViewerBackdropPass12(
        GpuDevice12 gpu,
        GpuRootSignature12 rootSignature,
        GpuDescriptorHeapAllocator12 heap,
        GpuDeletionQueue12 deletionQueue)
    {
        ArgumentNullException.ThrowIfNull(gpu);
        ArgumentNullException.ThrowIfNull(rootSignature);
        ArgumentNullException.ThrowIfNull(heap);
        ArgumentNullException.ThrowIfNull(deletionQueue);
        _gpu = gpu;
        _heap = heap;
        _deletionQueue = deletionQueue;
        _pipelineResources = rootSignature.CreatePipelineResources(1);
        try
        {
            _pipeline = CreatePipeline(gpu, _pipelineResources);
        }
        catch
        {
            _pipelineResources.Dispose();
            throw;
        }
    }

    /// <summary>
    ///     Records the picture's draw into the open frame. Call after the scene target's clear, with the render
    ///     targets, viewport and scissor set, the viewer's root signature and heap bound, and before the scene's own
    ///     draws (which set their own pipeline and constants). A full ring for this frame skips the draw: the clear
    ///     shows.
    /// </summary>
    /// <param name="commandList">The frame's command list.</param>
    /// <param name="frameIndex">The frame slot of the ring.</param>
    /// <param name="ringBuffer">The frame's upload ring.</param>
    /// <param name="picture">The decoded picture; a new version is uploaded first.</param>
    /// <param name="targetWidth">The scene target's width in pixels.</param>
    /// <param name="targetHeight">The scene target's height in pixels.</param>
    /// <param name="inverseGammaAces">
    ///     Whether the scene's canonical transform is GammaAces, so each texel is written as its inverse of GammaAces
    ///     (<see cref="BethesdaViewerPresentationPolicy.InvertsGammaAces" />); false writes the texel as it is, which
    ///     the plain clamp shows as itself.
    /// </param>
    /// <exception cref="ObjectDisposedException">The pass was retired.</exception>
    /// <exception cref="InvalidOperationException">Called on another thread than the one that made it.</exception>
    internal void Draw(
        ID3D12GraphicsCommandList commandList,
        int frameIndex,
        GpuRingBuffer12 ringBuffer,
        ViewerBackdropPicture picture,
        uint targetWidth,
        uint targetHeight,
        bool inverseGammaAces)
    {
        ArgumentNullException.ThrowIfNull(commandList);
        ArgumentNullException.ThrowIfNull(ringBuffer);
        ArgumentNullException.ThrowIfNull(picture);
        ObjectDisposedException.ThrowIf(_disposed, this);
        VerifyAccess();
        var texture = EnsureTexture(picture);
        if (!ringBuffer.TryAllocate(frameIndex, BackdropConstants.ByteSize, out var allocation))
        {
            return;
        }

        var constants = new BackdropConstants
        {
            Crop = ViewerBackdropImageRules.FillCrop(_textureWidth, _textureHeight, targetWidth, targetHeight),
            TexIndex = texture.BindlessIndex,
            InverseGammaAces = inverseGammaAces ? 1u : 0u
        };
        Marshal.StructureToPtr(constants, allocation.CpuPtr, false);

        commandList.SetPipelineState(_pipeline);
        commandList.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        commandList.SetGraphicsRootConstantBufferView(GpuRootSignature12.Slots.PerFrameCbv, allocation.GpuAddress);
        GpuRootSignature12.SetGraphicsBindlessTables(commandList, _heap.BindlessHeapStartGpu);
        commandList.DrawInstanced(3, 1, 0, 0);
    }

    /// <summary>
    ///     Releases the picture and the pipeline. The owner calls it only after the queue is drained or the device is
    ///     terminal (BethesdaSceneViewerGraphicsContext12.Dispose), and before the heap it frees the slot into.
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        VerifyAccess();
        _disposed = true;
        if (_texture is { } texture)
        {
            _texture = null;
            texture.Texture.Dispose();
            _heap.FreePersistent(texture.BindlessIndex);
        }

        _pipelineResources.Dispose();
    }

    [SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
        Justification = "The deletion queue takes the retirement and runs it after the frames in flight; until the " +
                        "queue accepts it, _texture still owns the replaced picture.")]
    private GpuTextureCache12.Entry EnsureTexture(ViewerBackdropPicture picture)
    {
        if (_texture is { } current && _textureVersion == picture.Version)
        {
            return current;
        }

        // The chain was built in the decode task (ViewerBackdropPicture.MipChain); here only the copy runs.
        var made = new GpuSolidTextureFactory12(_gpu, _heap)
            .CreateFromMipChain(picture.Width, picture.Height, picture.MipChain);
        if (_texture is { } replaced)
        {
            _deletionQueue.EnqueueDispose(new TextureRetirement(replaced, _heap));
        }

        _texture = made;
        _textureVersion = picture.Version;
        _textureWidth = picture.Width;
        _textureHeight = picture.Height;
        return made;
    }

    private static ID3D12PipelineState CreatePipeline(GpuDevice12 gpu, ShaderPipelineResources pipelineResources)
    {
        var vs = GpuShaderCompiler12.Compile("viewer_backdrop.vert.hlsl", "main", "vs_5_1");
        var ps = GpuShaderCompiler12.Compile("viewer_backdrop.frag.hlsl", "main", "ps_5_1");
        var blend = new D12.BlendDescription { AlphaToCoverageEnable = false, IndependentBlendEnable = false };
        blend.RenderTarget[0] = new D12.RenderTargetBlendDescription
        {
            BlendEnable = false,
            RenderTargetWriteMask = D12.ColorWriteEnable.All
        };
        var description = new GraphicsPipelineStateDescription
        {
            RootSignature = pipelineResources.RootSignature,
            VertexShader = vs,
            PixelShader = ps,
            BlendState = blend,
            RasterizerState = new D12.RasterizerDescription
            {
                FillMode = D12.FillMode.Solid,
                CullMode = D12.CullMode.None,
                FrontCounterClockwise = true,
                DepthClipEnable = false,
                MultisampleEnable = gpu.SceneSampleCount > 1
            },
            DepthStencilState = new D12.DepthStencilDescription
            {
                DepthEnable = false,
                DepthWriteMask = D12.DepthWriteMask.Zero,
                DepthFunc = ComparisonFunction.Always,
                StencilEnable = false
            },
            InputLayout = new InputLayoutDescription(Array.Empty<InputElementDescription>()),
            PrimitiveTopologyType = PrimitiveTopologyType.Triangle,
            RenderTargetFormats = new[] { GpuSceneFormats.SceneColor },
            DepthStencilFormat = Format.D32_Float,
            SampleDescription = new SampleDescription((uint)gpu.SceneSampleCount, 0),
            SampleMask = uint.MaxValue
        };
        return pipelineResources.CreateGraphics(0, description);
    }

    private void VerifyAccess()
    {
        if (Environment.CurrentManagedThreadId != _threadId)
        {
            throw new InvalidOperationException("The Viewer background pass belongs to its creating thread.");
        }
    }

    /// <summary>Releases a replaced picture and its bindless slot once no frame in flight samples it.</summary>
    /// <param name="entry">The replaced picture.</param>
    /// <param name="heap">The heap its slot returns to.</param>
    private sealed class TextureRetirement(GpuTextureCache12.Entry entry, GpuDescriptorHeapAllocator12 heap)
        : IDisposable
    {
        private bool _done;

        public void Dispose()
        {
            if (_done)
            {
                return;
            }

            _done = true;
            entry.Texture.Dispose();
            heap.FreePersistent(entry.BindlessIndex);
        }
    }

    /// <summary>
    ///     The pixel shader's constants (b0): the crop, then the picture's bindless index (uTexIndex.x) and whether
    ///     each texel goes through the inverse of GammaAces, 1, or is written as it is, 0 (uTexIndex.y).
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct BackdropConstants
    {
        public const uint ByteSize = 32;

        public System.Numerics.Vector4 Crop;
        public uint TexIndex;
        public uint InverseGammaAces;
        public uint Pad1;
        public uint Pad2;
    }
}
