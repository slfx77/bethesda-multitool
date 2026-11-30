using BethesdaMultitool.Core.Formats.Fallout.Scripts;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     The FormIDs of a Fallout (1997) or Fallout 2 (1998) install's script and message-file records
///     (F12-SCRIPT-RECORDS), in the two domains left in Fallout's block after the prototype families' 0x50 to 0x55
///     (<see cref="FalloutRecordSource.DomainFor" />; Fallout Tactics starts at 0x58):
///     <list type="bullet">
///         <item>
///             <c>FSCR</c>, domain <see cref="ScriptDomain" />: a script <c>SCRIPTS.LST</c> names takes its FIRST
///             line's list number (line + 1: Killian, line 46, is 0x5600002F), the number the game's own words use for
///             it (a message list is that number; a prototype's or a map's word names a line of it). A script no line
///             names takes <see cref="UnlistedBit" /> and the 23-bit name hash of its stem
///             (<see cref="ClassicNameHash" />); two such stems with one hash are resolved in stem order, the later one
///             taking the next free index, and its record says so (<see cref="Assign" />). Measured on the four builds
///             of Sample/Builds: 68 and 195 unlisted stems, no collision.
///         </item>
///         <item>
///             <c>FMSG</c>, domain <see cref="MessageDomain" />: the 24-bit name hash of <c>FOLDER/STEM</c>
///             (<c>DIALOG/KILLIAN</c>), the same rule for a collision; 648, 649, 833 and 834 files, no collision.
///         </item>
///     </list>
///     Both ids come from identities the install keeps (a line number, a name), never from enumeration order, so a
///     <c>diff</c> of two installs pairs a script with itself.
///     <para>
///         A script's DIALOGUE LINK (<see cref="DialogueLinkOf" />) is no record: it is the id the Records panel's
///         "Open in the Dialogue tab" row carries, which the Dialogue view registers for the script's first step when
///         it is built (<c>FalloutDialogueView.AddTo</c>). It lies in domain <see cref="DialogueLinkDomain" />, which
///         no record of a Fallout install takes (its records are 0x50 to 0x57; the view's own ids are 0xFF); the script
///         record's own FormID keeps opening the record, from every link.
///     </para>
/// </summary>
internal static class FalloutScriptRecordIds
{
    /// <summary>Domain byte of the script records.</summary>
    public const byte ScriptDomain = 0x56;

    /// <summary>Domain byte of the message-file records.</summary>
    public const byte MessageDomain = 0x57;

    /// <summary>Domain byte of a script's dialogue link (no record).</summary>
    public const byte DialogueLinkDomain = 0xFE;

    /// <summary>The bit of a script index that marks a script no <c>SCRIPTS.LST</c> line names.</summary>
    public const uint UnlistedBit = 0x80_0000;

    /// <summary>Bits of an unlisted script's index its stem's hash takes.</summary>
    public const int UnlistedHashBits = 23;

    /// <summary>Bits of a message file's index its name's hash takes.</summary>
    public const int MessageHashBits = 24;

    /// <summary>The FormID of the script record a <c>SCRIPTS.LST</c> list number (its first line + 1) names.</summary>
    /// <param name="listNumber">The list number, 1 or more and below <see cref="UnlistedBit" />.</param>
    /// <returns>The FormID.</returns>
    public static uint Listed(int listNumber)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(listNumber, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)listNumber, UnlistedBit);
        return ClassicFormIdScheme.Compose(ScriptDomain, (uint)listNumber);
    }

    /// <summary>
    ///     The FormIDs of an install's scripts by stem (ignoring case): a listed stem its first line's list number
    ///     (<see cref="Listed" />), an unlisted one its name hash; unlisted stems are taken in ordinal stem order
    ///     (ignoring case), and one whose hash is taken steps to the next free 23-bit index (wrapping), naming in
    ///     <see cref="FalloutScriptRecordIdAssignment.CollidedWith" /> the stem it met. The script records and the
    ///     Dialogue view call this with the same stems (the install's <c>SCRIPTS\*.INT</c>), so they agree.
    /// </summary>
    /// <param name="stems">The script stems the install resolves.</param>
    /// <param name="list">The install's <c>SCRIPTS.LST</c>, or null (then every script is unlisted).</param>
    /// <returns>The assignment.</returns>
    public static FalloutScriptRecordIdAssignment Assign(IEnumerable<string> stems, FalloutScriptList? list)
    {
        ArgumentNullException.ThrowIfNull(stems);
        var ids = new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase);
        var collided = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var unlisted = new List<string>();
        foreach (var stem in stems)
        {
            if (!seen.Add(stem))
            {
                continue;
            }

            if (list?.LinesOf(stem) is { Count: > 0 } lines)
            {
                ids[stem] = Listed(lines[0].ListNumber);
            }
            else
            {
                unlisted.Add(stem);
            }
        }

        var taken = new Dictionary<uint, string>();
        foreach (var stem in unlisted.Order(StringComparer.OrdinalIgnoreCase))
        {
            var index = ClassicNameHash.Of(stem, UnlistedHashBits);
            while (taken.TryGetValue(index, out var other))
            {
                collided.TryAdd(stem, other);
                index = (index + 1) & (UnlistedBit - 1);
            }

            taken[index] = stem;
            ids[stem] = ClassicFormIdScheme.Compose(ScriptDomain, UnlistedBit | index);
        }

        return new FalloutScriptRecordIdAssignment(ids, collided);
    }

    /// <summary>The dialogue link of a script record: its index in <see cref="DialogueLinkDomain" />.</summary>
    /// <param name="scriptFormId">The script record's FormID.</param>
    /// <returns>The link id.</returns>
    public static uint DialogueLinkOf(uint scriptFormId)
    {
        return ClassicFormIdScheme.Compose(DialogueLinkDomain, ClassicFormIdScheme.IndexOf(scriptFormId));
    }

    /// <summary>Whether an id is a script's dialogue link.</summary>
    /// <param name="formId">An id.</param>
    /// <returns>True in <see cref="DialogueLinkDomain" />.</returns>
    public static bool IsDialogueLink(uint formId)
    {
        return ClassicFormIdScheme.DomainOf(formId) == DialogueLinkDomain;
    }

    /// <summary>
    ///     Whether a Records link must populate the Dialogue tab before it can be followed: a script's dialogue link of
    ///     a Fallout or Fallout 2 install whose Dialogue tab has not been populated (the view, and so the link's step,
    ///     is built on the tab's first open). The Dialogue tab's navigation asks this beside Morrowind's own question.
    /// </summary>
    /// <param name="game">The loaded game, or null.</param>
    /// <param name="dialoguePopulated">Whether the Dialogue tab is populated.</param>
    /// <param name="formId">The link's id.</param>
    /// <returns>True when the tab must be populated first.</returns>
    public static bool OpensBeforePopulate(BethesdaGame? game, bool dialoguePopulated, uint formId)
    {
        return !dialoguePopulated && game is (BethesdaGame.Fallout1 or BethesdaGame.Fallout2) &&
               IsDialogueLink(formId);
    }
}
