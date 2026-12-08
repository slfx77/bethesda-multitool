using System.Numerics;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Atmosphere;

/// <summary>
///     The up-sun caster reach of the sun-shadow cascades and the sphere a shadow-only caster is classified with, as one
///     per-game rule chosen once from the loaded game (<see cref="For" />), the way the renderer's other per-game rules
///     are chosen. There is no switch: Fallout 4 always takes the sun-height rule, every other game always takes
///     <see cref="Standard" />.
///     <para>
///         <see cref="Standard" /> is today's behaviour, unchanged: <see cref="Reach" /> returns
///         <see cref="SunShadowMath.CascadeCasterReach" /> of the same three inputs, and a shadow-only caster stays a
///         point (radius 0). Every other game therefore fits, classifies and draws exactly as before.
///     </para>
///     <para>
///         The Fallout 4 rule removes the "shadows vanish looking down" loss (owner finding 2026-07-15). The standard
///         reach scales with the scene's Z span and is capped at eight radii, so cascade 0 reaches only about 2,800 units
///         up-sun at a 15 degree sun: the shadow pass clips the upper part of a tall caster that stands farther toward
///         the sun, while a camera looking down sends every visible receiver to cascade 0, which then holds no occluder.
///         A receiver inside a cascade's square box (half-width r) on or below the anchor lies at most
///         <c>r_lat cot e</c> up-sun of it, and a caster top <c>h</c> above the anchor shadows it from <c>h / sin e</c>
///         farther along the light. So the Fallout 4 reach is
///         <c>max(standard, min(H / sin e + r_lat cot e, C))</c>: it covers every caster up to <c>H</c> above the anchor at
///         any pitch, never gives a cascade less than today's reach, and depends on the sun and the radius alone, which
///         the pose key already holds. <c>r_lat</c> is <see cref="SunShadowMath.CascadeLateralReachFactor" /> radii, the
///         circle around the square box, for the reason that constant gives: above the light basis switch
///         (<c>|L.z| &gt;= 0.9</c>) the box turns about the light axis and its corner reaches that far.
///     </para>
///     <para>
///         A shadow-only caster (a frustum-rejected reference inside the caster ring) has no bounds list, so today it is
///         classified as the point at its origin, and its upper part can cast into cascade 0 while its base point lies
///         outside the cascade's circle. The Fallout 4 rule gives it the sphere about that origin that holds its
///         submesh's bounding sphere under any rotation about the origin (the main casters' convention: a sphere about
///         the origin, <c>ReferenceRenderer12</c> main caster bounds).
///     </para>
///     <para>
///         <see cref="Fallout4CasterHeight" /> and <see cref="Fallout4ReachCeiling" /> are BMT's own bounds in classic
///         world units, not numbers read from the game, multiplied by the game's unit scale
///         (<see cref="GameProfiles.HumanScaleFactor" />: 1 for Fallout 4).
///     </para>
/// </summary>
internal sealed class SunShadowCasterReachRule
{
    /// <summary>
    ///     Tallest caster top above the cascade anchor that the Fallout 4 reach covers at any sun height, in classic units
    ///     (10,000 units, about 143 m). Assumed taller than any Fallout 4 caster; a capture's <c>armedSceneZSpan</c>
    ///     telemetry bounds it from above.
    /// </summary>
    public const float Fallout4CasterHeight = 10_000f;

    /// <summary>
    ///     Ceiling of the Fallout 4 sun-height reach, in classic units: the radius of the widest cascade. A sun so low that
    ///     the sun-height term passes it takes the ceiling; the widest cascade's standard reach is larger still and wins
    ///     the max.
    /// </summary>
    public const float Fallout4ReachCeiling = 131_072f;

    // The sun-height term divides by the sine of the sun elevation. Flooring it keeps a horizon sun finite: the quotient
    // passes every ceiling, so the reach takes the ceiling instead of an infinity.
    private const float MinimumSunSine = 1e-6f;

    private readonly float _casterHeight;
    private readonly float _reachCeiling;

    private SunShadowCasterReachRule(bool coversCasterHeight, float unitScale)
    {
        CoversCasterHeight = coversCasterHeight;
        _casterHeight = Fallout4CasterHeight * unitScale;
        _reachCeiling = Fallout4ReachCeiling * unitScale;
    }

    /// <summary>Today's rule, for every game but Fallout 4.</summary>
    public static SunShadowCasterReachRule Standard { get; } = new(coversCasterHeight: false, unitScale: 1f);

    /// <summary>
    ///     True for the Fallout 4 rule: the reach covers casters up to the height bound at every sun height, and
    ///     shadow-only casters are classified by a sphere. False for <see cref="Standard" />.
    /// </summary>
    public bool CoversCasterHeight { get; }

    /// <summary>
    ///     The rule of <paramref name="game" />: the sun-height rule for Fallout 4, <see cref="Standard" /> otherwise.
    /// </summary>
    public static SunShadowCasterReachRule For(BethesdaGame game)
    {
        return game == BethesdaGame.Fallout4
            ? new SunShadowCasterReachRule(coversCasterHeight: true, GameProfiles.HumanScaleFactor(game))
            : Standard;
    }

    /// <summary>
    ///     How far UP-SUN of the cascade anchor the shadow box reaches, for both sides of the cascade contract: the
    ///     frame-end <see cref="SunShadowMath.BuildLightFrustum" /> and the arm-time
    ///     <see cref="SunShadowMath.CascadeContains" /> classification. Both must call it with the same inputs.
    /// </summary>
    /// <param name="sunDirection">Direction TOWARD the light (normalized here, as the standard helper does).</param>
    /// <param name="radius">Cascade radius.</param>
    /// <param name="sceneZSpan">World Z extent of the rendered scene, 0 when unknown.</param>
    public float Reach(Vector3 sunDirection, float radius, float sceneZSpan)
    {
        var standard = SunShadowMath.CascadeCasterReach(sunDirection, radius, sceneZSpan);
        return CoversCasterHeight
            ? MathF.Max(standard, SunHeightReach(sunDirection, radius, _casterHeight, _reachCeiling))
            : standard;
    }

    /// <summary>
    ///     <c>min(casterHeight / sin e + r_lat cot e, reachCeiling)</c> with <c>r_lat</c> =
    ///     <see cref="SunShadowMath.CascadeLateralReachFactor" /> x <paramref name="radius" /> and <c>e</c> the sun's
    ///     elevation: the up-sun distance of the highest occluder whose shadow can land on a receiver in the cascade box.
    ///     Pure arithmetic; the Fallout 4 rule takes the max of it and the standard reach.
    /// </summary>
    public static float SunHeightReach(Vector3 sunDirection, float radius, float casterHeight, float reachCeiling)
    {
        var dir = Vector3.Normalize(sunDirection);
        var vertical = MathF.Abs(dir.Z);
        var horizontal = MathF.Sqrt(MathF.Max(1f - vertical * vertical, 0f));
        var sine = MathF.Max(vertical, MinimumSunSine);
        var lateralLimit = radius * SunShadowMath.CascadeLateralReachFactor;
        var reach = casterHeight / sine + lateralLimit * horizontal / sine;
        return MathF.Min(reach, reachCeiling);
    }

    /// <summary>
    ///     Radius of the sphere about a shadow-only caster's ORIGIN (its instance translation) that the classification
    ///     tests: 0 for <see cref="Standard" />, so those casters stay points exactly as before. For Fallout 4,
    ///     <c>(|localBoundsCenter| + localBoundsRadius)</c> times the instance's largest axis scale: it holds the
    ///     submesh's bounding sphere under any rotation about the origin, which is what physics-lite sway applies.
    /// </summary>
    /// <param name="localBoundsCenter">The submesh's mesh-local bounding-sphere centre (<c>CachedSubmesh12</c>).</param>
    /// <param name="localBoundsRadius">The submesh's mesh-local bounding-sphere radius.</param>
    /// <param name="instance">The shadow-only instance matrix (render-origin relative; only its axes are read).</param>
    public float ShadowOnlyCasterRadius(Vector3 localBoundsCenter, float localBoundsRadius, in Matrix4x4 instance)
    {
        if (!CoversCasterHeight)
        {
            return 0f;
        }

        var scaleX = new Vector3(instance.M11, instance.M12, instance.M13).Length();
        var scaleY = new Vector3(instance.M21, instance.M22, instance.M23).Length();
        var scaleZ = new Vector3(instance.M31, instance.M32, instance.M33).Length();
        var scale = MathF.Max(scaleX, MathF.Max(scaleY, scaleZ));
        var radius = (localBoundsCenter.Length() + MathF.Max(localBoundsRadius, 0f)) * scale;
        // Malformed bounds keep today's point rather than a NaN that CascadeContains would reject from every cascade.
        return float.IsFinite(radius) ? radius : 0f;
    }
}
