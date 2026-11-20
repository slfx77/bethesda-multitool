namespace BethesdaMultitool.Core.EsmView.Dialogue.Rules;

/// <summary>
///     How a topic is walked: the caller the game's rules were read for (DIALOGUE-SYSTEM-RE design A.5.1, fix list M2).
///     Per game only: each game with read rules has its own subclass (<see cref="NewVegasWalkKind" />), and a rule set
///     given another game's kind returns null.
/// </summary>
internal abstract record WalkKind;
