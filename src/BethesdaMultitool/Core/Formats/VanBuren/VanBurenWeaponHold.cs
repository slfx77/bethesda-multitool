namespace BethesdaMultitool.Core.Formats.VanBuren;

/// <summary>
///     How a weapon is held, which chooses the animation clips of the person who holds it. The clips' names hold the
///     game's abbreviation; it does not spell out what the last letter of a two-handed hold means.
/// </summary>
internal enum VanBurenWeaponHold
{
    /// <summary><c>Una</c>: bare hands, and weapons of a class the game does not know.</summary>
    Unarmed,

    /// <summary><c>1H</c>: a pistol, a knife, a machete.</summary>
    OneHanded,

    /// <summary><c>2HR</c>.</summary>
    TwoHandedR,

    /// <summary><c>2HH</c>: the minigun and the flamethrower; the only two-handed hold that has clips.</summary>
    TwoHandedH,

    /// <summary><c>2HS</c>: the railgun.</summary>
    TwoHandedS,

    /// <summary><c>2HO</c>.</summary>
    TwoHandedO,

    /// <summary><c>2HC</c>.</summary>
    TwoHandedC
}
