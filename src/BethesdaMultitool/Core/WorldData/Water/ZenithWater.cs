using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Atmosphere;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Water;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.WorldData.Water;

/// <summary>
///     One water pixel seen straight down: <c>final = Premultiplied + ground * GroundTransmission</c>, per channel,
///     with the ground colour in the same space the game's colours are in (byte / 255, no sRGB decode).
/// </summary>
public readonly record struct ZenithWaterPixel(Vector3 Premultiplied, Vector3 GroundTransmission)
{
    /// <summary>The water composited over <paramref name="ground" />.</summary>
    public Vector3 Over(Vector3 ground)
    {
        return Premultiplied + ground * GroundTransmission;
    }
}

/// <summary>
///     The light and sky one zenith water pixel sees, as the 3D water shaders receive them from the atmosphere
///     constant buffer (AtmosphereConstants12.From).
/// </summary>
/// <param name="SunToLight">Direction from the surface toward the sun (+Z up); normalised here, as the shaders do.</param>
/// <param name="SunColor">The sun colour with the sunlight scale folded in (uSunColorLighting.rgb).</param>
/// <param name="SunIntensity">The sun's visibility, 0 below the horizon to 1 (uSunDirIntensity.w).</param>
/// <param name="Ambient">The ambient colour (uAmbientColor.rgb).</param>
/// <param name="SkyZenith">The sky's colour straight up (uSkyTopSkyEnabled.rgb, AtmosphereState's SkyTopColor).</param>
/// <param name="SkyEnabled">Whether a sky is drawn; without one the reflection is the WATR's own colour.</param>
/// <param name="Lit">Whether the view is lit; the sun's specular is drawn only then.</param>
public readonly record struct ZenithSky(
    Vector3 SunToLight,
    Vector3 SunColor,
    float SunIntensity,
    Vector3 Ambient,
    Vector3 SkyZenith,
    bool SkyEnabled,
    bool Lit)
{
    /// <summary>
    ///     The values AtmosphereConstants12.From uploads for <paramref name="atmosphere" /> (AtmosphereState.Resolve
    ///     at the chosen hour with the real weather and climate).
    /// </summary>
    public static ZenithSky FromAtmosphere(in AtmosphereState.Resolved atmosphere, float sunlightScale,
        bool skyEnabled, bool lit)
    {
        return new ZenithSky(atmosphere.SunWorldDirection, atmosphere.SunColor * sunlightScale,
            atmosphere.SunIntensity, atmosphere.AmbientColor, atmosphere.SkyTopColor, skyEnabled, lit);
    }
}

/// <summary>
///     Water seen straight down, ported from BMT's 3D water shaders with the view vector, the reflected vector and a
///     flat normal all +Z (map-0.md section 0: a flat normal gives the area mean of the body and Fresnel terms; Fallout 3
///     and New Vegas take their ripples too, <see cref="FalloutRippleMap" />) and
///     the depth d = water height minus the drawn ground under the pixel (the slant and vertical columns are equal
///     straight down). Owner decision of December 2: water seen from above follows each game's default settings,
///     reflections on, so the reflection is the sky's zenith colour at the chosen hour, plus the sun's specular when
///     the view is lit. Scene distance fog is left out (it is not the water's colour). A bare line number cites the
///     shader the method ports (water_oblivion.frag.hlsl in <see cref="Oblivion" />, water_fnv.frag.hlsl for the
///     Fallout and Skyrim code); "hlsli" lines cite water_skyrim_optics.hlsli.
///     <para>
///         d may be <see cref="float.PositiveInfinity" /> for water with no ground drawn under it (a hidden quadrant,
///         a cell without land): the 3D shaders then read the far plane, which every lane below saturates as deep.
///     </para>
/// </summary>
public static class ZenithWater
{
    /// <summary>
    ///     Whether the water of <paramref name="game" /> is read well enough to draw. Owner decision of December 2:
    ///     Fallout 4, Fallout 76 and Starfield draw no water in the 2D map until their water is read from the
    ///     executables.
    /// </summary>
    public static bool IsRead(BethesdaGame game)
    {
        return game is BethesdaGame.Morrowind or BethesdaGame.Oblivion or BethesdaGame.Fallout3 or
            BethesdaGame.FalloutNewVegas or BethesdaGame.Skyrim;
    }

    /// <summary>The reason the map shows where the water would be; null when <see cref="IsRead" /> is true.</summary>
    public static string? NotReadReason(BethesdaGame game)
    {
        return game switch
        {
            _ when IsRead(game) => null,
            BethesdaGame.Fallout4 => NotReadText("Fallout 4"),
            BethesdaGame.Fallout76 => NotReadText("Fallout 76"),
            BethesdaGame.Starfield => NotReadText("Starfield"),
            _ => "Water not drawn: no water is read for this game."
        };
    }

    /// <summary>
    ///     Oblivion, Fallout 3, New Vegas and Skyrim from their WATR. False for Morrowind (its sea needs a frame
    ///     texel: <see cref="Morrowind" />) and every game <see cref="IsRead" /> refuses.
    /// </summary>
    public static bool TryForGame(BethesdaGame game, float depth, WaterAppearance water, in ZenithSky sky,
        out ZenithWaterPixel pixel, Vector3 ripple = default)
    {
        ArgumentNullException.ThrowIfNull(water);
        switch (game)
        {
            case BethesdaGame.Oblivion:
                pixel = Oblivion(depth, water, sky);
                return true;
            case BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas:
                pixel = FalloutClassic(depth, water, sky, ripple);
                return true;
            case BethesdaGame.Skyrim:
                pixel = Skyrim(depth, water, sky);
                return true;
            default:
                pixel = default;
                return false;
        }
    }

    /// <summary>
    ///     Morrowind's plain sea: the frame texel times the plane's vertex light (NiTexturingProperty apply mode 2 at
    ///     0x51e59c, taken to be MODULATE from the Gamebryo enum), blended SRCALPHA / INVSRCALPHA (0x51d790) at the
    ///     texel's alpha times the material alpha (World Alpha, written by 0x421100; the material slot is inferred,
    ///     map-0.md section 1). Owner decision of December 2: the 2D sea uses World Alpha. No depth term and no
    ///     reflection on the plain path.
    /// </summary>
    public static ZenithWaterPixel Morrowind(Vector3 frameTexel, float frameTexelAlpha, Vector3 planeLight,
        float worldAlpha)
    {
        var alpha = Saturate(frameTexelAlpha * worldAlpha);
        return new ZenithWaterPixel(alpha * frameTexel * planeLight, new Vector3(1f - alpha));
    }

    /// <summary>
    ///     The light on Morrowind's sea plane (normal +Z, material ambient and diffuse white, no vertex colours: 0x51d470,
    ///     0x51e6c1, water/NOTES.md 2.1): BMT's 3D form, <c>saturate(ambient + sun * saturate(sunDir.z))</c>
    ///     (water_morrowind.frag.hlsl:107-113), which that shader labels a stand-in: which lights reach the Water Node
    ///     is not read. Unlit, the texel is drawn as it is, as the 3D shader's unlit branch does.
    /// </summary>
    public static Vector3 MorrowindPlaneLight(in ZenithSky sky)
    {
        if (!sky.Lit)
        {
            return Vector3.One;
        }

        return Saturate(sky.Ambient + sky.SunColor * Saturate(Direction(sky.SunToLight).Z));
    }

    /// <summary>
    ///     Oblivion WATER000 family. With a sky and a reflective WATR (FNAM bit 1) it is the WATER007 arm with the
    ///     mirrored scene straight up, the sky's zenith (:216-231); without, the RT-free WATER003/013 arm
    ///     (:232-241). <paramref name="detailTexel" /> is the WATR TNAM DetailMap texel at the pixel, if any
    ///     (:243-269). The shore alpha uses the ini depth range 125 (:271-291).
    /// </summary>
    public static ZenithWaterPixel Oblivion(float depth, WaterAppearance water, in ZenithSky sky,
        Vector3? detailTexel = null)
    {
        ArgumentNullException.ThrowIfNull(water);
        var surface = water.Surface;
        var shallow = Color(water.Shallow);
        var reflection = Color(water.Reflection);
        var fresnel = Saturate(surface.FresnelAmount); // F at N.V = 1 is F0 (:36, :190)
        var reflectivity = Saturate(surface.ReflectivityAmount); // :37
        var body = shallow; // lerp(Deep, Shallow, N.V) at N.V = 1 (:184)
        var specular = SunSpecular(sky, surface.SunPower, Saturate(sky.SunIntensity * 100f)); // :25, :229, :239

        Vector3 color;
        if (sky.SkyEnabled && water.IsReflective)
        {
            var reflected = Vector3.Lerp(reflection, sky.SkyZenith, reflectivity); // :225
            color = Vector3.Lerp(body, reflected, fresnel) + specular; // :226-230, unsaturated
        }
        else
        {
            color = body + fresnel * reflectivity * Vector3.Lerp(body, reflection, 1f - reflectivity); // :234
            color = Saturate(color + specular); // :240
        }

        if (detailTexel is { } detail && surface.TextureBlend != 0f)
        {
            color = Vector3.Lerp(color, detail, surface.TextureBlend); // :268, distance term 1 straight down
        }

        var depthFraction = Saturate(MathF.Max(depth, 0f) / 125f); // :288
        var alphaBase = Lerp(0.25f, MathF.Max(surface.Opacity, fresnel), depthFraction); // :197, :289
        var shore = Saturate(1f - (depthFraction - 0.2f) * 2.857143f); // :290
        var alpha = Saturate(alphaBase * (1f - shore * shore * shore)); // :291
        return new ZenithWaterPixel(alpha * color, new Vector3(1f - alpha));
    }

    /// <summary>
    ///     Fallout 3 and New Vegas, water_fnv.frag.hlsl on its depth path. With a sky the reflection is WATER000's
    ///     <c>lerp(ReflectionColor, sky zenith, Reflectivity) * max(0.1 * ReflectionHDRMult, 1)</c> (:253-274, the
    ///     multiplier the 3D shader leaves out); without, WATER003's bare ReflectionColor (:269-274).
    ///     <paramref name="ripple" /> is the noise tile's stored normal (<see cref="FalloutRippleMap" />), zero for flat
    ///     water: scaled by the depth feather and added to +Z it tilts the normal the body light, the Fresnel term and
    ///     the glints take. The reflected sky stays the zenith's: a ripple moves a parallel view's sky lookup by under a
    ///     twentieth of a radian (water_common.hlsli, SampleSkyReflection).
    /// </summary>
    public static ZenithWaterPixel FalloutClassic(float depth, WaterAppearance water, in ZenithSky sky,
        Vector3 ripple = default)
    {
        ArgumentNullException.ThrowIfNull(water);
        var hdrScale = MathF.Max(0.1f * water.Surface.ReflectionHdrMult, 1f);
        return FalloutClassicCore(depth, water, sky, hdrScale, ripple);
    }

    /// <summary>
    ///     Skyrim, water_fnv.frag.hlsl compiled with SKYRIM_OPAQUE_REFRACTION: with the WATR's recovered optics
    ///     (SkyrimWaterOptics) the unlit body and fog weight of water_skyrim_optics.hlsli; without them, the same
    ///     shader's Fallout path over Skyrim's own fields, as the 3D view runs it (map-0.md section 4).
    /// </summary>
    public static ZenithWaterPixel Skyrim(float depth, WaterAppearance water, in ZenithSky sky)
    {
        ArgumentNullException.ThrowIfNull(water);
        // The 3D view's own projection of the optics (far, span with an epsilon for an exact zero alone, power, and
        // DepthControl); disabled when the WATR carries no finite optics.
        var optics = SkyrimWaterOpticsConstants.Project(BethesdaGame.Skyrim, true, water.SkyrimOptics);
        if (!optics.IsEnabled)
        {
            return FalloutClassicCore(depth, water, sky, 1f, Vector3.Zero);
        }

        var surface = water.Surface;
        var d = MathF.Max(depth, 0f);
        var far = optics.Fog.X;
        var depthFraction = Saturate(d / far); // SkyrimSlantDepthFraction; slant = vertical straight down
        var body = Vector3.Lerp(Color(water.Shallow), Color(water.Deep), depthFraction); // :245-248, unlit
        // hlsli:32-37: Fog.Y is the span, Fog.Z the power.
        var fogWeight = 1f - MathF.Pow(Saturate(far * (1f - depthFraction) / optics.Fog.Y), optics.Fog.Z);
        // The Fresnel gate stays the Fallout lane over the WATR's FogNear/FogFar (:107-108, :149-150, :280-281).
        var fogFar = MathF.Max(surface.FogFar, surface.FogNear + 1f);
        var fresneled = Saturate(Saturate(surface.FresnelAmount) * Saturate(d / fogFar));
        var reflection = Reflection(water, sky, 1f);
        // DepthControl.Specular scales the specular by 1 + DC.w * (depth fraction - 1) (hlsli:19-24, :287-289).
        var specular = FalloutSpecular(sky, surface.Shininess, Vector3.UnitZ) *
                       (1f + optics.DepthControl.W * (depthFraction - 1f));
        return Composite(body, reflection, specular, fresneled, fogWeight);
    }

    private static ZenithWaterPixel FalloutClassicCore(float depth, WaterAppearance water, in ZenithSky sky,
        float hdrScale, Vector3 ripple)
    {
        var surface = water.Surface;
        var d = MathF.Max(depth, 0f);
        var fogNear = surface.FogNear; // :107
        var fogFar = MathF.Max(surface.FogFar, fogNear + 1f); // :108
        var columns = d / fogFar; // D, :149
        var lane = Saturate(columns); // corrD with noiseFade 1 straight down, :150
        var start = surface.DepthFalloffStart; // :151-152
        var end = surface.DepthFalloffEnd;
        if (end <= start)
        {
            start = -1f; // engine sentinel, :153-158
            end = 0f;
        }

        var depthT = Saturate((columns - start) / (end - start)); // :159
        var sun = Direction(sky.SunToLight);
        var normal = Vector3.Normalize(ripple * depthT + Vector3.UnitZ); // n3 = pert * depthT + (0, 0, 1)
        // Body light: WATER003's key direction with SunDir.y scaled by four (:243), against N (:244).
        var bodyLight = Direction(new Vector3(sun.X, 4f * sun.Y, sun.Z));
        var body = Vector3.Lerp(Color(water.Shallow), Color(water.Deep), lane) *
                   Saturate(Vector3.Dot(normal, bodyLight)); // :242-244
        var reflection = Reflection(water, sky, hdrScale);
        var f0 = Saturate(surface.FresnelAmount);
        var fresneled = Saturate((f0 + (1f - f0) * MathF.Pow(1f - Saturate(normal.Z), 5f)) * lane); // :280-281
        var specular = FalloutSpecular(sky, surface.Shininess, normal);
        var aboveFog = 1f - Saturate(fogFar * (1f - lane) / MathF.Max(fogFar - fogNear, 1e-3f)); // :301
        var fogWeight = Saturate(depthT * aboveFog * Saturate(surface.AboveWaterFogAmount)); // :302
        if (fogFar - fogNear <= 1f)
        {
            fogWeight = Saturate(depthT * Saturate(surface.Opacity)); // degenerate fog range, :312-315
        }

        return Composite(body, reflection, specular, fresneled, fogWeight);
    }

    // alpha = 1 - (1 - Fe)(1 - W) and P = (1 - Fe) W body + Fe refl + spec (:342-343). The shader outputs
    // P / max(alpha, 1e-4) at alpha (:381; Skyrim lerps its snapshot by the same alpha, :378-379).
    private static ZenithWaterPixel Composite(Vector3 body, Vector3 reflection, Vector3 specular, float fresneled,
        float fogWeight)
    {
        var alpha = Saturate(1f - (1f - fresneled) * (1f - fogWeight));
        var premultiplied = (1f - fresneled) * fogWeight * body + fresneled * reflection + specular;
        return new ZenithWaterPixel(premultiplied * (alpha / MathF.Max(alpha, 1e-4f)), new Vector3(1f - alpha));
    }

    // With a sky: lerp(ReflectionColor, sky zenith, Reflectivity) (:271-273) times the WATER000 HDR factor;
    // without: the bare ReflectionColor (:274).
    private static Vector3 Reflection(WaterAppearance water, in ZenithSky sky, float hdrScale)
    {
        var authored = Color(water.Reflection);
        return sky.SkyEnabled
            ? Vector3.Lerp(authored, sky.SkyZenith, Saturate(water.Surface.ReflectivityAmount)) * hdrScale
            : authored;
    }

    // Sun glint plus the fixed sky glint, times the sun colour and max(SunIntensity, 0) (:50, :67, :284-286);
    // R = reflect(-V, N) with V = +Z: +Z over flat water, so dot(R, sunDir) is then the sun's height.
    private static Vector3 FalloutSpecular(in ZenithSky sky, float shininess, Vector3 normal)
    {
        if (!sky.Lit)
        {
            return Vector3.Zero;
        }

        var reflected = 2f * normal.Z * normal - Vector3.UnitZ;
        var sun = MathF.Pow(Saturate(Vector3.Dot(reflected, Direction(sky.SunToLight))), MathF.Max(shininess, 1f));
        var glint = MathF.Pow(Saturate(-0.57f * normal.X + 0.82f * normal.Z), 100f);
        return (sun + glint) * sky.SunColor * MathF.Max(sky.SunIntensity, 0f);
    }

    // pow(saturate(dot(R, sunDir)), max(power, 1)) * sunColor * gate (Oblivion :229, :239).
    private static Vector3 SunSpecular(in ZenithSky sky, float power, float gate)
    {
        if (!sky.Lit)
        {
            return Vector3.Zero;
        }

        var sun = MathF.Pow(Saturate(Direction(sky.SunToLight).Z), MathF.Max(power, 1f));
        return sun * sky.SunColor * gate;
    }

    private static string NotReadText(string gameName)
    {
        return $"Water not drawn: {gameName}'s water has not been read from the game's executable yet.";
    }

    // DNAM/DATA bytes reach the shaders as byte / 255 with no sRGB decode (WaterRenderer12.cs:3616-3620).
    private static Vector3 Color((byte R, byte G, byte B) color)
    {
        return new Vector3(color.R, color.G, color.B) / 255f;
    }

    // normalize(), with a zero vector (no light direction) kept zero rather than NaN.
    private static Vector3 Direction(Vector3 v)
    {
        var lengthSquared = v.LengthSquared();
        return lengthSquared > 0f && float.IsFinite(lengthSquared) ? v / MathF.Sqrt(lengthSquared) : Vector3.Zero;
    }

    private static float Lerp(float a, float b, float t)
    {
        return a + (b - a) * t;
    }

    private static float Saturate(float value)
    {
        return Math.Clamp(value, 0f, 1f);
    }

    private static Vector3 Saturate(Vector3 value)
    {
        return Vector3.Clamp(value, Vector3.Zero, Vector3.One);
    }
}
