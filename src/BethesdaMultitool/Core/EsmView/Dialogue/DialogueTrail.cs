using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;

namespace BethesdaMultitool.Core.EsmView.Dialogue;

/// <summary>
///     One stop of a conversation path: the step shown, its topic node (null: resolved by id), and the response list's
///     first visible row.
/// </summary>
/// <param name="Step">The step shown at the stop; once stamped, with the response selected when it was left.</param>
/// <param name="Node">
///     The topic node the step showed (a memory dump's synthetic topics share id 0, so only the node names one of
///     them: DialogueStepRules.Resolve), or null to resolve the step's topic by its id.
/// </param>
/// <param name="FirstVisibleRow">The response list's first visible row when the stop was left; 0 at first.</param>
internal sealed record DialogueTrailEntry(DialogueStep Step, TopicDialogueNode? Node, int FirstVisibleRow);

/// <summary>
///     A conversation path, immutable: its stops and the stop shown; a pick adds a stop or moves onto the same one
///     ahead, Back and Forward move the shown stop and keep the path (CHOICES-STEPPER, M3).
///     <para>
///         A pick from the shown stop (<see cref="Take" />) moves onto the stop ahead when that stop is the same topic
///         from the same source INFO, and keeps the path ahead of it; any other pick cuts what was ahead and appends
///         the new stop. The choice taken from a stop is the next stop's topic (<see cref="Taken" />). The caller
///         stamps the stop it leaves first (<see cref="Stamp" />: its selection and scroll row), so Back finds it as
///         it was. Every move returns a new trail and leaves this one as it was, so a window history entry that holds
///         a trail keeps its copy.
///     </para>
/// </summary>
internal sealed class DialogueTrail
{
    /// <summary>
    ///     The most stops a path keeps: 100, as the window history keeps (RecordNavigationHistory's Limit); past it the
    ///     oldest stop goes.
    /// </summary>
    internal const int Limit = 100;

    private DialogueTrail(IReadOnlyList<DialogueTrailEntry> entries, int cursor)
    {
        Entries = entries;
        Cursor = cursor;
    }

    /// <summary>A path with no stop (before a conversation is shown).</summary>
    internal static DialogueTrail Empty { get; } = new([], -1);

    /// <summary>The stops, oldest first.</summary>
    internal IReadOnlyList<DialogueTrailEntry> Entries { get; }

    /// <summary>The index of the stop shown; -1 when the path is empty.</summary>
    internal int Cursor { get; }

    /// <summary>The stop shown, or null when the path is empty.</summary>
    internal DialogueTrailEntry? Current => Cursor >= 0 ? Entries[Cursor] : null;

    /// <summary>Whether there is a stop before the one shown.</summary>
    internal bool CanBack => Cursor > 0;

    /// <summary>Whether there is a stop after the one shown.</summary>
    internal bool CanForward => Cursor >= 0 && Cursor < Entries.Count - 1;

    /// <summary>The topic of the choice taken from the shown stop: the next stop's TopicFormId, else null.</summary>
    internal uint? Taken => CanForward ? Entries[Cursor + 1].Step.TopicFormId : null;

    /// <summary>A path of one stop: the step shown, its list at the top.</summary>
    /// <param name="step">The step.</param>
    /// <param name="node">The step's topic node, or null to resolve it by id.</param>
    /// <returns>The path.</returns>
    internal static DialogueTrail Start(DialogueStep step, TopicDialogueNode? node)
    {
        ArgumentNullException.ThrowIfNull(step);
        return new DialogueTrail([new DialogueTrailEntry(step, node, 0)], 0);
    }

    /// <summary>The shown stop with this step (its selection) and scroll row; Empty returns itself.</summary>
    /// <param name="step">The step as the tab shows it now (with its selected response).</param>
    /// <param name="firstVisibleRow">The response list's first visible row.</param>
    /// <returns>The path with the shown stop stamped.</returns>
    internal DialogueTrail Stamp(DialogueStep step, int firstVisibleRow)
    {
        ArgumentNullException.ThrowIfNull(step);
        if (Current is not { } current)
        {
            return this;
        }

        var entries = Entries.ToArray();
        entries[Cursor] = current with { Step = step, FirstVisibleRow = firstVisibleRow };
        return new DialogueTrail(entries, Cursor);
    }

    /// <summary>
    ///     A pick from the shown stop (M3): onto the stop ahead when its Step has the same TopicFormId and
    ///     PromptSourceInfoFormId (the path ahead kept), else cut what was ahead and append; past
    ///     <see cref="Limit" /> the oldest stop goes; on Empty, <see cref="Start" />.
    /// </summary>
    /// <param name="step">The step the pick enters.</param>
    /// <param name="node">The step's topic node, or null to resolve it by id.</param>
    /// <returns>The path with the picked stop shown.</returns>
    internal DialogueTrail Take(DialogueStep step, TopicDialogueNode? node)
    {
        ArgumentNullException.ThrowIfNull(step);
        if (Cursor < 0)
        {
            return Start(step, node);
        }

        if (CanForward && IsSameChoice(Entries[Cursor + 1].Step, step))
        {
            return new DialogueTrail(Entries, Cursor + 1);
        }

        var kept = Entries.Take(Cursor + 1).Append(new DialogueTrailEntry(step, node, 0)).ToArray();
        var dropped = Math.Max(0, kept.Length - Limit);
        return new DialogueTrail(kept[dropped..], kept.Length - dropped - 1);
    }

    /// <summary>The path with the stop before shown; unchanged at the first stop.</summary>
    /// <returns>The path.</returns>
    internal DialogueTrail Back() => CanBack ? new DialogueTrail(Entries, Cursor - 1) : this;

    /// <summary>The path with the stop after shown; unchanged at the last stop.</summary>
    /// <returns>The path.</returns>
    internal DialogueTrail Forward() => CanForward ? new DialogueTrail(Entries, Cursor + 1) : this;

    /// <summary>Whether a pick is the stop ahead: the same topic from the same source INFO.</summary>
    private static bool IsSameChoice(DialogueStep ahead, DialogueStep step) =>
        ahead.TopicFormId == step.TopicFormId && ahead.PromptSourceInfoFormId == step.PromptSourceInfoFormId;
}
