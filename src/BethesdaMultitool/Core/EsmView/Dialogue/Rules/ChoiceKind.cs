namespace BethesdaMultitool.Core.EsmView.Dialogue.Rules;

/// <summary>
///     The kind of a chooser's result (DIALOGUE-SYSTEM-RE design A.4). <see cref="Refused" /> and
///     <see cref="InfoRefusal" /> are two kinds, never one (fix list S6): New Vegas keeps the topic's own response,
///     Morrowind answers from another topic, and a merged kind would invite a cross-game switch.
/// </summary>
internal enum ChoiceKind
{
    /// <summary>One entry is certainly said.</summary>
    Determined,

    /// <summary>
    ///     A certain pool, certainly closed, with no other outcome (New Vegas rule 8): one is said at random.
    /// </summary>
    RandomPool,

    /// <summary>More than one outcome is possible; the result's Candidates list every entry that may be said.</summary>
    Undetermined,

    /// <summary>
    ///     New Vegas rule 9: nothing passes; this topic's last disposition-only failure is kept, marked refused.
    /// </summary>
    Refused,

    /// <summary>Morrowind rule 15: nothing passes in a clicked topic; Info Refusal's choice answers.</summary>
    InfoRefusal,

    /// <summary>Nothing can pass and the walk kind allows no fallback, or the fallback fails too.</summary>
    Nothing
}
