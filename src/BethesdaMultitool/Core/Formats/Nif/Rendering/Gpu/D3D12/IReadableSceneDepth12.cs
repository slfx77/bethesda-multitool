using Vortice.Direct3D12;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;

/// <summary>A scene target that hands out a copy of its depth as a texture while the depth itself stays bound.</summary>
internal interface IReadableSceneDepth12
{
    /// <summary>
    ///     Records a copy of the depth written so far, one sample per pixel: the nearest one. Null, with nothing recorded,
    ///     when this GPU cannot make it. <see cref="ReturnSceneDepth" /> follows on the same command list.
    /// </summary>
    /// <param name="commandList">The list of the frame, with the depth in its writable state.</param>
    ID3D12Resource? TryCopySceneDepth(ID3D12GraphicsCommandList commandList);

    /// <summary>Records the return of the copy to its idle state.</summary>
    /// <param name="commandList">The list that made the copy.</param>
    void ReturnSceneDepth(ID3D12GraphicsCommandList commandList);
}
