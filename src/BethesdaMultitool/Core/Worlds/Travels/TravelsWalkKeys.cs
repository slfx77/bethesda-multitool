namespace BethesdaMultitool.Core.Worlds.Travels;

/// <summary>The keys of the Faithful walk: the names of the Windows virtual keys each move takes.</summary>
/// <remarks>
///     The games' own keys (TRAVELS-3D S7 1.1, Read) are the arrows (UP forward, DOWN back, LEFT and RIGHT a quarter
///     turn) and the digits 2, 8 (forward, back), 4 and 6 (the sidesteps). This app takes the arrows, W, A, S and D for
///     the same four moves and Q and E for the two sidesteps, so the digits are not taken (an app choice). The F1 sheet
///     lists the same keys
///     (<see cref="BethesdaMultitool.Core.Ui.KeyboardShortcutRegistry.FaithfulWalkGroup" />). Written from the
///     clean-room specification of the games' walk (TRAVELS-3D S7), itself read from the games' classes with
///     <c>javap</c> as a behavior oracle; nothing is transliterated.
/// </remarks>
internal static class TravelsWalkKeys
{
    /// <summary>The move of a key, or null for a key the walk does not take.</summary>
    /// <param name="keyName">The virtual key's enum name, such as <c>Up</c> or <c>W</c> (ordinal).</param>
    /// <returns>The move, or null.</returns>
    /// <exception cref="ArgumentNullException">The name is null.</exception>
    public static TravelsWalkAction? ActionFor(string keyName)
    {
        ArgumentNullException.ThrowIfNull(keyName);
        return keyName switch
        {
            "Up" or "W" => TravelsWalkAction.Forward,
            "Down" or "S" => TravelsWalkAction.Back,
            "Left" or "A" => TravelsWalkAction.TurnLeft,
            "Right" or "D" => TravelsWalkAction.TurnRight,
            "Q" => TravelsWalkAction.SidestepLeft,
            "E" => TravelsWalkAction.SidestepRight,
            _ => null
        };
    }
}
