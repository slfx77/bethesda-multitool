namespace BethesdaMultitool.Core.EsmView.Dialogue;

/// <summary>
///     What a response's stage tests say about the earliest stage of its own quest at which it can be said
///     (DIALOGUE-STORY-ORDER M.2; story order is OUR presentation, no game's program was read for it).
/// </summary>
internal enum StageKeyStatus
{
    /// <summary>No condition group counts: the response tests no stage of its own quest (or has no quest).</summary>
    None,

    /// <summary>A lower bound or an exact stage holds: the key is the earliest stage left.</summary>
    Key,

    /// <summary>
    ///     Every counted group is an upper bound (<c>&lt;</c>, <c>&lt;=</c>, <c>!=</c>, or a GetStageDone that can hold
    ///     with its stage not done): the key is the smallest stage left, 0 in practice (the design's S5 choice).
    /// </summary>
    Upper,

    /// <summary>The counted groups leave no stage of the quest's scale: no key.</summary>
    Impossible
}
