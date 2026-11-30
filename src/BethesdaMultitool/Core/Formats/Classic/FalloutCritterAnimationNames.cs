using System.Globalization;
using BethesdaMultitool.Core.Formats.Fallout;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     The words the actor view shows for a Fallout critter's animation codes (bits 16-23 of an art id) and weapon codes
///     (bits 12-15). Warning: the animation NAMES are the community format documentation's (the fodev critter
///     animation list, the documentation <see cref="FalloutFrmFile" /> was clean-roomed from), not read from FALLOUTW.EXE
///     or FALLOUT2.EXE; every label therefore also shows the two letters the game's own <c>art_get_name</c> builds
///     (<see cref="FalloutArtId.TryGetCodeLetters" />, read from both executables), so a wrong name still names the right
///     file. Codes the documentation names no animation for show their number.
/// </summary>
internal static class FalloutCritterAnimationNames
{
    /// <summary>Names of codes 0x00 to 0x13 (the a series and the armed stand and walk).</summary>
    private static readonly string[] Basic =
    [
        "Stand", "Walk", "Jump begin", "Jump end", "Climb ladder", "Fall", "Up stairs right", "Up stairs left",
        "Down stairs right", "Down stairs left", "Pick up", "Use", "Reach up", "Dodge", "Hit from front",
        "Hit from back", "Punch", "Kick", "Throw", "Run"
    ];

    /// <summary>Names of codes 0x14 to 0x23 (the b series, the one CRITTER.DAT splits by direction).</summary>
    private static readonly string[] Falls =
    [
        "Fall back", "Fall front", "Bad landing", "Big hole", "Charred body", "Chunks of flesh", "Dancing autofire",
        "Electrified", "Sliced in half", "Burned to nothing", "Electrified to nothing", "Exploded to nothing",
        "Melted to nothing", "Fire dance", "Fall back, bleeding", "Fall front, bleeding"
    ];

    /// <summary>Names of codes 0x24 to 0x2F (getting up, then the armed series).</summary>
    private static readonly string[] Armed =
    [
        "Prone to standing", "Back to standing", "Take out weapon", "Put away weapon", "Parry", "Thrust", "Swing",
        "Point", "Unpoint", "Fire single", "Fire burst", "Fire continuous"
    ];

    /// <summary>
    ///     The picker label of an animation: its documented name and the file letters, "Walk (ab)"; a code without a
    ///     documented name shows "Animation 0x2A (gh)".
    /// </summary>
    /// <param name="animation">The animation code.</param>
    /// <param name="first">The first file letter.</param>
    /// <param name="second">The second file letter.</param>
    /// <returns>The label.</returns>
    internal static string Label(int animation, char first, char second)
    {
        var name = Name(animation) ??
                   string.Create(CultureInfo.InvariantCulture, $"Animation 0x{animation:X2}");
        return string.Create(CultureInfo.InvariantCulture, $"{name} ({first}{second})");
    }

    /// <summary>
    ///     The documented name of an animation code, or null: 0x30 to 0x3F (the r series) are the b series' final
    ///     pictures, named after them; 0x40 is the called-shot picture.
    /// </summary>
    /// <param name="animation">The animation code.</param>
    /// <returns>The name, or null.</returns>
    internal static string? Name(int animation) => animation switch
    {
        >= 0 and <= 0x13 => Basic[animation],
        >= 0x14 and <= 0x23 => Falls[animation - 0x14],
        >= 0x24 and <= 0x2F => Armed[animation - 0x24],
        >= 0x30 and <= 0x3F => Falls[animation - 0x30] + ", final picture",
        0x40 => "Called shot picture",
        _ => null
    };

    /// <summary>
    ///     The variant label of a weapon code: "Unarmed" for 0, else the code and the letter the game's file names use
    ///     ('c' + code, read: <see cref="FalloutArtId.TryGetCodeLetters" />). The weapon each code stands for is not
    ///     named (the documentation's names are not read from the game).
    /// </summary>
    /// <param name="weapon">The weapon code, 0 to <see cref="FalloutArtId.LastWeaponCode" />.</param>
    /// <returns>The label.</returns>
    internal static string Weapon(int weapon)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(weapon);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(weapon, FalloutArtId.LastWeaponCode);
        return weapon == 0
            ? "Unarmed"
            : string.Create(CultureInfo.InvariantCulture, $"Weapon code {weapon} ({(char)('c' + weapon)})");
    }
}
