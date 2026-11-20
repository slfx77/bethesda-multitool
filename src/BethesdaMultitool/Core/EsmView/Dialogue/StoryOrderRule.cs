namespace BethesdaMultitool.Core.EsmView.Dialogue;

/// <summary>
///     A game's story order (ours): how it orders a named slice, the string keys of the count's (i) note that says so,
///     and the game's name as the Details line's tooltip says it ("How Oblivion orders them is not read.").
/// </summary>
/// <param name="NamedSlices">The order of a slice whose speaker the row names.</param>
/// <param name="NoteKey">
///     The (i) note where every keyed slice of the list is named: the order by stage, then where a line that needs no
///     stage goes (STORY-OB fix list S1).
/// </param>
/// <param name="StagesOnlyNoteKey">
///     The (i) note's first sentence alone, where a slice whose speaker is not named holds a key (its lines without a
///     key keep their places, so the second sentence would not be true there).
/// </param>
/// <param name="GameName">The game's name in the Details line's tooltip.</param>
/// <param name="ReadsOrder">
///     Whether the order the game tests the responses in is read, so that the Details line says "The game tests this
///     response 1st of 3." where the load qualifies (StoryOrderRules.OrderIsRead); else "1st of 3 in the file.".
/// </param>
/// <param name="ReadTipKey">The string key of the read line's tooltip (its provenance), or null.</param>
/// <param name="NoKeyNoteKey">
///     The (i) note where the rule applies but no shown line has a key; null keeps today's order note
///     (ResponseRowPlan.OrderNote).
/// </param>
/// <param name="MasterFileName">
///     The game's master whose file order is the game's walk when it is loaded alone (Skyrim: "Skyrim.esm",
///     StoryOrderRules.MasterAlone); null where the masters the opened file names decide instead (Morrowind).
/// </param>
internal sealed record StoryOrderRule(SliceOrder NamedSlices, string NoteKey, string StagesOnlyNoteKey,
    string GameName, bool ReadsOrder = false, string? ReadTipKey = null,
    string? NoKeyNoteKey = "Dialogue_Story_Note_NoKey", string? MasterFileName = null);
