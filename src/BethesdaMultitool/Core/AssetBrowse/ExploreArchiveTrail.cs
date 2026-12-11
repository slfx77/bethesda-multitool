namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>The route an Explore opening took, as far as the way back cares.</summary>
internal enum ExploreOpeningRoute
{
    /// <summary>Open file, Open folder, a drop or the launch arguments.</summary>
    Other,

    /// <summary>A container of the current tree (Open archive, or a double-click on it).</summary>
    Tree,

    /// <summary>The Back button.</summary>
    Back,

    /// <summary>Reload: the same source again.</summary>
    Reload
}

/// <summary>What one settled opening did to the trail.</summary>
internal enum ExploreTrailChange
{
    /// <summary>Nothing changed.</summary>
    Keep,

    /// <summary>A way back was added (a container of the tree replaced it).</summary>
    Enter,

    /// <summary>The newest way back was taken (Back reopened its source).</summary>
    Leave,

    /// <summary>Every way back was dropped (another route replaced the source).</summary>
    Clear
}

/// <summary>The trail's answer for one opening: its change, the step Back took, and what Back shows now.</summary>
/// <param name="Change">What changed.</param>
/// <param name="Left">The step a <see cref="ExploreTrailChange.Leave" /> took (its container to reveal).</param>
/// <param name="BackName">The folder Back is named for, or null when Back is hidden.</param>
internal sealed record ExploreTrailDecision(ExploreTrailChange Change, ExploreArchiveTrail.Step? Left,
    string? BackName);

/// <summary>
///     The sources Explore left by opening a container from their tree (an archive, a disc or floppy image, an
///     installer set's header), newest last: Back returns to the newest one with that container selected. Every
///     decision is <see cref="Settle" />'s, taken once an opening has finished, from plain values.
/// </summary>
internal sealed class ExploreArchiveTrail
{
    private readonly List<Step> _steps = [];

    /// <summary>One way back.</summary>
    /// <param name="SourcePath">What Back reopens: the path the left source was opened from (folder or file).</param>
    /// <param name="AssetPath">The folder or file the left tree showed (the plan's asset root).</param>
    /// <param name="SelectedVirtualPath">The container's virtual path in that tree.</param>
    internal sealed record Step(string SourcePath, string AssetPath, string SelectedVirtualPath)
    {
        /// <summary>The name Back shows: the name of the folder the tree showed (<see cref="FolderName" />).</summary>
        internal string BackName => FolderName(AssetPath);

        /// <summary>The parent source's checked assets and recursive extraction choices.</summary>
        internal IReadOnlyList<AssetTreeSelection.ArchiveReturnCheck> CheckedAssets { get; init; } = [];
    }

    /// <summary>How many ways back are kept.</summary>
    internal int Count => _steps.Count;

    /// <summary>Whether returning from a deeper container still needs this source on disk.</summary>
    internal bool NeedsSource(string path) => _steps.Any(step => ExploreSourcePlan.PathComparer.Equals(step.SourcePath, path));

    /// <summary>The newest way back, or null.</summary>
    internal Step? Current => _steps.Count > 0 ? _steps[^1] : null;

    /// <summary>
    ///     Settles one opening that has finished, whether or not it replaced the source:
    ///     <list type="bullet">
    ///         <item>Tree: a replacement whose tree differs from the one the container was chosen in enters a step;
    ///         a replacement that shows the same tree again (a classic game's declared archive plans the install
    ///         root again) and a failure keep the trail.</item>
    ///         <item>Back: a replacement takes the newest step; a failure keeps it, so Back stays.</item>
    ///         <item>Other: a replacement clears the trail; an opening that replaced nothing keeps it.</item>
    ///         <item>Reload: keeps the trail (the same source again).</item>
    ///     </list>
    /// </summary>
    /// <param name="route">The opening's route.</param>
    /// <param name="replaced">Whether the opening replaced the source (the plan changed).</param>
    /// <param name="sourcePathBefore">The plan's source path before the opening, or null.</param>
    /// <param name="assetPathBefore">The plan's asset path before the opening, or null.</param>
    /// <param name="selectedVirtualPath">For a tree opening, the container's virtual path; else null.</param>
    /// <param name="assetPathAfter">The plan's asset path after the opening, or null.</param>
    /// <param name="checkedAssets">Optional check state from the source about to be replaced by a container.</param>
    /// <returns>The change made and what Back shows now.</returns>
    internal ExploreTrailDecision Settle(ExploreOpeningRoute route, bool replaced, string? sourcePathBefore,
        string? assetPathBefore, string? selectedVirtualPath, string? assetPathAfter,
        IReadOnlyList<AssetTreeSelection.ArchiveReturnCheck>? checkedAssets = null)
    {
        var change = ExploreTrailChange.Keep;
        Step? left = null;
        if (replaced)
        {
            switch (route)
            {
                case ExploreOpeningRoute.Tree when sourcePathBefore is not null && assetPathBefore is not null &&
                                                    selectedVirtualPath is not null &&
                                                    !SameFolder(assetPathBefore, assetPathAfter):
                    _steps.Add(new Step(sourcePathBefore, assetPathBefore, selectedVirtualPath)
                    {
                        CheckedAssets = checkedAssets ?? []
                    });
                    change = ExploreTrailChange.Enter;
                    break;
                case ExploreOpeningRoute.Back when _steps.Count > 0:
                    left = _steps[^1];
                    _steps.RemoveAt(_steps.Count - 1);
                    change = ExploreTrailChange.Leave;
                    break;
                case ExploreOpeningRoute.Other:
                    _steps.Clear();
                    change = ExploreTrailChange.Clear;
                    break;
            }
        }

        return new ExploreTrailDecision(change, left, Current?.BackName);
    }

    /// <summary>Drops every way back (the tab closes).</summary>
    internal void Clear() => _steps.Clear();

    /// <summary>
    ///     Whether two asset paths are the same folder: full paths, a trailing separator ignored, compared as
    ///     <see cref="ExploreSourcePlanner.PlanReplacement" /> compares source paths (ignoring case on Windows).
    /// </summary>
    /// <param name="first">An asset path.</param>
    /// <param name="second">Another, or null (never the same).</param>
    /// <returns>True for the same folder.</returns>
    internal static bool SameFolder(string first, string? second)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(first);
        if (string.IsNullOrWhiteSpace(second))
        {
            return false;
        }

        var comparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        return comparer.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(first)),
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(second)));
    }

    /// <summary>
    ///     The name Back shows for a folder: its last segment as the file system spells it (a trailing separator
    ///     ignored), or the whole path for a drive's root, which has no name.
    /// </summary>
    /// <param name="folderPath">A step's asset path.</param>
    /// <returns>The name.</returns>
    internal static string FolderName(string folderPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folderPath);
        var trimmed = Path.TrimEndingDirectorySeparator(folderPath);
        var name = Path.GetFileName(trimmed);
        return name.Length > 0 ? name : trimmed;
    }
}
