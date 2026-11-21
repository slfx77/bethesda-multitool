namespace BethesdaMultitool.Core.EsmView.Dialogue;

/// <summary>
///     The Dialogue header's one Info button (QUEST-DIALOGUE-UI R2-4): the list's notes of ours
///     (ResponseListPlan.InfoNote) and a note of the game's source (Morrowind's choice rule, which had a bare Info icon
///     of its own on the Replies line, out of the keyboard's reach) said together, the list's first.
/// </summary>
internal static class DialogueInfoNote
{
    /// <summary>The two notes joined by a space, either alone, or null for neither (the button hidden).</summary>
    internal static string? Join(string? listNote, string? sourceNote)
    {
        var parts = new[] { listNote, sourceNote }.Where(part => !string.IsNullOrWhiteSpace(part)).ToList();
        return parts.Count == 0 ? null : string.Join(" ", parts);
    }
}
