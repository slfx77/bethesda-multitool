using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Fallout.Dialogue;

/// <summary>
///     The conversation of one script, recovered statically (DESIGN-F12 section 4). A script HAS a conversation only
///     when a reply or option call stands in a procedure its reach gets to (<see cref="HasConversation" />; 283 of the
///     1997 CD's scripts and 468 of the 1998 CD's). Its steps are the Start of each procedure that calls
///     start_gdialog and every reached procedure with a line or option of its own; the choice steps are the other
///     procedures an option or a run-time call leads to.
/// </summary>
internal sealed record FalloutConversation
{
    /// <summary>The script's file stem as the install spells it.</summary>
    public required string Stem { get; init; }

    /// <summary>The script's name: as its first <c>SCRIPTS.LST</c> line spells it, else the stem.</summary>
    public required string Name { get; init; }

    /// <summary>The first line's comment ("Killian, law enforcement in Junktown"); empty when unlisted.</summary>
    public required string Comment { get; init; }

    /// <summary>Whether a <c>SCRIPTS.LST</c> line names the script.</summary>
    public required bool Listed { get; init; }

    /// <summary>The script's list numbers (line + 1 of every line that names it).</summary>
    public required IReadOnlyList<int> ListNumbers { get; init; }

    /// <summary>The game.</summary>
    public required BethesdaGame Game { get; init; }

    /// <summary>How many procedures the table holds.</summary>
    public required int ProcedureCount { get; init; }

    /// <summary>The procedures with a line of their own (gsay_reply or gsay_message), by index.</summary>
    public required IReadOnlyList<int> ProceduresWithLine { get; init; }

    /// <summary>The names of the procedures with a line that nothing reaches.</summary>
    public required IReadOnlyList<string> NotReached { get; init; }

    /// <summary>Whether any procedure holds a reply or option call.</summary>
    public required bool HasReplyOrOption { get; init; }

    /// <summary>Whether a reply or option call is reached: the script has a conversation.</summary>
    public required bool HasConversation { get; init; }

    /// <summary>The reach.</summary>
    public required FalloutScriptReach Reach { get; init; }

    /// <summary>The steps: each Start, then the nodes in procedure order; empty without a conversation.</summary>
    public required IReadOnlyList<FalloutStep> Steps { get; init; }

    /// <summary>The choice steps in procedure order; empty without a conversation.</summary>
    public required IReadOnlyList<FalloutStep> ChoiceSteps { get; init; }

    /// <summary>The procedures a reached option leads to.</summary>
    public required IReadOnlySet<int> OptionTargets { get; init; }

    /// <summary>
    ///     What each option of a reached procedure leads to, in procedure and code order: the kind of the target
    ///     step's deciding row (a line; no new line but options; a run-time call; a float only; no reply), or null when
    ///     the target is no procedure with a body.
    /// </summary>
    public required IReadOnlyList<FalloutStepRowKind?> OptionOutcomes { get; init; }

    /// <summary>Every float_msg of the script by who it is said by, in procedure and code order.</summary>
    public required IReadOnlyList<FalloutFloatSpeaker> Floats { get; init; }

    /// <summary>How many float_msg calls stand outside every step (they belong to the script's record).</summary>
    public required int FloatsOutsideSteps { get; init; }

    /// <summary>How many display_msg calls the script holds (message-window lines: said by no one).</summary>
    public required int MessageWindowLines { get; init; }

    /// <summary>A step or choice step by procedure, or null.</summary>
    /// <param name="procedure">The procedure (its body owner).</param>
    /// <returns>The step, or null.</returns>
    public FalloutStep? StepOf(int procedure)
    {
        return Steps.FirstOrDefault(step => step.Procedure == procedure)
               ?? ChoiceSteps.FirstOrDefault(step => step.Procedure == procedure);
    }
}
