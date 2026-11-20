namespace BethesdaMultitool.Core.EsmView.Dialogue;

/// <summary>
///     How a game orders the lines of a slice (one quest's lines of one speaker) whose speaker the row names
///     (DIALOGUE-STORY-ORDER A.2 items 4 and 5). OURS: measured from the masters, no game's program read for it. A
///     slice whose speaker is not named is always <see cref="KeyedOnly" />.
/// </summary>
internal enum SliceOrder
{
    /// <summary>
    ///     Oblivion: the keyless lines stored after every keyed line first (reverse stored order); then the keyed lines
    ///     by key (equal keys: stored order), each keyless line stored between keyed ones right after the keyed one
    ///     stored before it; then the keyless lines stored before every keyed line (stored order).
    /// </summary>
    ByStoredPlace,

    /// <summary>Skyrim (STORY-SK): the keyed lines by key, each keyless line after the keyed line before it.</summary>
    BesideNeighbor,

    /// <summary>Morrowind (STORY-MW): the slice reversed, then as <see cref="BesideNeighbor" />.</summary>
    ReversedBeside,

    /// <summary>
    ///     Fallout 3 (STORY-FO3), and every slice whose speaker is not named: the keyed lines by key (equal keys:
    ///     stored order) in the places the keyed lines hold; a line without a key keeps its own place.
    /// </summary>
    KeyedOnly
}
