namespace BethesdaMultitool.Core.WorldData.Detail;

/// <summary>
///     The kind of frame the Performance values are resolved for (design PERF-P3A 4.2). Members are only appended.
/// </summary>
internal enum DetailView
{
    /// <summary>
    ///     The caller did not say. The View rows (Draw distance, LOD distance, Cell LODs) do not apply. The two step
    ///     P2 signatures of <see cref="ViewerDetailResolver" />'s Resolve pass it, so their callers see the View rows
    ///     as not applying until step P3b names a view.
    /// </summary>
    Unset,

    /// <summary>A perspective frame: the 3D view's window.</summary>
    Perspective,

    /// <summary>
    ///     An orthographic capture: <c>render world</c> and <c>render world-terrain</c>. Draws no far models; its area
    ///     is <c>--cells</c>. The View rows do not apply.
    /// </summary>
    Orthographic
}
