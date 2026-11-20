namespace BethesdaMultitool.Core.EsmView.Dialogue.Rules;

/// <summary>
///     What a walk says of one entry (DIALOGUE-SYSTEM-RE design A.4 and A.4.1): the game says it here; it is one of a
///     certain random pool; the walk never reaches it; play decides; it is not said (it fails, it was said already, or
///     it passes but ends a random run); it is kept as the refused response (New Vegas rule 9); or it is said instead
///     of the topic's own (Morrowind rule 15). Data for stepping and for Details: no screen shows it (the owner's
///     ruling of November 17, 2026).
/// </summary>
internal enum RowVerdict
{
    SaysThis,
    InPool,
    NotReached,
    DependsOnPlay,
    NotSaid,
    Refused,
    SaidInstead
}
