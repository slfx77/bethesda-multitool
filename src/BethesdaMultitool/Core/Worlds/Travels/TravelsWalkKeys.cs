namespace BethesdaMultitool.Core.Worlds.Travels;

/// <summary>
///     The keys of Original Art, the game screen's walk (identifiers keep the old name Faithful): the names of the Windows
///     virtual keys each move takes.
/// </summary>
/// <remarks>
///     The owner's keys (2026-11-30): W forward, S back, A and D a quarter turn left and right, and Shift with A or D a
///     sidestep. The arrows are the games' own keys for the same four moves (TRAVELS-3D S7 1.1, Read: UP forward, DOWN
///     back, LEFT and RIGHT a quarter turn), and Shift with LEFT or RIGHT sidesteps as Shift with A or D does (this
///     app's choice). The games sidestep on their digits 4 and 6 and step on 2 and 8; the digits are not taken (an app
///     choice). Shift changes only the side keys: Shift with W, S, UP or DOWN steps as without it. Q and E are not taken,
///     for the owner's reason, quoted: "I think q and e already have functionality in the NetImmerse / GameBryo /
///     Creation Engine games." This app's reading of it: in its ESM World viewer E climbs and Q descends in Fly, and in
///     walk mode E picks the object at the crosshair and Q picks the previous one again; in the Stormhold and Dawnstar
///     3D view Q and E descend and climb in Fly and do nothing in Walk. The F1 sheet lists the same keys
///     (<see cref="BethesdaMultitool.Core.Ui.KeyboardShortcutRegistry.FaithfulWalkGroup" />). Written from the
///     clean-room specification of the games' walk (TRAVELS-3D S7), itself read from the games' classes with
///     <c>javap</c> as a behavior oracle; nothing is transliterated.
/// </remarks>
internal static class TravelsWalkKeys
{
    /// <summary>The move of a key, or null for a key the walk does not take.</summary>
    /// <param name="keyName">The virtual key's enum name, such as <c>Up</c> or <c>W</c> (ordinal).</param>
    /// <param name="shift">Whether Shift is held: A, D, LEFT and RIGHT then sidestep instead of turning.</param>
    /// <returns>The move, or null.</returns>
    /// <exception cref="ArgumentNullException">The name is null.</exception>
    public static TravelsWalkAction? ActionFor(string keyName, bool shift)
    {
        ArgumentNullException.ThrowIfNull(keyName);
        return keyName switch
        {
            "Up" or "W" => TravelsWalkAction.Forward,
            "Down" or "S" => TravelsWalkAction.Back,
            "Left" or "A" => shift ? TravelsWalkAction.SidestepLeft : TravelsWalkAction.TurnLeft,
            "Right" or "D" => shift ? TravelsWalkAction.SidestepRight : TravelsWalkAction.TurnRight,
            _ => null
        };
    }
}
