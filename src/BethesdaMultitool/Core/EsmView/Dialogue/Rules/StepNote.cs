namespace BethesdaMultitool.Core.EsmView.Dialogue.Rules;

/// <summary>
///     One step of a conversation: the topic it opened, the walk index of the entry said there (null when nothing was
///     said), and whether the step left from a row the game would not certainly say (<see cref="Assumed" />: its
///     verdict was not SaysThis; ours, DIALOGUE-SYSTEM-RE design A.6 and F). The steps themselves are a later
///     package's.
/// </summary>
internal sealed record StepNote(uint Topic, int? SaidEntry, bool Assumed);
