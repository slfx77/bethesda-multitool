namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Profiling;

/// <summary>The World tab's four render bodies, as the inherited-state trace names them.</summary>
internal enum InheritedStateTracePass
{
    /// <summary>The presented live frame (<c>WorldView3DControl.RenderFrameD3D12</c>).</summary>
    Live,

    /// <summary>The profiler's offscreen perspective capture (<c>CaptureSceneCoreAsync</c>).</summary>
    Capture,

    /// <summary>The 2D map's top-down overlay (<c>ITopDownSceneRenderer.RenderTopDownAsync</c>).</summary>
    TopDown,

    /// <summary>One pass of a 3D export tile (<c>RenderProjectionTileAsync</c>).</summary>
    Export
}
