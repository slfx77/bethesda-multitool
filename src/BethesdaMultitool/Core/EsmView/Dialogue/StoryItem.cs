namespace BethesdaMultitool.Core.EsmView.Dialogue;

/// <summary>
///     One shown response as story order reads it (DIALOGUE-STORY-ORDER A.2): its place in the source's order, its
///     quest, the speaker its row shows (null: "Speaker not named") and its story key (null: none).
/// </summary>
/// <param name="StoredIndex">The response's place in the source's order, 0 for the first.</param>
/// <param name="Quest">The response's quest (Oblivion: the INFO's QSTI), or null.</param>
/// <param name="Speaker">The speaker the row shows, or null when the row says "Speaker not named".</param>
/// <param name="Key">The story key (<see cref="StageKey.Value" />), or null.</param>
internal readonly record struct StoryItem(int StoredIndex, uint? Quest, uint? Speaker, int? Key);
