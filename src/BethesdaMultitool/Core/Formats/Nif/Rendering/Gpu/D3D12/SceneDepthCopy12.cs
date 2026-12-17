using Vortice;
using Vortice.Direct3D12;
using Vortice.DXGI;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;

/// <summary>Fills the single-sample copy of the scene depth that water, soft effects and placed decals read.</summary>
internal static class SceneDepthCopy12
{
    /// <summary>Records the resolve of a multisampled depth texture into its copy, keeping the nearest sample.</summary>
    /// <param name="commandList">The open command list.</param>
    /// <param name="copy">The R32 typeless copy, in the resolve-destination state.</param>
    /// <param name="depth">The multisampled R32 typeless depth, in the resolve-source state.</param>
    /// <param name="width">Width of both textures.</param>
    /// <param name="height">Height of both textures.</param>
    /// <remarks>
    ///     The format must be <see cref="Format.R32_Float" />. With <see cref="Format.D32_Float" /> NVIDIA's driver
    ///     leaves the copy at 0 without an error, which reads as "infinitely far away", and the software adapter
    ///     loses its device.
    /// </remarks>
    public static void RecordNearestSample(ID3D12GraphicsCommandList1 commandList, ID3D12Resource copy,
        ID3D12Resource depth, int width, int height)
    {
        // Reversed depth: the largest value is the nearest sample.
        commandList.ResolveSubresourceRegion(copy, 0, 0, 0, depth, 0, new RawRect(0, 0, width, height),
            Format.R32_Float, ResolveMode.Max);
    }
}
