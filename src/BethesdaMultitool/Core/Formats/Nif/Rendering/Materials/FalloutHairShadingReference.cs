using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;

/// <summary>
///     Pure CPU mirror of the FO3/FNV hair shading in reference.frag.hlsl (TextureState.w -7 and -8): the HairTint, the
///     layered albedo and the SM3003 two-lobe AnisoMap sun specular. It takes plain values and an AnisoMap sampler, so
///     tests check the listing's math here and the WARP probe checks the HLSL against it. The HLSL keeps the same
///     constants and citations; only tests call this type.
/// </summary>
internal static class FalloutHairShadingReference
{
    /// <summary>The softened normal's added (0, 0, 1) after n * 0.5: |c6.yyzw| at SM3003.pso:73 (c6, line 7).</summary>
    internal static readonly Vector3 SoftenBias = new(0f, 0f, 1f);

    /// <summary>The scale on n before the bias: |c6.xxxx| at SM3003.pso:73, normalized at 74-75 and 77.</summary>
    internal const float SoftenScale = 0.5f;

    /// <summary>
    ///     The shift added to the softened normal's x for the tinted lobe: c4.x (SM3003.pso:5) at 76, then 78.
    /// </summary>
    internal const float ShiftX = -0.05f;

    /// <summary>
    ///     The untinted second lobe's weight: c4.z (SM3003.pso:5) at 112 for the sun and 93 for a point light.
    /// </summary>
    internal const float SecondLobeWeight = 0.7f;

    /// <summary>
    ///     tint = 2 * (VC.g * (HairTint - 0.5) + 0.5) = lerp(1, 2 * HairTint, VC.g) (SM3002.pso:152-154,
    ///     SM3003.pso:57-60). <paramref name="doubledHairTint" /> is 2 * HCLR, the shader's vEffectTint.
    /// </summary>
    internal static Vector3 Tint(Vector3 doubledHairTint, float vertexGreen) =>
        Vector3.Lerp(Vector3.One, doubledHairTint, vertexGreen);

    /// <summary>albedo = lerp(Base.rgb, Layer.rgb, Layer.a) * tint (SM3002.pso:155-158, SM3003.pso:249-251).</summary>
    internal static Vector3 Albedo(Vector4 baseSample, Vector4 layerSample, Vector3 tint) =>
        Vector3.Lerp(new Vector3(baseSample.X, baseSample.Y, baseSample.Z),
            new Vector3(layerSample.X, layerSample.Y, layerSample.Z), layerSample.W) * tint;

    /// <summary>Ns = normalize(n * 0.5 + (0, 0, 1)) in tangent space (SM3003.pso:73-75, 77).</summary>
    internal static Vector3 SoftenedNormal(Vector3 tangentNormal) =>
        Vector3.Normalize(tangentNormal * SoftenScale + SoftenBias);

    /// <summary>Nsh = normalize(Ns + (shiftX, 0, 0)) in tangent space (SM3003.pso:76, 78).</summary>
    internal static Vector3 ShiftedNormal(Vector3 softenedNormal, float shiftX = ShiftX) =>
        Vector3.Normalize(softenedNormal + new Vector3(shiftX, 0f, 0f));

    /// <summary>
    ///     The SM3003 sun specular after its end-of-program scales:
    ///     (tint * A(Nsh) + 0.7 * A(Ns)) * sunColor * max(dot(N, L), 0) * sunIntensity (SM3003.pso:101-116), times the
    ///     shadow (SM3015.pso:89-91, 114), the fade standing for LightData[1].w (DESIGN-2 OPEN 3), NormalMap.a and VC.g
    ///     (SM3003.pso:247-248). A(N') = AnisoMap(float2(dot(N', L), dot(N', H))).a. Ns and Nsh go through T, B and N
    ///     without renormalizing, which equals the listing's tangent-space dot products.
    /// </summary>
    /// <param name="tangentNormal">The decoded, normalized tangent-space n (SM3003.pso:68-72).</param>
    /// <param name="tangent">Normalized world tangent.</param>
    /// <param name="bitangent">Normalized world bitangent.</param>
    /// <param name="normal">Normalized world geometric normal.</param>
    /// <param name="light">Normalized world direction to the sun.</param>
    /// <param name="view">Normalized world direction to the eye.</param>
    /// <param name="tint">The HairTint from <see cref="Tint" />.</param>
    /// <param name="sunColor">LightData[0], the sun color.</param>
    /// <param name="sunIntensity">The sun intensity multiplier (uSunDirIntensity.w).</param>
    /// <param name="shadow">The sun shadow factor.</param>
    /// <param name="fade">The specular fade standing for LightData[1].w.</param>
    /// <param name="normalAlpha">NormalMap.a, the specular mask.</param>
    /// <param name="vertexGreen">COLOR0.g.</param>
    /// <param name="anisoMap">The AnisoMap alpha at a (dot(N', L), dot(N', H)) coordinate.</param>
    /// <param name="shiftX">The tinted lobe's shift; only tests change it from <see cref="ShiftX" />.</param>
    /// <returns>The specular added to the lit color, before the per-sample ceiling.</returns>
    internal static Vector3 SunSpecular(
        Vector3 tangentNormal,
        Vector3 tangent,
        Vector3 bitangent,
        Vector3 normal,
        Vector3 light,
        Vector3 view,
        Vector3 tint,
        Vector3 sunColor,
        float sunIntensity,
        float shadow,
        float fade,
        float normalAlpha,
        float vertexGreen,
        Func<Vector2, float> anisoMap,
        float shiftX = ShiftX)
    {
        ArgumentNullException.ThrowIfNull(anisoMap);
        var softT = SoftenedNormal(tangentNormal);
        var shiftT = ShiftedNormal(softT, shiftX);
        var soft = ToWorld(softT, tangent, bitangent, normal);
        var shift = ToWorld(shiftT, tangent, bitangent, normal);
        var half = Vector3.Normalize(view + light);
        var shifted = anisoMap(new Vector2(Vector3.Dot(shift, light), Vector3.Dot(shift, half)));
        var softened = anisoMap(new Vector2(Vector3.Dot(soft, light), Vector3.Dot(soft, half)));
        var lobes = (tint * shifted + new Vector3(SecondLobeWeight * softened)) * sunColor *
                    MathF.Max(Vector3.Dot(normal, light), 0f) * sunIntensity;
        return lobes * (shadow * fade * normalAlpha * vertexGreen);
    }

    private static Vector3 ToWorld(Vector3 tangentSpace, Vector3 tangent, Vector3 bitangent, Vector3 normal) =>
        tangentSpace.X * tangent + tangentSpace.Y * bitangent + tangentSpace.Z * normal;
}
