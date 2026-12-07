namespace BethesdaMultitool.Core.Ui;

/// <summary>What a row of the scene viewer's animation list stands for.</summary>
internal enum AnimationChoiceKind
{
    /// <summary>Nothing: the index is outside the list.</summary>
    None,

    /// <summary>A clip the viewer already holds, by its index among the render session's clips.</summary>
    SessionClip,

    /// <summary>A choice of the model's animation catalog, by its index among the catalog choices.</summary>
    CatalogChoice,

    /// <summary>A clip of the actor's animation project, by its index among the project clips.</summary>
    ProjectClip
}

/// <summary>What one row stands for, and its index in the list of that kind. The index is -1 for no row.</summary>
/// <param name="Kind">Which of the viewer's lists the row comes from.</param>
/// <param name="Index">The row's index in that list.</param>
internal readonly record struct AnimationChoiceTarget(AnimationChoiceKind Kind, int Index);

/// <summary>
///     The rows of the scene viewer's Animation box, each animation once. In order: the session clips that no
///     catalog choice shows, under their own names; every catalog choice; every project clip. A session clip that
///     was bound from a catalog choice is shown by that choice's row, so binding a choice adds, removes, moves and
///     renames nothing, and the box goes on reading the label the user picked. Before this type the bound clip was
///     listed in front as well: after "Aim (1gtaim.kf)" was picked the box held "Aim" beside "Aim (1gtaim.kf)".
///     <para>
///         In <c>Core/</c> because it is index arithmetic with no WinUI dependency, and the control that uses it
///         is under <c>App/</c>, which no test compiles. Immutable: the control builds a new list when the clips,
///         the catalog, the project clips or the bindings change.
///     </para>
/// </summary>
internal sealed class AnimationChoiceList
{
    private static readonly AnimationChoiceTarget NoTarget = new(AnimationChoiceKind.None, -1);

    private readonly int _catalogCount;
    private readonly int[] _indexOfSessionClip;
    private readonly string[] _labels;
    private readonly int[] _leadingClips;
    private readonly int _projectCount;

    /// <summary>Lays the rows out.</summary>
    /// <param name="sessionClipNames">The display name of each clip the render session holds, in clip order.</param>
    /// <param name="catalogLabels">The label of each catalog choice.</param>
    /// <param name="catalogBoundClips">
    ///     For each catalog choice, the index of the session clip it was bound to, or null while it is not bound.
    ///     An index the session does not hold counts as not bound. When several choices name one clip, the first
    ///     of them shows it.
    /// </param>
    /// <param name="projectLabels">The label of each project clip.</param>
    /// <exception cref="ArgumentException">The two catalog lists differ in length.</exception>
    internal AnimationChoiceList(IReadOnlyList<string> sessionClipNames, IReadOnlyList<string> catalogLabels,
        IReadOnlyList<int?> catalogBoundClips, IReadOnlyList<string> projectLabels)
    {
        ArgumentNullException.ThrowIfNull(sessionClipNames);
        ArgumentNullException.ThrowIfNull(catalogLabels);
        ArgumentNullException.ThrowIfNull(catalogBoundClips);
        ArgumentNullException.ThrowIfNull(projectLabels);
        if (catalogBoundClips.Count != catalogLabels.Count)
        {
            throw new ArgumentException("Each catalog choice needs one bound clip entry.", nameof(catalogBoundClips));
        }

        // The catalog choice that shows each session clip, or -1 for a clip no choice was bound to. Every clip
        // starts in front; each one a catalog choice takes over leaves it.
        var choiceOfClip = new int[sessionClipNames.Count];
        Array.Fill(choiceOfClip, -1);
        var leadingCount = choiceOfClip.Length;
        for (var choice = 0; choice < catalogBoundClips.Count; choice++)
        {
            if (catalogBoundClips[choice] is { } bound && (uint)bound < (uint)choiceOfClip.Length &&
                choiceOfClip[bound] < 0)
            {
                choiceOfClip[bound] = choice;
                leadingCount--;
            }
        }

        _catalogCount = catalogLabels.Count;
        _projectCount = projectLabels.Count;
        _leadingClips = new int[leadingCount];
        _indexOfSessionClip = new int[choiceOfClip.Length];
        _labels = new string[leadingCount + _catalogCount + _projectCount];

        // Session clips first, in clip order, leaving out each clip a catalog row shows.
        var leading = 0;
        for (var clip = 0; clip < choiceOfClip.Length; clip++)
        {
            if (choiceOfClip[clip] >= 0)
            {
                _indexOfSessionClip[clip] = leadingCount + choiceOfClip[clip];
                continue;
            }

            _leadingClips[leading] = clip;
            _labels[leading] = sessionClipNames[clip];
            _indexOfSessionClip[clip] = leading;
            leading++;
        }

        for (var choice = 0; choice < _catalogCount; choice++)
        {
            _labels[leadingCount + choice] = catalogLabels[choice];
        }

        for (var clip = 0; clip < _projectCount; clip++)
        {
            _labels[leadingCount + _catalogCount + clip] = projectLabels[clip];
        }
    }

    /// <summary>The list with no rows.</summary>
    internal static AnimationChoiceList Empty { get; } = new([], [], [], []);

    /// <summary>The label of each row, in display order.</summary>
    internal IReadOnlyList<string> Labels => _labels;

    /// <summary>
    ///     The row that shows a session clip: its catalog choice's row when it was bound from one, else its own row
    ///     in front. -1 when the session holds no clip of that index, which covers -1 for "no clip selected".
    /// </summary>
    /// <param name="sessionClipIndex">The clip's index among the render session's clips.</param>
    internal int IndexOfSessionClip(int sessionClipIndex) =>
        (uint)sessionClipIndex < (uint)_indexOfSessionClip.Length ? _indexOfSessionClip[sessionClipIndex] : -1;

    /// <summary>
    ///     What the row at an index stands for. A catalog choice's row stays a catalog choice after it is bound:
    ///     the catalog path knows its clip and selects it.
    /// </summary>
    /// <param name="index">The row's index in <see cref="Labels" />.</param>
    /// <returns>The row's kind and its index in that kind's list, or kind None and -1 outside the list.</returns>
    internal AnimationChoiceTarget TargetAt(int index)
    {
        if (index < 0)
        {
            return NoTarget;
        }

        if (index < _leadingClips.Length)
        {
            return new AnimationChoiceTarget(AnimationChoiceKind.SessionClip, _leadingClips[index]);
        }

        var choice = index - _leadingClips.Length;
        if (choice < _catalogCount)
        {
            return new AnimationChoiceTarget(AnimationChoiceKind.CatalogChoice, choice);
        }

        var clip = choice - _catalogCount;
        return clip < _projectCount ? new AnimationChoiceTarget(AnimationChoiceKind.ProjectClip, clip) : NoTarget;
    }
}
