namespace BethesdaMultitool.Core.Formats.Fallout.Dialogue;

/// <summary>
///     The Fallout or Fallout 2 topic a Dialogue view topic stands for (<c>DialogTopicRecord.Fallout</c>,
///     F12-DIALOGUE-GUI section 3): a step (Start, Node, Choice), an option call or a run-time candidate. Public so the
///     public record can hold it; its members are internal, so no reflective walker reads them.
/// </summary>
public sealed class FalloutTopicDetail
{
    /// <summary>What the topic stands for.</summary>
    internal FalloutTopicKind Kind { get; init; }

    /// <summary>
    ///     A step's place among its script's steps: the picker's order (each Start, then the nodes in procedure order),
    ///     then the Choice steps; 0 for an option and a candidate.
    /// </summary>
    internal int Order { get; init; }

    /// <summary>The script the topic belongs to.</summary>
    internal FalloutDialogueScript Script { get; init; } = null!;

    /// <summary>A step's own step; for an option or a candidate the step choosing it opens, or null.</summary>
    internal FalloutStep? Step { get; init; }

    /// <summary>An option topic's option as its first row reads it; null for the other kinds.</summary>
    internal FalloutStepOption? Option { get; init; }

    /// <summary>A candidate's run-time call row; null for the other kinds.</summary>
    internal FalloutStepRow? RunTimeCall { get; init; }

    /// <summary>A candidate's procedure name; null for the other kinds.</summary>
    internal string? CandidateName { get; init; }
}
