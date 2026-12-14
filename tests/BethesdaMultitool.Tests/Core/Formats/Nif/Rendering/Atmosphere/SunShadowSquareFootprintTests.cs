using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Atmosphere;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Atmosphere;

/// <summary>
///     The lateral half of the cascade test is the square the box rasterizes, widened by the anchor lag, in place of
///     the circumscribed circle. These pin what makes that safe: the square admits every point the box draws, also
///     when the box lags by the snap on every axis (checked through the frustum's own inverse, not through the basis
///     under test); it refuses a point beside the box that the circle admits; the circle stays near the up-vector
///     switch; and the volumes stay nested across the ladder.
/// </summary>
public sealed class SunShadowSquareFootprintTests
{
    private const int Resolution = 4096;
    private const float SceneZSpan = 9000f;
    private static readonly float[] Radii = [2048f, 8192f, 32768f, 131072f];
    private static readonly Vector3 Anchor = new(91009.9f, 21443f, 7608.6f);

    public static TheoryData<float, float> Suns => new()
    {
        { 15f, 40f },
        { 33f, 200f },
        { 60f, 110f },
        { 80f, 300f },
        { 88f, 10f },
    };

    private static Vector3 SunToward(float elevationDegrees, float azimuthDegrees)
    {
        var e = elevationDegrees * MathF.PI / 180f;
        var a = azimuthDegrees * MathF.PI / 180f;
        return Vector3.Normalize(new Vector3(MathF.Cos(e) * MathF.Cos(a), MathF.Cos(e) * MathF.Sin(a), MathF.Sin(e)));
    }

    private static Vector3 FromClip(Matrix4x4 inverse, float x, float y, float z)
    {
        var world = Vector4.Transform(new Vector4(x, y, z, 1f), inverse);
        return new Vector3(world.X, world.Y, world.Z) / world.W;
    }

    [Theory]
    [MemberData(nameof(Suns))]
    public void Square_AdmitsEveryPointTheBoxRasterizes(float elevation, float azimuth)
    {
        var sun = SunToward(elevation, azimuth);
        foreach (var radius in Radii)
        {
            var reach = SunShadowMath.CascadeCasterReach(sun, radius, SceneZSpan);
            var frustum = SunShadowMath.BuildLightFrustum(sun, Anchor, Vector3.Zero, radius, Resolution, reach);
            Assert.True(Matrix4x4.Invert(frustum.ViewProj, out var inverse));
            var checkedPoints = 0;
            for (var x = -1f; x <= 1f; x += 0.125f)
            {
                for (var y = -1f; y <= 1f; y += 0.125f)
                {
                    for (var z = 0.0625f; z < 1f; z += 0.125f)
                    {
                        var point = FromClip(inverse, x, y, z);
                        checkedPoints++;
                        // One texel of slack: the frustum's translation is texel-snapped, and the classifier always
                        // runs with at least the snap quantum of slack.
                        Assert.True(
                            SunShadowMath.CascadeContains(
                                point - Anchor, sun, radius, 0f, frustum.TexelWorldSize, reach),
                            $"radius {radius}: the box rasterizes clip ({x}, {y}, {z}) but the test refuses it");
                    }
                }
            }

            Assert.Equal(17 * 17 * 8, checkedPoints);
        }
    }

    [Theory]
    [MemberData(nameof(Suns))]
    public void Square_RefusesAPointBesideTheBox_ThatTheCircleAdmits(float elevation, float azimuth)
    {
        var sun = SunToward(elevation, azimuth);
        var radius = Radii[1];
        var reach = SunShadowMath.CascadeCasterReach(sun, radius, SceneZSpan);
        var frustum = SunShadowMath.BuildLightFrustum(sun, Anchor, Vector3.Zero, radius, Resolution, reach);
        Assert.True(Matrix4x4.Invert(frustum.ViewProj, out var inverse));
        var anchorDepth = Vector4.Transform(new Vector4(Anchor, 1f), frustum.ViewProj).Z;

        // 1.2 radii along the box's own x axis, level with the anchor: inside the circle of sqrt(2) radii.
        var beside = FromClip(inverse, 1.2f, 0f, anchorDepth) - Anchor;
        var lateral = MathF.Sqrt(MathF.Max(beside.LengthSquared() - MathF.Pow(Vector3.Dot(beside, sun), 2f), 0f));
        Assert.InRange(lateral, radius * 1.19f, radius * 1.21f);
        Assert.True(lateral < radius * SunShadowMath.CascadeLateralReachFactor, "the circle must admit this point");

        Assert.False(SunShadowMath.CascadeContains(beside, sun, radius, 0f, 0f, reach),
            "nothing at 1.2 radii beside the box can draw into it");
        Assert.True(SunShadowMath.CascadeContains(beside, sun, radius, radius * 0.25f, 0f, reach),
            "a sphere reaching back into the box must still be admitted");
    }

    /// <summary>
    ///     A replayed published box can sit up to one pose-key quantum away from the classification anchor on EACH
    ///     world axis. Built at every corner of that cube, the box's points must all be admitted.
    /// </summary>
    [Theory]
    [MemberData(nameof(Suns))]
    public void Square_AdmitsEveryPointOfABoxLaggingByTheSnapOnEveryAxis(float elevation, float azimuth)
    {
        var sun = SunToward(elevation, azimuth);
        var basis = SunShadowMath.LateralBasis(sun);
        const float snap = 2048f;
        var radius = Radii[1];
        var reach = SunShadowMath.CascadeCasterReach(sun, radius, SceneZSpan);
        for (var corner = 0; corner < 8; corner++)
        {
            var lag = new Vector3(
                (corner & 1) == 0 ? -1f : 1f, (corner & 2) == 0 ? -1f : 1f, (corner & 4) == 0 ? -1f : 1f) * snap * 0.999f;
            var frustum = SunShadowMath.BuildLightFrustum(sun, Anchor + lag, Vector3.Zero, radius, Resolution, reach);
            Assert.True(Matrix4x4.Invert(frustum.ViewProj, out var inverse));
            for (var x = -1f; x <= 1f; x += 0.125f)
            {
                for (var y = -1f; y <= 1f; y += 0.125f)
                {
                    var point = FromClip(inverse, x, y, 0.5f);
                    Assert.True(
                        SunShadowMath.CascadeContains(
                            point - Anchor, sun, basis, radius, 0f, frustum.TexelWorldSize, snap, reach),
                        $"lag {lag}: the box rasterizes clip ({x}, {y}) but the test refuses it");
                }
            }
        }
    }

    [Fact]
    public void NearTheUpVectorSwitch_TheCircleAloneDecides()
    {
        var horizontal = MathF.Sqrt(1f - SunShadowMath.LightUpVectorSwitch * SunShadowMath.LightUpVectorSwitch);
        var sun = new Vector3(horizontal, 0f, SunShadowMath.LightUpVectorSwitch);
        Assert.False(SunShadowMath.LateralBasis(sun).Square);
        Assert.True(SunShadowMath.LateralBasis(SunToward(60f, 0f)).Square);

        var radius = Radii[0];
        var reach = SunShadowMath.CascadeCasterReach(sun, radius, SceneZSpan);
        var right = Vector3.Normalize(Vector3.Cross(Vector3.UnitZ, sun));
        Assert.True(SunShadowMath.CascadeContains(right * radius * 1.2f, sun, radius, 0f, 0f, reach),
            "inside the switch band the published basis may differ, so the circle must stay");
    }

    [Theory]
    [MemberData(nameof(Suns))]
    public void Volumes_StayNestedAcrossTheLadder(float elevation, float azimuth)
    {
        var sun = SunToward(elevation, azimuth);
        float[] snaps = [512f, 2048f, 8192f, 32768f];
        const float slack = 1024f;
        var reaches = new float[Radii.Length];
        for (var c = 0; c < Radii.Length; c++)
        {
            reaches[c] = SunShadowMath.CascadeCasterReach(sun, Radii[c], SceneZSpan);
        }

        var admittedSomewhere = 0;
        for (var x = -40000f; x <= 40000f; x += 1250f)
        {
            for (var y = -40000f; y <= 40000f; y += 1250f)
            {
                for (var z = -4000f; z <= 12000f; z += 4000f)
                {
                    var delta = new Vector3(x, y, z);
                    var inner = false;
                    for (var c = 0; c < Radii.Length; c++)
                    {
                        var inside = SunShadowMath.CascadeContains(delta, sun, Radii[c], 300f, slack + snaps[c], reaches[c]);
                        Assert.False(inner && !inside, $"{delta} is in cascade {c - 1} but not in cascade {c}");
                        inner |= inside;
                    }

                    admittedSomewhere += inner ? 1 : 0;
                }
            }
        }

        Assert.True(admittedSomewhere > 100, "the sweep must admit points or it proves nothing");
    }
}
