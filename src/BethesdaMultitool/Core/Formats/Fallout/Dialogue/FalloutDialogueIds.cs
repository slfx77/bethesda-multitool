namespace BethesdaMultitool.Core.Formats.Fallout.Dialogue;

/// <summary>
///     The view ids of a Fallout install's Dialogue tab (F12-DIALOGUE-GUI section 3): 0xFF000000 + n, n from 1 in the
///     order the view is built (the scripts in <c>FalloutScriptInstall.ListScripts</c> order; for each its own id, its
///     speaker's, its steps', its rows', its option topics' and its candidates'), so one install gives the same ids on
///     every build and Back and Forward survive a repopulate. They lie in the 0xFF domain <c>ClassicFormIdScheme</c>
///     reserves, below Morrowind's Choice steps (0xFF800000 up): no record id is taken, and no view id is ever linked
///     as a record.
/// </summary>
internal sealed class FalloutDialogueIds
{
    /// <summary>The id before the first.</summary>
    public const uint Base = 0xFF000000u;

    /// <summary>The last id a view may take (Morrowind's Choice steps start after it).</summary>
    public const uint Last = 0xFF7FFFFFu;

    private uint _last = Base;

    /// <summary>How many ids were taken.</summary>
    public int Count => (int)(_last - Base);

    /// <summary>The next id.</summary>
    /// <returns>The id.</returns>
    /// <exception cref="InvalidOperationException">More ids than the range holds.</exception>
    public uint Next()
    {
        if (_last >= Last)
        {
            throw new InvalidOperationException(
                "A Fallout install's dialogue view needs more ids than its range holds.");
        }

        _last++;
        return _last;
    }
}
