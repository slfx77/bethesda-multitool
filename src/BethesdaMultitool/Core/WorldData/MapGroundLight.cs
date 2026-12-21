using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Atmosphere;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.WorldData;

/// <summary>
///     The light the 2D map draws its ground under. <see cref="FromAtmosphere" /> takes one game's sun and ambient at
///     one hour (<see cref="MapDaylightResolver" />) and <see cref="ShadeAt" /> applies the lit branch of the 3D view's
///     terrain shader, <c>AtmosphereLight</c> in terrain_textured.frag.hlsl:
///     <c>max(ambient(N) * AmbientLightScale + SunColor * saturate(N . L), 0)</c>, with the ambient chosen as
///     AtmosphereConstants12.From uploads it (Skyrim's affine DALC rows or Fallout 76's sky term, else the six-face cube
///     when one is uploaded, else the flat weather ambient). It mirrors the 3D view, whose own fidelity items are listed
///     in the invented-effects sweep of December 1 (MW-TERRAIN-LIGHT, TER-DERIVED-NORMALS, PAL-01 among them); it is
///     not an exe read of any game's land lighting. Left out, as the 2D map has no scene to give them: placed lights,
///     sun shadows, distance fog and the image space's HDR stage (its sunlight dimmer and display transform).
///     <para>
///         <see cref="FlatDiagnostic" /> is the same shader's lighting-off branch, <c>0.4 + 0.6 * saturate(N . (0.5,
///         0.5, 1))</c>: a fixed sun no game uses, offered only as a labelled diagnostic.
///     </para>
///     <para>
///         <see cref="WithRelief" /> is the map's Shaded relief (owner request of December 21): the same light on ground
///         whose slopes are <see cref="ReliefSteepness" /> times steeper, so hills stand out over the textures and follow
///         every lighting control. A view aid, off by default; not any game's look.
///     </para>
/// </summary>
internal sealed class MapGroundLight
{
    /// <summary>
    ///     How many times steeper <see cref="WithRelief" /> makes the ground's slopes: the strength of the hill-shade it
    ///     replaces, which took 0.02 per unit of height over two 128-unit vertex steps (0.02 * 256).
    /// </summary>
    internal const float ReliefSteepness = 5.12f;

    private static readonly Vector3 DiagnosticSunDirection = Vector3.Normalize(new Vector3(0.5f, 0.5f, 1f));

    private readonly Vector3 _ambient;
    private readonly AtmosphereState.ResolvedAmbientCube? _ambientCube;
    private readonly SkyrimDirectionalAmbientTransform? _ambientRows;
    private readonly float _ambientScale;
    private readonly float _slopeScale;
    private readonly Vector3 _sunColor;
    private readonly Vector3 _sunToLight;

    private MapGroundLight(BethesdaGame game, float hour, Vector3 sunToLight, Vector3 sunColor, Vector3 ambient,
        float ambientScale, AtmosphereState.ResolvedAmbientCube? ambientCube,
        SkyrimDirectionalAmbientTransform? ambientRows, bool isDiagnosticFlatShade, float slopeScale = 1f)
    {
        Game = game;
        Hour = hour;
        _sunToLight = sunToLight;
        _sunColor = sunColor;
        _ambient = ambient;
        _ambientScale = ambientScale;
        _ambientCube = ambientCube;
        _ambientRows = ambientRows;
        IsDiagnosticFlatShade = isDiagnosticFlatShade;
        _slopeScale = slopeScale;
    }

    /// <summary>
    ///     The 3D terrain shader's lighting-off shade (terrain_textured.frag.hlsl, <c>uSunColorLighting.w &lt; 0.5</c>):
    ///     a fixed sun at (0.5, 0.5, 1) and a grey floor of 0.4. Not any game's light: the map offers it only as a
    ///     diagnostic, labelled so, when its Lighting switch is off.
    /// </summary>
    internal static MapGroundLight FlatDiagnostic { get; } = new(BethesdaGame.Unknown, float.NaN,
        DiagnosticSunDirection, Vector3.Zero, Vector3.Zero, 1f, null, null, true);

    /// <summary>The game whose light this is (Unknown for <see cref="FlatDiagnostic" />).</summary>
    internal BethesdaGame Game { get; }

    /// <summary>The game hour the light was resolved at (NaN for <see cref="FlatDiagnostic" />).</summary>
    internal float Hour { get; }

    /// <summary>Whether this is <see cref="FlatDiagnostic" />, the labelled fixed-sun shade.</summary>
    internal bool IsDiagnosticFlatShade { get; }

    /// <summary>
    ///     The light the 3D view uploads for <paramref name="atmosphere" /> (AtmosphereConstants12.From with lighting on):
    ///     the sun direction and colour, the ambient and its directional form, and the game's ambient scale
    ///     (<see cref="GameProfile.AmbientLightScale" />, the shader's <c>kAmbientScale</c>, 1 when unset). The sun colour
    ///     takes no image-space sunlight scale: that dimmer belongs to the HDR stage the 2D map does not run.
    /// </summary>
    internal static MapGroundLight FromAtmosphere(in AtmosphereState.Resolved atmosphere, BethesdaGame game,
        float hour)
    {
        var cube = AuthoredSkyArchitecture.SelectDirectionalAmbientForUpload(
            game, AuthoredSkyArchitecture.ExplicitOverride, atmosphere.DirectionalAmbient);
        var rows = AuthoredSkyArchitecture.SelectDirectionalAmbientRowsForUpload(
            game, cube, atmosphere.Fallout76SkyAmbient);
        var ambientScale = GameProfiles.For(game).AmbientLightScale;
        return new MapGroundLight(game, hour, atmosphere.SunWorldDirection, atmosphere.SunColor,
            atmosphere.AmbientColor, ambientScale > 0.0001f ? ambientScale : 1f, cube, rows, false);
    }

    /// <summary>
    ///     The same light (sun, ambient, hour, weather, or the flat diagnostic) on slopes <see cref="ReliefSteepness" />
    ///     times steeper: level ground keeps its shade, slopes toward the sun brighten and slopes away darken more.
    /// </summary>
    internal MapGroundLight WithRelief()
    {
        return new MapGroundLight(Game, Hour, _sunToLight, _sunColor, _ambient, _ambientScale, _ambientCube,
            _ambientRows, IsDiagnosticFlatShade, ReliefSteepness);
    }

    /// <summary>
    ///     The light factor (per channel, 0 and up, not clamped above) for a ground normal, +Z up; the caller multiplies
    ///     the albedo and vertex colour by it, as the shader does before its fog and display stages. A zero or
    ///     non-finite normal is taken as +Z.
    /// </summary>
    internal Vector3 ShadeAt(Vector3 normal)
    {
        var lengthSquared = normal.LengthSquared();
        var n = float.IsFinite(lengthSquared) && lengthSquared > 1e-12f
            ? normal / MathF.Sqrt(lengthSquared)
            : Vector3.UnitZ;
        if (!_slopeScale.Equals(1f))
        {
            // The normal of z = f(x, y) is (-dz/dx, -dz/dy, 1): scaling X and Y scales the slope.
            n = Vector3.Normalize(new Vector3(n.X * _slopeScale, n.Y * _slopeScale, n.Z));
        }

        if (IsDiagnosticFlatShade)
        {
            return new Vector3(0.4f + 0.6f * Saturate(Vector3.Dot(n, DiagnosticSunDirection)));
        }

        Vector3 ambient;
        if (_ambientRows is { } rows)
        {
            // uDirectionalAmbientMode.x: dp4 of each packed row against (N, 1).
            var homogeneous = new Vector4(n, 1f);
            ambient = new Vector3(Vector4.Dot(rows.Row0, homogeneous), Vector4.Dot(rows.Row1, homogeneous),
                Vector4.Dot(rows.Row2, homogeneous));
        }
        else if (_ambientCube is { } cube)
        {
            // uAmbientPositiveX.w: the six faces weighted by the squared normal, the face picked by each sign.
            ambient = cube.Evaluate(n);
        }
        else
        {
            ambient = _ambient;
        }

        var shade = ambient * _ambientScale + _sunColor * Saturate(Vector3.Dot(n, _sunToLight));
        return Vector3.Max(shade, Vector3.Zero);
    }

    private static float Saturate(float value)
    {
        return Math.Clamp(value, 0f, 1f);
    }
}
