namespace BethesdaMultitool.Core.EsmView.Dialogue.Rules;

/// <summary>
///     A chooser's result for one topic, one state and one walk kind (DIALOGUE-SYSTEM-RE design A.4).
///     <list type="bullet">
///         <item><see cref="Said" />: Determined, the one entry; RandomPool, the pool; Refused, the kept one.</item>
///         <item><see cref="Candidates" />: Undetermined, every entry that may be said, in walk order.</item>
///         <item><see cref="MayFallBack" />: Undetermined, the walk may also end with nothing passing.</item>
///         <item><see cref="Reason" />: the first line play decides (Undetermined), else the deciding line.</item>
///         <item><see cref="Inner" />: Morrowind's Info Refusal walk (a later package); null for New Vegas.</item>
///         <item><see cref="Walk" />: the numbered lines.</item>
///         <item>
///             <see cref="Verdicts" />: one per walk entry, aligned with the walk's entries by Index (fix list S1: one
///             INFO can be walked twice, so never keyed by FormID); Inner holds its own.
///         </item>
///     </list>
/// </summary>
internal sealed record ResponseChoice(
    ChoiceKind Kind,
    IReadOnlyList<WalkEntry> Said,
    IReadOnlyList<WalkEntry> Candidates,
    bool MayFallBack,
    WalkLine? Reason,
    ResponseChoice? Inner,
    IReadOnlyList<WalkLine> Walk,
    IReadOnlyList<RowVerdict> Verdicts);
