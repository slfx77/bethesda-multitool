using Vortice.Direct3D12;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

/// <summary>Borrows the previous single-instance blend pipeline while recording one ordered draw pass.</summary>
internal ref struct ReferenceBlendPass12
{
    private ReferenceShaderRoute12? _route;
    private ReferenceBlendPipelineKey _material;
    private bool _depthWrite;
    private ID3D12PipelineState? _pipeline;

    internal ID3D12PipelineState Resolve(ReferencePipelineFactory12 factory, ReferenceBlendPipelineKey material,
        bool depthWrite, bool grassRoute)
    {
        var route = factory.SelectBlendRoute(grassRoute, instancedGrass: false);
        if (ReferenceEquals(route, _route) && depthWrite == _depthWrite && material == _material &&
            _pipeline is { } previous && previous.NativePointer != IntPtr.Zero)
            return previous;

        var resolved = factory.GetOrCreateBlendPipeline(route, material, depthWrite);
        _route = route;
        _material = material;
        _depthWrite = depthWrite;
        _pipeline = resolved;
        return resolved;
    }
}
