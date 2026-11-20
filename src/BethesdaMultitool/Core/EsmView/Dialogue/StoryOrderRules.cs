using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.EsmView.Dialogue;

/// <summary>
///     The games whose Dialogue tab lists a topic's responses in story order (ours; DIALOGUE-STORY-ORDER D). STORY-OB
///     adds Oblivion only; Morrowind, Skyrim and Fallout 3 are later packages; New Vegas, Fallout 4, Fallout 76,
///     Starfield and every other game keep the source's order (null).
/// </summary>
internal static class StoryOrderRules
{
    private static readonly StoryOrderRule Oblivion =
        new(SliceOrder.ByStoredPlace, "Dialogue_Story_Note_Oblivion", "Dialogue_Story_Note_ByStage", "Oblivion");

    /// <summary>The game's story order, or null when its responses keep the source's order.</summary>
    internal static StoryOrderRule? For(BethesdaGame game) => game == BethesdaGame.Oblivion ? Oblivion : null;
}
