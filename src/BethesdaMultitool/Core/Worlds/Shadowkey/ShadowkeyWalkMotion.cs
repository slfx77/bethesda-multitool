using System.Globalization;
using Slfx77.Multitool.Core.Presentation;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.Shadowkey;

/// <summary>
///     Shadowkey's walk in the Shared camera's terms: 6r51.app's standing eye and nothing else
///     (docs/formats/shadowkey-6r51-script-state-20261028.md section 3, R12).
/// </summary>
/// <remarks>
///     <para>
///         Each camera update (0x1001C9C0) sets +0x226 from vtable +0x238 and copies it to +0x224 when they differ
///         (0x1001D060..0x1001D08C); +0x238 (0x1001F6F0) is the feet height plus world+0x1A for postures 0, 1 and 4, plus
///         world+0x18 for 2 and world+0x1C for 3 (emulated). The base constructor sets posture 1 (0x10000104) and G::Init
///         writes world +0x18 = 450, +0x1A = 650, +0x1C = 128 (0x10068D7C..0x10068DCC), so the standing eye is
///         <see cref="EyeHeight" /> zone units above the feet, for the <c>.ent</c> start and for an arrival alike (the
///         class identity and the constancy of world+0x1A are Inferred). BMT's former eye was Shared's 1.6 m default,
///         819.30237 units.
///     </para>
///     <para>
///         Stated approximation: every other motion value (speeds, jump, gravity, step) stays the Shared default at the
///         document's unit scale; the movement fields at +0x188..+0x194 are read, their meaning is not.
///     </para>
/// </remarks>
internal static class ShadowkeyWalkMotion
{
    /// <summary>The standing eye above the feet: world+0x1A = 650 (posture 1).</summary>
    public const float EyeHeight = 650f;

    /// <summary>The Inspection panel's line for the walk.</summary>
    public static string Summary { get; } = string.Create(CultureInfo.InvariantCulture,
        $"on the shown geometry (no walk rule of 6r51.app has been read); the eye {EyeHeight} above the feet, the game's " +
        $"standing eye (world+0x1A, posture 1, 0x1001F6F0); speeds, jump and gravity are the shared defaults");

    /// <summary>
    ///     The motion options of a Shadowkey scene: the Shared defaults at the document's unit scale with the eye at
    ///     <see cref="EyeHeight" /> document units (within float32 rounding).
    /// </summary>
    /// <param name="document">The scene document (its units give the scale).</param>
    /// <returns>The options.</returns>
    public static CameraMotionOptions Options(WorldSceneDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var scale = WorldSceneCameraPlan.ResolveUnitScale(document);
        return new CameraMotionOptions(ShadowkeyWorldFrame.WorldUp, unitScale: scale, eyeHeight: EyeHeight / scale);
    }
}
