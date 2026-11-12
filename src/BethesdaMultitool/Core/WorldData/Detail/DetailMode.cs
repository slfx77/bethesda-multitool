namespace BethesdaMultitool.Core.WorldData.Detail;

/// <summary>
///     Which settings <see cref="ViewerDetailResolver.Resolve" /> starts from (design PERF-SECTION 3.3 and 6). Members are
///     only appended (a later step adds <c>Full</c>, the defaults with Full detail on).
/// </summary>
internal enum DetailMode
{
    /// <summary>The saved settings the caller passes: the 3D view always resolves with this mode.</summary>
    Saved,

    /// <summary>
    ///     <c>new ViewerDetailSettings()</c>, whatever the caller passes: a command-line capture resolves with this mode
    ///     and never reads the saved file, so a capture does not change with what someone saved in the app.
    /// </summary>
    Defaults
}
