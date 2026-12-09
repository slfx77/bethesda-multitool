namespace BethesdaMultitool.Core.Worlds.Travels;

/// <summary>What the Original Art walk does after a change of the world viewer's view or of its cover.</summary>
internal enum TravelsCoverAction
{
    /// <summary>Nothing for the walk.</summary>
    None,

    /// <summary>
    ///     Original Art chosen from the solo 2D map, which carried a place: the walk takes the cell under that place (or
    ///     the nearest one a player can stand in), and nothing is recorded (D26: entered from 2D).
    /// </summary>
    EnterFromMap,

    /// <summary>
    ///     Original Art chosen from the solo 2D map, which carried no place (a map the user has not moved, nothing
    ///     selected): the walk keeps its place, or a first walk starts where the scene starts; nothing is recorded.
    /// </summary>
    KeepFromMap,

    /// <summary>
    ///     Original Art chosen while the 3D view was shown, or beside the map ("2D + Original Art", where the map's compass
    ///     marks the 3D camera): the 3D camera is recorded (D26: entered from 3D) and the walk begins at the nearest place
    ///     a player can stand to the 3D eye; with no scene ready to read the eye from, the walk keeps its place in the
    ///     scene shown, or begins where that scene starts.
    /// </summary>
    EnterFromScene,

    /// <summary>
    ///     The cover's change settled after its <c>ModeChanged</c> already moved the walk (<see cref="EnterFromMap" />,
    ///     <see cref="KeepFromMap" />): the walk's pose is applied again, since the host's own focus may have moved the
    ///     camera under the cover since.
    /// </summary>
    Reapply,

    /// <summary>The user left Original Art on the entry it was last seen shown on: the return to 3D (D26).</summary>
    Return,

    /// <summary>
    ///     Original Art went away because another entry opened, or the source closed or reopened: the record of how it was
    ///     entered is dropped and nothing returns (a return would undo the user's choice of entry).
    /// </summary>
    Drop
}

/// <summary>
///     The Stormhold and Dawnstar 3D view's record of the host's Original Art cover (design d20 4.2, 4.3 P0.3, 4.7 and
///     D26, under Shared's cover mode): which change of the host's view or cover moves the Original Art walk, and how.
///     The pane feeds it the host's public state at each event and does what it returns.
/// </summary>
/// <remarks>
///     <para>
///         <b>P0.3</b> classifies at <c>ModeChanged</c> only, where <c>LastSwitchTransfersFocus</c> is fresh (it is stale
///         at <c>EntryChanged</c>): the view solo 3D, the switch solo (the bool true) and the cover shown is Original Art
///         chosen from the solo 2D map. A cover chosen while the 3D view shows raises no <c>ModeChanged</c> at all, and
///         its settled <c>CoverModeChanged</c> sees the same bool, so the record remembers that <c>ModeChanged</c> already
///         handled the change.
///     </para>
///     <para>
///         <b>The record follows the cover</b> (4.7): it names the entry the cover was last seen shown on, set when a
///         cover-on settles and moved on every <c>EntryChanged</c> whose entry the mode offers and that opens in 3D (the
///         host's own condition for keeping the cover). A cover-off that settles on that entry is the user's leaving, by
///         any item ("3D", "2D + 3D" or "2D"), and returns; one that settles on another entry dropped the cover with the
///         entry, and returns nothing. The rule never reads the cover flag at <c>EntryChanged</c>, so it holds whichever
///         way the host orders its keep or clear against that event.
///     </para>
///     <para>Changes that merge into no net change return <see cref="TravelsCoverAction.None" />. Use on one thread.</para>
/// </remarks>
internal sealed class TravelsCoverSwitch
{
    /// <summary>Whether the cover was shown at the last settled change.</summary>
    public bool Shown { get; private set; }

    /// <summary>The entry the cover was last seen shown on, or null.</summary>
    public string? EntryId { get; private set; }

    /// <summary>Whether a <c>ModeChanged</c> already moved the walk for a cover change not settled yet.</summary>
    public bool HandledAtModeChange { get; private set; }

    /// <summary>
    ///     A <c>ModeChanged</c>: Original Art chosen from the solo 2D map (P0.3) returns <see cref="TravelsCoverAction.EnterFromMap" />
    ///     or <see cref="TravelsCoverAction.KeepFromMap" />; every other switch returns <see cref="TravelsCoverAction.None" />.
    /// </summary>
    /// <param name="scene3D">Whether the host's view after the switch is the 3D scene.</param>
    /// <param name="splitView">Whether split view is shown.</param>
    /// <param name="transfersFocus">The host's <c>LastSwitchTransfersFocus</c>: the switch was a solo one.</param>
    /// <param name="coverShown">The host's cover flag.</param>
    /// <param name="placeCarried">Whether the map carries a place (<c>WorldFocusTransfer.FromMapView</c> is not null).</param>
    /// <returns>The action.</returns>
    public TravelsCoverAction ModeChanged(bool scene3D, bool splitView, bool transfersFocus, bool coverShown,
        bool placeCarried)
    {
        if (!scene3D || splitView || !transfersFocus || !coverShown || Shown)
        {
            return TravelsCoverAction.None;
        }

        HandledAtModeChange = true;
        return placeCarried ? TravelsCoverAction.EnterFromMap : TravelsCoverAction.KeepFromMap;
    }

    /// <summary>
    ///     An <c>EntryChanged</c>: the record moves to an entry the mode offers that opens in 3D, where the host keeps a
    ///     shown cover. Never classifies a switch (the host's <c>LastSwitchTransfersFocus</c> is stale here).
    /// </summary>
    /// <param name="entryId">The entry opened, or null when none is open.</param>
    /// <param name="offered">Whether the cover mode offers that entry.</param>
    /// <param name="opensIn3D">Whether the entry opens in the 3D scene.</param>
    public void EntryChanged(string? entryId, bool offered, bool opensIn3D)
    {
        HandledAtModeChange = false;
        if (entryId is not null && offered && opensIn3D)
        {
            EntryId = entryId;
        }
    }

    /// <summary>A settled <c>CoverModeChanged</c>.</summary>
    /// <param name="coverShown">The host's cover flag now.</param>
    /// <param name="entryId">The entry open now, or null.</param>
    /// <param name="closing">Whether the source is closing or reopening (the cover went with it).</param>
    /// <returns>The action.</returns>
    public TravelsCoverAction CoverChanged(bool coverShown, string? entryId, bool closing)
    {
        var handled = HandledAtModeChange;
        HandledAtModeChange = false;
        var wasShown = Shown;
        if (closing)
        {
            Shown = false;
            EntryId = null;
            return wasShown ? TravelsCoverAction.Drop : TravelsCoverAction.None;
        }

        Shown = coverShown;
        if (coverShown == wasShown)
        {
            return TravelsCoverAction.None;
        }

        if (coverShown)
        {
            EntryId = entryId;
            return handled ? TravelsCoverAction.Reapply : TravelsCoverAction.EnterFromScene;
        }

        var left = entryId is not null && string.Equals(EntryId, entryId, StringComparison.Ordinal);
        EntryId = null;
        return left ? TravelsCoverAction.Return : TravelsCoverAction.Drop;
    }
}
