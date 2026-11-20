namespace BethesdaMultitool.Core.Formats.Fallout.Dialogue;

/// <summary>What a step of a conversation is.</summary>
internal enum FalloutStepKind
{
    /// <summary>A procedure that calls start_gdialog: its step is the conversation's start.</summary>
    Start,

    /// <summary>A reached procedure with a line or an option of its own.</summary>
    Node,

    /// <summary>
    ///     A reached procedure with no line or option of its own that an option or a run-time call leads to: its step
    ///     is what choosing it opens.
    /// </summary>
    Choice
}
