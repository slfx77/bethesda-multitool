using Slfx77.Multitool.Core.Presentation;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.Travels;

/// <summary>
///     The walk of a Stormhold or Dawnstar scene in the Shared camera's terms: the eye derived from the map's art and
///     the Shared defaults for everything else.
/// </summary>
/// <remarks>
///     <para>
///         <b>The eye</b> stands at the height the map's model derives from the install's own wall tile
///         (<c>TravelsSceneArt.EyeHeight</c>: where the top and bottom edges of the faces two and three cells ahead would
///         meet), a derivation from hand-drawn art, not a value of the games.
///     </para>
///     <para>
///         <b>Stated choice.</b> The games have no speed, jump or gravity: a key steps one whole cell or turns a quarter
///         (S5 2.3). Every other motion value is the Shared default at the document's unit scale, so the camera walks
///         freely. Written from the clean-room specification of the games' movement (TRAVELS-3D S5), itself read from
///         the games' classes with <c>javap</c> as a behavior oracle; nothing is transliterated.
///     </para>
/// </remarks>
internal static class TravelsWalkMotion
{
    /// <summary>
    ///     The motion options of a scene: the Shared defaults at the document's unit scale with the eye at
    ///     <paramref name="eyeHeight" /> document units (within float32 rounding).
    /// </summary>
    /// <param name="document">The scene document (its units give the scale).</param>
    /// <param name="eyeHeight">The eye above the floor, in document units.</param>
    /// <returns>The options.</returns>
    /// <exception cref="ArgumentNullException">The document is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The eye height is not positive and finite.</exception>
    public static CameraMotionOptions Options(WorldSceneDocument document, float eyeHeight)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (!float.IsFinite(eyeHeight) || eyeHeight <= 0f)
        {
            throw new ArgumentOutOfRangeException(nameof(eyeHeight), eyeHeight,
                "The eye height is positive and finite.");
        }

        var scale = WorldSceneCameraPlan.ResolveUnitScale(document);
        return new CameraMotionOptions(TravelsWorldFrame.WorldUp, unitScale: scale, eyeHeight: eyeHeight / scale);
    }
}
