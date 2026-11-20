using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;

namespace BethesdaMultitool.Core.EsmView.Dialogue;

/// <summary>
///     The bits of a Fallout 4 INFO's ENAM word by the names Fallout4.exe gives their accessors (scout-verify section
///     2, "INFO flags named by the program", item 6; TOPIC_INFO_DATA usFlags at INFO +0x44), and the INFO form flags
///     the program tests. Fallout 4 only: no other game's word is read through these.
///     <para>
///         Not read: what <see cref="EndRunningScene" /> (QEndRunningScene, 0x14042D080) does when such a line is
///         spoken; a view states it as not read. <see cref="ForceGreetForScene" /> and
///         <see cref="CanMoveWhileGreeting" /> are named and not simulated.
///     </para>
/// </summary>
internal static class Fallout4InfoFlags
{
    /// <summary>
    ///     0x01 QStartSceneOnEnd: the TSCE scene starts when the line ends, not when it begins (rule 13).
    /// </summary>
    internal const ushort StartSceneOnEnd = 0x0001;

    /// <summary>0x02 IsRandom.</summary>
    internal const ushort Random = 0x0002;

    /// <summary>0x04 IsSayOnce: a said Say Once INFO fails its condition check (rule 21).</summary>
    internal const ushort SayOnce = 0x0004;

    /// <summary>
    ///     0x08 QRequirePlayerActivation: an Actor speaker must have been activated by the player (rule 21).
    /// </summary>
    internal const ushort RequirePlayerActivation = 0x0008;

    /// <summary>0x10 IsInfoRefusal.</summary>
    internal const ushort InfoRefusal = 0x0010;

    /// <summary>0x20 IsRandomEnd.</summary>
    internal const ushort RandomEnd = 0x0020;

    /// <summary>0x40 QEndRunningScene: its use is not read.</summary>
    internal const ushort EndRunningScene = 0x0040;

    /// <summary>0x80 QForceGreetforScene.</summary>
    internal const ushort ForceGreetForScene = 0x0080;

    /// <summary>0x100 SetGroupTracksData (a group's said marks climb to the group, rule 27).</summary>
    internal const ushort GroupTracksData = 0x0100;

    /// <summary>
    ///     0x200 QGroupForceRandom: every member of the group becomes Random and not Random End (rule 26).
    /// </summary>
    internal const ushort GroupForceRandom = 0x0200;

    /// <summary>0x400 QCanMoveWhileGreeting.</summary>
    internal const ushort CanMoveWhileGreeting = 0x0400;

    /// <summary>
    ///     0x800, read INVERTED by QHasLipFile and QDoAllBeforeRepeating: on a group, CLEAR means Do All Before
    ///     Repeating (rules 21, 23, 24).
    /// </summary>
    internal const ushort NotDoAllBeforeRepeating = 0x0800;

    /// <summary>0x2000 Q/SetOwnsCustomOutputModel.</summary>
    internal const ushort OwnsCustomOutputModel = 0x2000;

    /// <summary>
    ///     0x4000 QHasPlayerHeardAlready: set at a line's end; a stored bit is cleared at load (rule 27).
    /// </summary>
    internal const ushort HeardAlready = 0x4000;

    /// <summary>0x8000 QHasSaidOnceBeforeRepeat (rules 23, 27).</summary>
    internal const ushort SaidOnceBeforeRepeat = 0x8000;

    /// <summary>Form flag 0x40: the INFO is a group (rule 19).</summary>
    internal const uint GroupFormFlag = 0x40;

    /// <summary>Form flag 0x20: deleted; CheckCondition fails it at once (item 6).</summary>
    internal const uint DeletedFormFlag = 0x20;

    /// <summary>
    ///     The flag words a line shows after its text, in bit order: the bits that change whether or when it is said or
    ///     what follows it, by the program's names. 0x40 is left out (a view gives it its own line), and so are the
    ///     group bits, the inverted 0x800, 0x2000 and the said and heard state bits 0x4000 and 0x8000.
    /// </summary>
    private static readonly (ushort Bit, string Word)[] LineWords =
    [
        (StartSceneOnEnd, "Start Scene On End"),
        (Random, "Random"),
        (SayOnce, "Say Once"),
        (RequirePlayerActivation, "Require Player Activation"),
        (InfoRefusal, "Info Refusal"),
        (RandomEnd, "Random End"),
        (ForceGreetForScene, "Force Greet For Scene"),
        (CanMoveWhileGreeting, "Can Move While Greeting")
    ];

    /// <summary>Whether <paramref name="flags" /> holds every bit of <paramref name="bit" />.</summary>
    internal static bool Has(ushort flags, ushort bit) => (flags & bit) == bit;

    /// <summary>
    ///     Whether the INFO's line ends the running scene by its stored flag (0x40; its use is not read).
    /// </summary>
    internal static bool EndsRunningScene(Fallout4InfoData data) => Has(data.Flags, EndRunningScene);

    /// <summary>
    ///     Whether a group is Do All Before Repeating: a group (form flag 0x40) whose 0x800 is CLEAR (read inverted,
    ///     item 6). False for an INFO that is not a group, whose 0x800 has the other inverted meaning (QHasLipFile).
    /// </summary>
    internal static bool IsDoAllBeforeRepeatingGroup(Fallout4InfoData data) =>
        data.IsGroup && !Has(data.Flags, NotDoAllBeforeRepeating);

    /// <summary>The line words of <paramref name="flags" /> (<see cref="LineWords" />), in bit order.</summary>
    internal static IReadOnlyList<string> Words(ushort flags)
    {
        var words = new List<string>();
        foreach (var (bit, word) in LineWords)
        {
            if (Has(flags, bit))
            {
                words.Add(word);
            }
        }

        return words;
    }
}
