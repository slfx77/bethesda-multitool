namespace BethesdaMultitool.Core.Formats.Fallout.Dialogue;

/// <summary>What a Fallout install's Dialogue view holds (F12-DIALOGUE-GUI section 2).</summary>
/// <param name="Scripts">Scripts with a reached conversation (the picker's script rows).</param>
/// <param name="Listed">Of those, named by SCRIPTS.LST (each one speaker).</param>
/// <param name="Unlisted">Of those, not named by SCRIPTS.LST (no speaker).</param>
/// <param name="Unread">Scripts that could not be read.</param>
/// <param name="Steps">Picker steps: each Start and every Node.</param>
/// <param name="ChoiceSteps">Choice steps (outside every list).</param>
/// <param name="OptionTopics">Option topics: one per option call of the steps' rows, the reached options.</param>
/// <param name="Candidates">Candidate topics: one per run-time call row and candidate.</param>
/// <param name="Rows">Rows of every step.</param>
internal sealed record FalloutDialogueCounts(
    int Scripts,
    int Listed,
    int Unlisted,
    int Unread,
    int Steps,
    int ChoiceSteps,
    int OptionTopics,
    int Candidates,
    int Rows);
