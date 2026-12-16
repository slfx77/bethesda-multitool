namespace BethesdaMultitool.Core.Formats.VanBuren;

/// <summary>
///     Which animation clip a creature plays while it stands after a map has opened. A clip's name is the creature's
///     model, the posture, the hold, the motion and a number: <c>HumM_Com_2HH_Idle_01</c>.
/// </summary>
/// <remarks>
///     <para>
///         Read in <c>F3.exe</c> on December 15, 2026. A creature spawns in the posture <c>Def</c>. When the build
///         holds no clip of a motion, the game takes the one its table at 0x6F3960 puts in its place, again and again;
///         the last, the unarmed idle of the posture <c>Com</c>, has none, and the creature then keeps the pose its
///         model is stored in. For each motion the game asks for the model's own clip first and then for the clip of
///         the model's name without its last three letters, so all the men (<c>HumMNor</c>, <c>HumMStr</c>) share
///         <c>HumM</c>'s clips.
///     </para>
///     <para>
///         ⚠ Near miss: looking only for the unarmed clip stands a minigun in the stomach of the person who holds it.
///     </para>
/// </remarks>
internal static class VanBurenIdleClip
{
    private const int BuildLetters = 3;

    /// <summary>The clips to look for, in order.</summary>
    /// <param name="model">The creature's model.</param>
    /// <param name="hold">How it holds its weapon.</param>
    /// <returns>The names, as <c>resource.rht</c> lists clips.</returns>
    public static IEnumerable<string> Names(string model, VanBurenWeaponHold hold)
    {
        ArgumentNullException.ThrowIfNull(model);
        foreach (var motion in Motions(hold))
        {
            yield return model + motion;
            if (model.Length > BuildLetters)
            {
                yield return model[..^BuildLetters] + motion;
            }
        }
    }

    private static IEnumerable<string> Motions(VanBurenWeaponHold hold)
    {
        var code = Code(hold);
        yield return $"_Def_{code}_Idle_01";
        yield return $"_Com_{code}_Idle_01";
        if (hold == VanBurenWeaponHold.TwoHandedS)
        {
            yield return "_Com_2HH_Idle_01";
        }

        if (hold is not (VanBurenWeaponHold.Unarmed or VanBurenWeaponHold.OneHanded))
        {
            yield return "_Com_1H_Idle_01";
        }

        if (hold != VanBurenWeaponHold.Unarmed)
        {
            yield return "_Com_Una_Idle_01";
        }
    }

    private static string Code(VanBurenWeaponHold hold)
    {
        return hold switch
        {
            VanBurenWeaponHold.OneHanded => "1H",
            VanBurenWeaponHold.TwoHandedR => "2HR",
            VanBurenWeaponHold.TwoHandedH => "2HH",
            VanBurenWeaponHold.TwoHandedS => "2HS",
            VanBurenWeaponHold.TwoHandedO => "2HO",
            VanBurenWeaponHold.TwoHandedC => "2HC",
            _ => "Una"
        };
    }
}
