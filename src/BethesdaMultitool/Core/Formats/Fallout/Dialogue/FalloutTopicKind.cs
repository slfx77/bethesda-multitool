namespace BethesdaMultitool.Core.Formats.Fallout.Dialogue;

/// <summary>What a topic of a Fallout install's Dialogue view stands for (F12-DIALOGUE-GUI section 3).</summary>
internal enum FalloutTopicKind
{
    /// <summary>A Start step: a procedure that calls start_gdialog. Listed under its script.</summary>
    Start,

    /// <summary>A Node step: a reached procedure with a line or an option of its own. Listed.</summary>
    Node,

    /// <summary>A Choice step: a reached procedure with no line of its own that a choice opens. Not listed.</summary>
    Choice,

    /// <summary>One option call, the reply button of every row it is offered under. Not listed.</summary>
    Option,

    /// <summary>A procedure a run-time call may go to, the button of its row. Not listed.</summary>
    Candidate
}
