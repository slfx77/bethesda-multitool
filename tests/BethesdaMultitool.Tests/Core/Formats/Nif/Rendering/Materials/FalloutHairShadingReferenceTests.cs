using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Materials;

/// <summary>
///     DESIGN-2 test (k): the C# mirror of the SM3002 and SM3003 math (FalloutHairShadingReference). Each case fails
///     on a named near miss: tint * VC.g or a plain 2 * HCLR, a Blinn pow(N.H, 38), a lost -0.05 shift, a tinted or
///     reweighted second lobe, or a missing NormalMap.a or VC.g scale.
/// </summary>
public sealed class FalloutHairShadingReferenceTests
{
    // The AnisoMap bump's radius: smaller than the 0.035 between the two lobe coordinates of this fixture.
    private const float BumpRadius = 0.025f;

    private static readonly Vector3 DoubledHairTint = new(0.6f, 0.4f, 0.2f);
    private static readonly Vector3 Tangent = Vector3.UnitX;
    private static readonly Vector3 Bitangent = Vector3.UnitY;
    private static readonly Vector3 Normal = Vector3.UnitZ;
    private static readonly Vector3 FlatMapNormal = Vector3.UnitZ;
    private static readonly Vector3 Light = Vector3.Normalize(new Vector3(0.6f, 0f, 0.8f));
    private static readonly Vector3 View = Vector3.UnitZ;

    /// <summary>tint = 2 * (VC.g * (HairTint - 0.5) + 0.5) (SM3002.pso:152-154).</summary>
    [Fact]
    public void Tint_IsOneAtGreenZeroAndTheDoubledHairColorAtGreenOne()
    {
        AssertNear(Vector3.One, FalloutHairShadingReference.Tint(DoubledHairTint, 0f));
        AssertNear(DoubledHairTint, FalloutHairShadingReference.Tint(DoubledHairTint, 1f));
        AssertNear(new Vector3(0.8f, 0.7f, 0.6f), FalloutHairShadingReference.Tint(DoubledHairTint, 0.5f));
    }

    /// <summary>albedo = lerp(Base, Layer, Layer.a) * tint (SM3002.pso:155-158, SM3003.pso:249-251).</summary>
    [Fact]
    public void Albedo_LayersByLayerAlphaThenTints()
    {
        var baseSample = new Vector4(0.2f, 0.3f, 0.4f, 0.9f);
        var tint = new Vector3(0.5f, 1f, 2f);

        var covered = FalloutHairShadingReference.Albedo(baseSample, new Vector4(0.8f, 0.6f, 0.1f, 1f), tint);
        AssertNear(new Vector3(0.4f, 0.6f, 0.2f), covered);
        var uncovered = FalloutHairShadingReference.Albedo(baseSample, new Vector4(0.8f, 0.6f, 0.1f, 0f), tint);
        AssertNear(new Vector3(0.1f, 0.3f, 0.8f), uncovered);
    }

    /// <summary>
    ///     At N.H = 1 a Blinn pow(N.H, 38) term is 1; SM3003 has none, so an AnisoMap whose alpha is 0 everywhere gives
    ///     no specular at all.
    /// </summary>
    [Fact]
    public void ZeroAnisoMap_GivesNoSpecularEvenAtNdotHOne()
    {
        var specular = Specular(_ => 0f, Vector3.UnitZ, DoubledHairTint);

        Assert.Equal(Vector3.Zero, specular);
        Assert.Equal(1f, MathF.Pow(Vector3.Dot(Normal, Vector3.Normalize(View + Vector3.UnitZ)), 38f));
    }

    /// <summary>
    ///     An AnisoMap that is 1 only near the shifted normal's coordinate: the tinted lobe reads it, and moving the
    ///     -0.05 shift (c4.x, SM3003.pso:5, 76) to 0 loses it.
    /// </summary>
    [Fact]
    public void ShiftedLobe_ReadsTheShiftedCoordinateAndTheShiftMatters()
    {
        var shifted = LobeCoordinate(FalloutHairShadingReference.ShiftX);
        var softened = LobeCoordinate(0f);
        Assert.True(Vector2.Distance(shifted, softened) > BumpRadius,
            "The fixture's two lobe coordinates must be farther apart than the bump radius.");

        var map = Bump(shifted);
        var specular = Specular(map, Light, DoubledHairTint);
        var lost = Specular(map, Light, DoubledHairTint, shiftX: 0f);

        // Only the tinted lobe sees the bump: (tint * ~1 + 0.7 * 0) * N.L.
        AssertNear(DoubledHairTint * Vector3.Dot(Normal, Light), specular, 1e-4f);
        Assert.Equal(Vector3.Zero, lost);
    }

    /// <summary>The second lobe reads the softened normal, weighs 0.7 (c4.z, SM3003.pso:5, 112), untinted.</summary>
    [Fact]
    public void SecondLobe_IsSevenTenthsAndUntinted()
    {
        var map = Bump(LobeCoordinate(0f));

        var warm = Specular(map, Light, DoubledHairTint);
        var cold = Specular(map, Light, new Vector3(0.1f, 0.2f, 1.9f));

        Assert.Equal(0.7f, FalloutHairShadingReference.SecondLobeWeight);
        AssertNear(new Vector3(0.7f * Vector3.Dot(Normal, Light)), warm, 1e-4f);
        AssertNear(warm, cold, 1e-6f);
    }

    /// <summary>The sum is scaled by NormalMap.a and VC.g at the end (SM3003.pso:247-248).</summary>
    [Fact]
    public void Specular_ScalesWithNormalAlphaAndVertexGreen()
    {
        static float Map(Vector2 uv) => Math.Clamp(0.2f + 0.5f * uv.X + 0.25f * uv.Y, 0f, 1f);

        var full = Specular(Map, Light, DoubledHairTint);
        var scaled = Specular(Map, Light, DoubledHairTint, normalAlpha: 0.5f, vertexGreen: 0.4f);

        Assert.True(full.X > 0.1f);
        AssertNear(full * 0.2f, scaled, 1e-6f);
    }

    /// <summary>A back-lit sun adds nothing: max(L.z, 0) on the geometric normal (SM3003.pso:101-105).</summary>
    [Fact]
    public void BackLitSun_AddsNothing()
    {
        var specular = Specular(_ => 1f, Vector3.Normalize(new Vector3(0.6f, 0f, -0.8f)), DoubledHairTint);

        Assert.Equal(Vector3.Zero, specular);
    }

    /// <summary>The (dot(N', L), dot(N', H)) coordinate of a lobe for the flat map normal, through T, B, N.</summary>
    private static Vector2 LobeCoordinate(float shiftX)
    {
        var soft = FalloutHairShadingReference.SoftenedNormal(FlatMapNormal);
        var lobe = shiftX == 0f ? soft : FalloutHairShadingReference.ShiftedNormal(soft, shiftX);
        var world = lobe.X * Tangent + lobe.Y * Bitangent + lobe.Z * Normal;
        var half = Vector3.Normalize(View + Light);
        return new Vector2(Vector3.Dot(world, Light), Vector3.Dot(world, half));
    }

    /// <summary>An AnisoMap alpha of 1 at <paramref name="center" />, 0 from <see cref="BumpRadius" /> out.</summary>
    private static Func<Vector2, float> Bump(Vector2 center) =>
        uv => MathF.Max(0f, 1f - Vector2.DistanceSquared(uv, center) / (BumpRadius * BumpRadius));

    private static Vector3 Specular(
        Func<Vector2, float> map,
        Vector3 light,
        Vector3 tint,
        float normalAlpha = 1f,
        float vertexGreen = 1f,
        float shiftX = FalloutHairShadingReference.ShiftX) =>
        FalloutHairShadingReference.SunSpecular(FlatMapNormal, Tangent, Bitangent, Normal, light, View, tint,
            Vector3.One, 1f, 1f, 1f, normalAlpha, vertexGreen, map, shiftX);

    private static void AssertNear(Vector3 expected, Vector3 actual, float tolerance = 1e-6f)
    {
        Assert.True(Vector3.Distance(expected, actual) <= tolerance, $"Expected {expected}, got {actual}.");
    }
}
