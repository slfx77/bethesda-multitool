using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;

namespace BethesdaMultitool.Core.EsmView.Dialogue.Rules;

/// <summary>
///     One entry of a topic's walk. <see cref="Index" /> is its place in the walk, and an entry is identified by it,
///     never by the INFO's FormID: one INFO can be walked in two groups. <see cref="Quest" /> is the quest whose gate
///     the GAME applies to this entry: for New Vegas the quest of the group the entry is walked in (New Vegas rules 3
///     and 4: a linked entry is gated by the group it is inserted into, never by its own QSTI; fix list S1).
///     <see cref="Group" /> is that group's place in the walk. <see cref="LinkedFromTopic" /> is, for an entry a topic
///     takes from another topic (an INFC), the topic the INFO lives in; null for the topic's own responses. Each game's
///     rule set states what Quest and Group mean for it.
/// </summary>
internal sealed record WalkEntry(int Index, DialogueRecord Info, uint? Quest, int Group, uint? LinkedFromTopic);
