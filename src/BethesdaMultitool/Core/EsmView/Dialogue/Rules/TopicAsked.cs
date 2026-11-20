namespace BethesdaMultitool.Core.EsmView.Dialogue.Rules;

/// <summary>
///     Whether a speaker is asked a topic at all, three-valued (DIALOGUE-SYSTEM-RE design A.5, fix list M3): decided
///     asked, asked on some outcomes of play, or never asked. Each game's rule set decides it by its own rules (New
///     Vegas rule 10's filter, Morrowind rules 19 and 22); the deciding member arrives with the stepping packages.
/// </summary>
internal enum TopicAsked
{
    Asked,
    MaybeAsked,
    NotAsked
}
