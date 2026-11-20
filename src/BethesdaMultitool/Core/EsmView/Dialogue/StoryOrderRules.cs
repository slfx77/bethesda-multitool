using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.EsmView.Dialogue;

/// <summary>
///     The games whose Dialogue tab lists a topic's responses in story order (ours; DIALOGUE-STORY-ORDER D). STORY-OB
///     adds Oblivion, STORY-MW Morrowind; Skyrim and Fallout 3 are later packages; New Vegas, Fallout 4, Fallout 76,
///     Starfield and every other game keep the source's order (null).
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

    /// <summary>The game's story order, or null when its responses keep the source's order.</summary>
    internal static StoryOrderRule? For(BethesdaGame game) => game switch
    {
        BethesdaGame.Oblivion => Oblivion,
        BethesdaGame.Morrowind => Morrowind,
        _ => null
    };

    /// <summary>
    ///     Whether the order the game tests the responses in is the source's order for this load (DIALOGUE-STORY-ORDER
    ///     B.2; second fix list B3): for a rule that reads its order (Morrowind), when every master the opened file
    ///     names is among the loaded files (case ignored). A plugin opened without its masters (Tribunal.esm alone) is
    ///     a partial list the game never walks, so its line is the file's. Unknown masters (null): not read.
    /// </summary>
    internal static bool OrderIsRead(StoryOrderRule? rule, IReadOnlyList<string>? fileMasters,
        IReadOnlyCollection<string> loadedFiles)
    {
        ArgumentNullException.ThrowIfNull(loadedFiles);
        if (rule is not { ReadsOrder: true } || fileMasters is null)
        {
            return false;
        }

        return fileMasters.All(master => loadedFiles.Contains(master, StringComparer.OrdinalIgnoreCase));
    }
}
