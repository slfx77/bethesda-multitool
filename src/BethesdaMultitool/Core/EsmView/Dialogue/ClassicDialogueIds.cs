namespace BethesdaMultitool.Core.EsmView.Dialogue;

/// <summary>
///     The view ids of a classic install's Dialogue view (BS-TALK-VIEW-2): 0xFF000000 + n, n from 1 in the order the view
///     is built, so one install gives the same ids on every build and Back and Forward survive a repopulate. The range
///     is the one FalloutDialogueIds takes, in the 0xFF domain ClassicFormIdScheme reserves, below Morrowind's Choice
///     steps (0xFF800000 up): no record id is taken, and no view id is ever linked as a record. One view is shown at a
///     time, so two views never meet in one index. FalloutDialogueIds stays as it is (its view and tests name it);
///     folding it into this class would change Fallout files for no behaviour.
/// </summary>
internal sealed class ClassicDialogueIds
{
    /// <summary>The id before the first.</summary>
    public const uint Base = 0xFF000000u;

    /// <summary>The last id a view may take (Morrowind's Choice steps start after it).</summary>
    public const uint Last = 0xFF7FFFFFu;

    private uint _last = Base;

    /// <summary>The next id.</summary>
    /// <returns>The id.</returns>
    /// <exception cref="InvalidOperationException">More ids than the range holds.</exception>
    public uint Next()
    {
        if (_last >= Last)
        {
            throw new InvalidOperationException("A classic install's dialogue view needs more ids than its range holds.");
        }

        _last++;
        return _last;
    }
}
