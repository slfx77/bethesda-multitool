#if WINDOWS_GUI
using BethesdaMultitool.Core.Formats.Nif.Rendering.Effects;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using Vortice.Direct3D12;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12.Viewer;

/// <summary>
///     Lends the renderer the depth of the solid parts while a frame draws its see-through parts, so that smoke and mist
///     fade out where they meet the body.
/// </summary>
internal sealed class BethesdaViewerSoftEffects12 : IDisposable
{
    private readonly ID3D12GraphicsCommandList _commandList;
    private readonly BethesdaViewerStaticRenderer12 _renderer;
    private readonly IReadableSceneDepth12 _source;

    private BethesdaViewerSoftEffects12(
        ID3D12GraphicsCommandList commandList,
        BethesdaViewerStaticRenderer12 renderer,
        IReadableSceneDepth12 source)
    {
        _commandList = commandList;
        _renderer = renderer;
        _source = source;
    }

    /// <summary>Records the copy after the solid parts; null when nothing is soft or the depth cannot be read.</summary>
    /// <param name="frame">The frame being recorded.</param>
    /// <param name="renderer">The renderer of its scene.</param>
    internal static BethesdaViewerSoftEffects12? Begin(
        in BethesdaSceneViewerFrame12 frame,
        BethesdaViewerStaticRenderer12? renderer)
    {
        if (renderer is not { HasSoftEffects: true } || frame.SceneDepth is not { } source ||
            source.TryCopySceneDepth(frame.CommandList) is not { } depth)
        {
            return null;
        }

        var slot = frame.Graphics.DescriptorHeap.AllocateForFrame();
        frame.Graphics.Gpu.Device.CreateShaderResourceView(
            depth,
            new ShaderResourceViewDescription
            {
                Format = Vortice.DXGI.Format.R32_Float,
                ViewDimension = ShaderResourceViewDimension.Texture2D,
                Shader4ComponentMapping = ShaderComponentMapping.Default,
                Texture2D = new Texture2DShaderResourceView { MipLevels = 1 }
            },
            slot.Cpu);
        renderer.SceneDepth = new NifSceneDepthView(
            slot.BindlessIndex, 1, frame.Camera.NearPlane, frame.Camera.FarPlane,
            IsParallel: frame.Camera.Projection.M44 > 0.5f);
        return new BethesdaViewerSoftEffects12(frame.CommandList, renderer, source);
    }

    /// <summary>Records the return of the copy, for a frame that failed too: its list is then never submitted.</summary>
    public void Dispose()
    {
        _renderer.SceneDepth = null;
        _source.ReturnSceneDepth(_commandList);
    }
}
#endif
