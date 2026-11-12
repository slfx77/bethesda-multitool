namespace BethesdaMultitool.Core.WorldData.Detail;

/// <summary>
///     Where a host without the app's settings store reads the saved Performance settings (design PERF-SECTION 6,
///     PERF-PRESETS 2.4): <c>render world</c> and <c>render world-terrain</c> with <c>--detail saved</c>. Production reads
///     the app's <c>workflows.json</c> read-only (<see cref="FileViewerDetailSettingsSource" />); tests pass an in-memory
///     source, so no test ever reads the user's file. Every other <c>--detail</c> value starts from a preset and never
///     calls <see cref="Read" />.
/// </summary>
internal interface IViewerDetailSettingsSource
{
    /// <summary>
    ///     Reads the saved settings once. Never throws for a missing, unreadable or invalid file: that gives
    ///     <c>new ViewerDetailSettings()</c> (Faithful) and one line to <paramref name="warn" />; an unknown stored value
    ///     gives the preset's value and one line, as the app's store reads it.
    /// </summary>
    /// <param name="warn">Receives each warning line (the command line: standard error).</param>
    /// <returns>The saved settings.</returns>
    ViewerDetailSettings Read(Action<string> warn);
}
