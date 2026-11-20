using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.EsmView.Dialogue;

/// <summary>
///     The games whose Dialogue tab lists a topic's responses in story order (ours; DIALOGUE-STORY-ORDER D). STORY-OB
///     adds Oblivion, STORY-MW Morrowind, STORY-SK the original Skyrim, STORY-FO3 Fallout 3; New Vegas, Fallout 4,
///     Fallout 76, Starfield and every other game keep the source's order (null).
/// </summary>
internal static class StoryOrderRules
{
    private static readonly StoryOrderRule Oblivion =
        new(SliceOrder.ByStoredPlace, "Dialogue_Story_Note_Oblivion", "Dialogue_Story_Note_ByStage", "Oblivion");

    /// <summary>
    ///     Morrowind (D.2): the source's order (one plugin's chain, or the load order merged) is the order
    ///     Morrowind.exe tests the responses in (Morrowind rules 1, 3 and 4), when the load holds every master of the
    ///     opened file.
    /// </summary>
    private static readonly StoryOrderRule Morrowind =
        new(SliceOrder.ReversedBeside, "Dialogue_Story_Note_Morrowind", "Dialogue_Story_Note_ByJournal", "Morrowind",
            ReadsOrder: true, ReadTipKey: "Dialogue_TestOrder_ReadTip_Morrowind", NoKeyNoteKey: null);

    /// <summary>
    ///     The original Skyrim (D.3): Skyrim walks a topic's responses in the file's order when Skyrim.esm is loaded
    ///     alone (read in TESV.exe; Skyrim.esm stores no PNAM), so its Details line is read there and the file's
    ///     elsewhere. Skyrim Special Edition shares the game value and is gated in DialogueStoryChain.Arrange.
    /// </summary>
    private static readonly StoryOrderRule Skyrim =
        new(SliceOrder.BesideNeighbor, "Dialogue_Story_Note_Skyrim", "Dialogue_Story_Note_ByStage", "Skyrim",
            ReadsOrder: true, ReadTipKey: "Dialogue_TestOrder_ReadTip_Skyrim", MasterFileName: "Skyrim.esm");

    /// <summary>
    ///     Fallout 3 (D.4): only the keyed lines are ordered, among the places they hold, in every slice (the evidence
    ///     for moving a line without a key is thin: DIALOGUE-STORY-ORDER S10); its Details line is the file's.
    /// </summary>
    private static readonly StoryOrderRule Fallout3 =
        new(SliceOrder.KeyedOnly, "Dialogue_Story_Note_Fallout3", "Dialogue_Story_Note_Fallout3", "Fallout 3");

    /// <summary>The game's story order, or null when its responses keep the source's order.</summary>
    internal static StoryOrderRule? For(BethesdaGame game) => game switch
    {
        BethesdaGame.Oblivion => Oblivion,
        BethesdaGame.Morrowind => Morrowind,
        BethesdaGame.Skyrim => Skyrim,
        BethesdaGame.Fallout3 => Fallout3,
        _ => null
    };

    /// <summary>
    ///     Whether the order the game tests the responses in is the source's order for this load (DIALOGUE-STORY-ORDER
    ///     B.2; second fix list B3): for a rule that reads its order (Morrowind), when every master the opened file
    ///     names is among the loaded files (case ignored). A plugin opened without its masters (Tribunal.esm alone) is
    ///     a partial list the game never walks, so its line is the file's. Unknown masters (null): not read. A rule
    ///     with a master file name (Skyrim) is read only for that master loaded alone (<see cref="MasterAlone" />).
    /// </summary>
    internal static bool OrderIsRead(StoryOrderRule? rule, string? filePath, int entryCount,
        IReadOnlyList<string>? fileMasters, IReadOnlyCollection<string> loadedFiles)
    {
        ArgumentNullException.ThrowIfNull(loadedFiles);
        if (rule is not { ReadsOrder: true })
        {
            return false;
        }

        if (rule.MasterFileName is not null)
        {
            return MasterAlone(rule, filePath, entryCount);
        }

        return fileMasters is not null &&
               fileMasters.All(master => loadedFiles.Contains(master, StringComparer.OrdinalIgnoreCase));
    }

    /// <summary>
    ///     Whether the rule's master (Skyrim.esm) is the opened file, in any letter case, with no load-order entry
    ///     (second fix list C3): a dump, another plugin, or one more entry is not.
    /// </summary>
    internal static bool MasterAlone(StoryOrderRule? rule, string? filePath, int entryCount) =>
        rule?.MasterFileName is { } master && entryCount == 0 &&
        string.Equals(Path.GetFileName(filePath), master, StringComparison.OrdinalIgnoreCase);
}
