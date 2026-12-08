namespace BethesdaMultitool.Core.EsmView.Dialogue;

/// <summary>Which way a key moves the conversation path.</summary>
internal enum DialogueStepMove
{
    /// <summary>The key does not move the path.</summary>
    None,

    /// <summary>To the stop before (Backspace).</summary>
    Back,

    /// <summary>To the stop after (Shift+Backspace).</summary>
    Forward
}

/// <summary>
///     The Dialogue tab's path keys and the order Back and Forward ask in (M4 of CHOICES-STEPPER): Backspace steps
///     back and Shift+Backspace forward in the conversation card; the window's Back and Forward (the title bar's
///     buttons, Alt+Left, Alt+Right) move the path first while the Dialogue tab is in front and the path can move that
///     way, else the window history. One meaning per key: the title bar's Back stays "Back (Alt+Left)".
/// </summary>
internal static class DialogueStepKeys
{
    /// <summary>The VirtualKey name of Backspace.</summary>
    private const string BackspaceKeyName = "Back";

    /// <summary>
    ///     The move a key makes in the conversation card: Back for Backspace, Forward for Shift+Backspace, else None;
    ///     keyName is the VirtualKey's name ("Back").
    /// </summary>
    /// <param name="keyName">The pressed key's VirtualKey name.</param>
    /// <param name="shift">Whether Shift is down.</param>
    /// <returns>The move.</returns>
    internal static DialogueStepMove MoveFor(string keyName, bool shift)
    {
        if (!string.Equals(keyName, BackspaceKeyName, StringComparison.Ordinal))
        {
            return DialogueStepMove.None;
        }

        return shift ? DialogueStepMove.Forward : DialogueStepMove.Back;
    }

    /// <summary>
    ///     Whether the window's Back or Forward moves the path: the Dialogue tab is in front and the path can move that
    ///     way.
    /// </summary>
    /// <param name="dialogueInFront">Whether the Dialogue tab is the one shown.</param>
    /// <param name="pathCanMove">Whether the path can move that way (DialogueTrail.CanBack or CanForward).</param>
    /// <returns>True when the path moves; false when the window history does.</returns>
    internal static bool PathFirst(bool dialogueInFront, bool pathCanMove) => dialogueInFront && pathCanMove;
}
