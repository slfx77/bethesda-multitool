using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

namespace BethesdaMultitool;

/// <summary>
///     The Dialogue tab's two-way stepper: the conversation path, the header's Step back and Step forward, and
///     Backspace and Shift+Backspace in the conversation card; a move is kept only when the tab showed its stop.
///     <para>
///         A pick (a Choices row, a footer topic, an unlocked topic) is a step on the path, not a window history entry
///         (T1); a picker click, the speaker's GREETING and a record link start a new path (T2); a restore adds no stop
///         (T3). Step back, Step forward and the two keys never leave the conversation: the window's Back and Forward
///         ask the path first while the Dialogue tab is in front (DialogueStepKeys.PathFirst), and a window entry
///         keeps the path it left (<see cref="Capture" />).
///     </para>
/// </summary>
internal sealed class DialogueStepper
{
    private readonly Button _back;
    private readonly Button _forward;
    private readonly DialogueChoicesView _choices;
    private readonly Func<(DialogueStep Step, int FirstVisibleRow)?> _shown;
    private readonly Func<DialogueTrailEntry, bool, bool> _show;
    private readonly Action _changed;

    /// <summary>
    ///     Makes the stepper over the header's buttons and the card and subscribes it: the buttons' Click and the
    ///     card's KeyDown. Both buttons start disabled (the path is empty).
    /// </summary>
    /// <param name="card">The conversation card, whose Backspace and Shift+Backspace move the path.</param>
    /// <param name="back">The header's Step back button.</param>
    /// <param name="forward">The header's Step forward button.</param>
    /// <param name="choices">The Choices region, asked to focus the choice taken after a move.</param>
    /// <param name="shown">
    ///     The step on screen with the response list's first visible row, or null when none is (no step, or its rows
    ///     not shown yet: the stop then keeps what was stamped on it).
    /// </param>
    /// <param name="show">
    ///     Shows a stop as a restore does (no window entry), the response list focused when the flag is set; returns
    ///     whether the tab showed it (false with no dialogue index yet, or for a stop whose topic is gone).
    /// </param>
    /// <param name="changed">Called after every change of the path: the window's Back and Forward follow it.</param>
    internal DialogueStepper(UIElement card, Button back, Button forward, DialogueChoicesView choices,
        Func<(DialogueStep Step, int FirstVisibleRow)?> shown, Func<DialogueTrailEntry, bool, bool> show,
        Action changed)
    {
        ArgumentNullException.ThrowIfNull(card);
        ArgumentNullException.ThrowIfNull(back);
        ArgumentNullException.ThrowIfNull(forward);
        ArgumentNullException.ThrowIfNull(choices);
        ArgumentNullException.ThrowIfNull(shown);
        ArgumentNullException.ThrowIfNull(show);
        ArgumentNullException.ThrowIfNull(changed);
        _back = back;
        _forward = forward;
        _choices = choices;
        _shown = shown;
        _show = show;
        _changed = changed;
        back.Click += (_, _) => _ = TryBack();
        forward.Click += (_, _) => _ = TryForward();
        card.KeyDown += Card_KeyDown;
        ApplyButtons();
    }

    /// <summary>The conversation path (Empty until a step is shown, and after the pane is cleared).</summary>
    internal DialogueTrail Trail { get; private set; } = DialogueTrail.Empty;

    /// <summary>The trail with the shown stop stamped (what a window entry keeps).</summary>
    /// <returns>The path, its shown stop holding the step on screen (its selection) and its scroll row.</returns>
    internal DialogueTrail Capture() =>
        _shown() is { } shown ? Trail.Stamp(shown.Step, shown.FirstVisibleRow) : Trail;

    /// <summary>T2: a new path of one stop, the step shown (a picker click, a GREETING, a record link).</summary>
    /// <param name="step">The step shown.</param>
    /// <param name="node">The topic node it shows, or null to resolve it by id.</param>
    internal void Start(DialogueStep step, TopicDialogueNode? node)
    {
        ArgumentNullException.ThrowIfNull(step);
        Set(DialogueTrail.Start(step, node));
    }

    /// <summary>T1: stamps, takes, shows the stop with the list focused; keeps it when shown.</summary>
    /// <param name="step">The step the pick enters.</param>
    /// <param name="node">The topic node the pick opens.</param>
    /// <returns>Whether the tab showed the stop (the path moved).</returns>
    internal bool Take(DialogueStep step, TopicDialogueNode node)
    {
        ArgumentNullException.ThrowIfNull(step);
        ArgumentNullException.ThrowIfNull(node);
        var taken = Capture().Take(step, node);
        if (taken.Current is not { } stop || !_show(stop, true))
        {
            return false;
        }

        Set(taken);
        return true;
    }

    /// <summary>Shows the stop before with FocusOnShow(Taken); false when the path cannot move.</summary>
    /// <returns>Whether the tab showed the stop before (the path moved).</returns>
    internal bool TryBack()
    {
        var stamped = Capture();
        return stamped.CanBack && Move(stamped.Back());
    }

    /// <summary>Shows the stop after with FocusOnShow(Taken); false when the path cannot move.</summary>
    /// <returns>Whether the tab showed the stop after (the path moved).</returns>
    internal bool TryForward()
    {
        var stamped = Capture();
        return stamped.CanForward && Move(stamped.Forward());
    }

    /// <summary>T3: the path a window entry kept comes back as it was (no stop is added).</summary>
    /// <param name="trail">The path, its shown stop the step the restore showed.</param>
    internal void Restore(DialogueTrail trail)
    {
        ArgumentNullException.ThrowIfNull(trail);
        Set(trail);
    }

    /// <summary>No path: the pane was cleared (a reset, a stale step, the way back to the topic list).</summary>
    internal void Clear() => Set(DialogueTrail.Empty);

    /// <summary>
    ///     Shows the moved path's stop, without focusing the response list; kept only when shown, then the choice
    ///     taken from the stop (else the first) takes the focus once the Choices region is shown for it.
    /// </summary>
    private bool Move(DialogueTrail moved)
    {
        if (moved.Current is not { } stop || !_show(stop, false))
        {
            return false;
        }

        Set(moved);
        _choices.FocusOnShow(moved.Taken);
        return true;
    }

    /// <summary>
    ///     Backspace and Shift+Backspace anywhere in the card (DialogueStepKeys.MoveFor decides; a text box keeps its
    ///     own Backspace); handled only when the path moved, so a key at either end goes on as before.
    /// </summary>
    private void Card_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.OriginalSource is TextBox)
        {
            return;
        }

        var shift = Microsoft.UI.Input.InputKeyboardSource
            .GetKeyStateForCurrentThread(Windows.System.VirtualKey.Shift)
            .HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
        e.Handled = DialogueStepKeys.MoveFor(e.Key.ToString(), shift) switch
        {
            DialogueStepMove.Back => TryBack(),
            DialogueStepMove.Forward => TryForward(),
            _ => false
        };
    }

    /// <summary>A new path: the buttons follow it, then the window's Back and Forward.</summary>
    private void Set(DialogueTrail trail)
    {
        Trail = trail;
        ApplyButtons();
        _changed();
    }

    /// <summary>Step back and Step forward enabled where the path can move.</summary>
    private void ApplyButtons()
    {
        _back.IsEnabled = Trail.CanBack;
        _forward.IsEnabled = Trail.CanForward;
    }
}
