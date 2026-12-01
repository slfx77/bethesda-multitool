using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Atmosphere;

/// <summary>
///     New Vegas's directional sun LIGHT vector, which Fallout 3 shares: the direction Lighting30 shades a surface
///     from, which is not the direction of the sun disc.
///     <para>
///         Read in the X360 MemDebug 2010-8-22 build (Sun::Update 0x82475574..0x8247573C, night legs
///         0x824755AC..0x82475610) and in the PC 1.4 runtime image (0x006421D4..0x006422EE, FCHS 0x006422A7):
///         the disc and glare nodes sit at the triangle position (x, fSunYExtreme, |fSunXExtreme| - |x|), but the
///         sun light's local rotation row 0 is normalize(-x, fSunYExtreme, fSunZExtreme), so its world direction
///         m_kWorldDir is that vector. Lighting30Shader::SetupGeometryConstants_Lights then NEGATES the direction
///         and moves it into the geometry's model space before the pixel shader reads it as PSLightDir c18 (X360
///         fneg 0x82AAD1BC/C4/C8, D3DXVec3TransformNormal 0x82AAD1E4, D3DXVec3Normalize 0x82AAD1F0; PC FCHS
///         0x00BBC3A9/B8/C6 in the loop that starts at 0x00BBC39C over 0x01201C90 + 32i, then 0x00EE6DF2,
///         0x00EE6DEC and 0x004A0C10). In world space a surface is therefore lit FROM
///         L = normalize(x, -fSunYExtreme, -fSunZExtreme), which is normalize(x, 100, 100) under FalloutNV.esm's
///         GMSTs 800 / -100 / -100.
///     </para>
///     <para>
///         Live control: Jacobstown.dmp's Lighting30 block holds PSLightDir[0] = (0.512374, 0.607237, 0.607237),
///         exactly -m_kWorldDir for an unrotated geometry, and a float32 model of Sun::Update reproduces both April
///         dumps' m_kWorldDir within 2.5e-8 (FNV-DAYLIGHT verifier, C18 to C20 CONFIRMED). Near miss: the sun
///         disc's normalized direction, BMT's former light, misses the live vector by 1.76 and 1.59.
///     </para>
///     <para>
///         The night legs run x from -fSunXExtreme back to +fSunXExtreme through the same code (Read), so the
///         vector is defined at every hour. Its night parameter is BMT's linear wrap of
///         <see cref="SkySunProfile.ComputeTrianglePosition" /> (Inferred, approximation A-7), and that the sun
///         light stays in a Lighting30 draw's slot 0 at night is Inferred: no dump runs at night (O-7).
///     </para>
///     <para>
///         Fallout 3 (FO3-SUN, read in Fallout3_PC.exe 1.7.0.4, base 0x400000): Sun::Update 0x6C92D0 builds the same
///         vector, v = normalize(-x, fSunYExtreme, fSunZExtreme) (sign flip xorps 0x6C9A71, normalize call 0x6C9AB8
///         to 0x5969C0), as column 0 of the light's local rotation, which NiDirectionalLight::UpdateWorldData
///         0xCA73C0 copies into m_kWorldDir; the disc and glare nodes take (x, fSunYExtreme, |X| - |x|). The
///         Lighting30 lights setup 0xBDA820 negates each component (xorps 0xBDAABC, 0xBDAACA, 0xBDAADD), then calls
///         D3DXVec3TransformNormal 0xBDAAE7 and D3DXVec3Normalize 0xBDAAF6 and normalizes once more inline. Its
///         night legs are read too (0x6C99E0..0x6C9A42): x = (2 (h - e) / (24 - (e - b)) - 1) X after the day leg
///         and (2 (24 - e + h) / (24 - (e - b)) - 1) X before it, where b and e are the day leg's ends (the climate
///         midpoints -+ fSunAlphaTransTime / 2) and X is fSunXExtreme: the linear wrap above.
///     </para>
/// </summary>
internal static class FalloutNewVegasSunLight
{
    /// <summary>
    ///     Evaluates L, the unit vector from a surface toward the directional sun light of New Vegas and Fallout 3
    ///     (+Z up, the engine's world frame: X east, Y north).
    /// </summary>
    /// <param name="hour">Game hour; wrapped into [0, 24).</param>
    /// <param name="climate">The climate windows, already normalized by the caller.</param>
    /// <param name="sunXExtreme">fSunXExtreme (the triangle's horizontal extreme).</param>
    /// <param name="sunYExtreme">fSunYExtreme.</param>
    /// <param name="sunZExtreme">fSunZExtreme, read only by the light vector (the disc has no Z term).</param>
    /// <param name="alphaTransitionHours">fSunAlphaTransTime, which pads the day leg around the window midpoints.</param>
    /// <returns>The unit light vector, or <see cref="Vector3.UnitZ" /> for a degenerate vector.</returns>
    public static Vector3 Direction(
        float hour,
        AtmosphereState.ClimateTiming climate,
        float sunXExtreme,
        float sunYExtreme,
        float sunZExtreme,
        float alphaTransitionHours)
    {
        var position = SkySunProfile.ComputeTrianglePosition(
            hour,
            climate.SunriseBeginHour,
            climate.SunriseEndHour,
            climate.SunsetBeginHour,
            climate.SunsetEndHour,
            sunXExtreme,
            sunYExtreme,
            alphaTransitionHours);
        var light = new Vector3(position.X, -sunYExtreme, -sunZExtreme);
        return light.LengthSquared() > 1e-6f ? Vector3.Normalize(light) : Vector3.UnitZ;
    }
}
