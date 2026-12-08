using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Atmosphere;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Atmosphere;

/// <summary>
///     The invariant behind the Fallout 4 caster reach: tilting the camera from level to straight down must not drop a
///     sun shadow (owner finding 2026-07-15, "shadows vanish looking down").
///     <para>
///         The harness is the parked design's model scene (FO4-SHADOWS <c>design/m_cascades.py</c>, revision 2 test 3)
///         driven through the real <see cref="SunShadowMath.BuildLightFrustum" /> and
///         <see cref="SunShadowMath.CascadeContains" /> and the rule under test: camera (0, 0, 500) over flat ground,
///         facing the sun's azimuth (+Y), vertical field of view 75 degrees, aspect 16:9, near plane 16; pitch 0 to -89
///         in 1 degree steps; suns 60 and 15 degrees high; a 400 pole and a 4,000 tower whose base stands 2,000 (pole and
///         tower), 4,000 and 8,000 (tower) up-sun of the view centre. Each visible ground receiver on the caster's
///         shadow line takes the cascade the shader picks (<c>shadow_sampling.hlsli</c> <c>ShadowFactor</c>: the first
///         cascade whose box holds it with a 2.5 texel border and 0 &lt; z &lt; 1; every cascade enabled, as terrain
///         casts into each). Its shadow is drawn only when the caster was classified into that cascade or a finer one
///         (<c>ReferenceRenderer12.ClassifyCascade</c>, prefix submission) and the caster's face toward the receiver,
///         where the light ray enters it, lies inside that cascade's depth range (the shadow pass clips depth).
///     </para>
///     <para>
///         The anchor, the scene span and the caster's role are App and <c>WINDOWS_GUI</c> code the platform-neutral test
///         project cannot reach, so they are re-implemented here as named helpers, each naming the line it mirrors. A
///         float32 Python port of this harness (Emulated, Foundation staging, November 30) found, for the Fallout 4 rule,
///         0 lost of 453 / 6,318 / 4,380 / 3,868 samples at sun 60 and of 3,460 / 9,178 / 12,777 / 19,213 at sun 15,
///         and for today's rule 0 / 7 / 38 / 0 and 553 / 1,970 / 9,515 / 10,324 lost. This port need not reproduce
///         those counts exactly: the Fallout 4 rule is pinned at 0 with at least 100 samples per caster and sun, and the
///         control at the floors the design set (at least 300 for the pole at sun 15, at least 1 for the tower at 2,000
///         at sun 60), so a harness that sees nothing fails.
///     </para>
/// </summary>
public sealed class Fallout4SunShadowReachSweepTests
{
    private const float CameraHeight = 500f;
    private const float VerticalFovDegrees = 75f;
    private const float Aspect = 16f / 9f;
    private const float NearPlane = 16f; // CameraState.DefaultNearPlane
    private const int Resolution = 4096;
    private const float ReceiverStep = 25f;
    private const float ReceiverStart = 10f;

    // ReferenceRenderer12: SortBatchInstancesByCascade's slack (CullPositionSlack x 1.7321) plus each cascade's snap.
    private const float ClassificationSlack = 512f * 1.7321f;

    // ReferenceRenderer12 TestCandidate: FrustumCullMargin, the tolerant cull's 4 degree widening, its frustum slack
    // (CullPositionSlack x 1.7321) and drift slack (CullPositionSlack); the shadow-only rings (ShadowCasterRingRadius
    // 8192, the landmark band up to ShadowCasterFarRingCap 32768 for SmallPropLodRadius 96 and above).
    private const float FrustumCullMargin = 512f;
    private const float CullWidenRadians = 4f * MathF.PI / 180f;
    private const float CullFrustumSlack = 512f * 1.7321f;
    private const float CullDriftSlack = 512f;
    private const float NearCasterRing = 8192f;
    private const float FarCasterRing = 32768f;
    private const float LandmarkRadius = 96f;

    private const string Pole2000 = "pole 400 at 2000";
    private const string Tower2000 = "tower 4000 at 2000";
    private const string Tower4000 = "tower 4000 at 4000";
    private const string Tower8000 = "tower 4000 at 8000";

    private static readonly Vector3 Camera = new(0f, 0f, CameraHeight);

    // WorldView3DControl.Frame.cs ShadowCascadeRadii and ShadowCascadeSnap (Fallout 4 uses the classic unit).
    private static readonly float[] Radii = [2048f, 8192f, 32768f, 131072f];
    private static readonly float[] Snaps = [512f, 2048f, 8192f, 32768f];

    private static readonly float TanHalfVertical = MathF.Tan(VerticalFovDegrees * 0.5f * MathF.PI / 180f);
    private static readonly float TanHalfHorizontal = TanHalfVertical * Aspect;

    private static readonly Dictionary<string, Caster> Casters = new(StringComparer.Ordinal)
    {
        [Pole2000] = new Caster(400f, 20f, 2000f),
        [Tower2000] = new Caster(4000f, 200f, 2000f),
        [Tower4000] = new Caster(4000f, 200f, 4000f),
        [Tower8000] = new Caster(4000f, 200f, 8000f),
    };

    [Theory]
    [InlineData(60f, Pole2000)]
    [InlineData(60f, Tower2000)]
    [InlineData(60f, Tower4000)]
    [InlineData(60f, Tower8000)]
    [InlineData(15f, Pole2000)]
    [InlineData(15f, Tower2000)]
    [InlineData(15f, Tower4000)]
    [InlineData(15f, Tower8000)]
    public void Fallout4Rule_KeepsEveryShadowSample_FromLevelToStraightDown(float sunElevation, string caster)
    {
        var result = Sweep(SunShadowCasterReachRule.For(BethesdaGame.Fallout4), sunElevation, Casters[caster]);

        Assert.True(result.Checked >= 100,
            $"sun {sunElevation}, {caster}: only {result.Checked} samples were checked; the sweep proves nothing");
        // Every caster of the sweep stays inside the caster rings, so any loss below is the reach's.
        Assert.Equal(0, result.NotCandidate);
        Assert.True(result.Lost == 0,
            $"sun {sunElevation}, {caster}: {result.Lost} of {result.Checked} shadow samples lost " +
            $"(first at pitch {result.FirstLostPitch})");
    }

    [Fact]
    public void TodaysRule_LosesThoseShadows_SoTheSweepCanSeeALoss()
    {
        // The control: the same harness on the rule every other game keeps must find the reported loss, or the zero
        // above means nothing.
        var pole = Sweep(SunShadowCasterReachRule.Standard, 15f, Casters[Pole2000]);
        Assert.True(pole.Lost >= 300, $"today's rule lost only {pole.Lost} of {pole.Checked} pole samples at sun 15");

        var tower = Sweep(SunShadowCasterReachRule.Standard, 60f, Casters[Tower2000]);
        Assert.True(tower.Lost >= 1,
            $"today's rule lost none of {tower.Checked} samples of the tower at 2,000 at sun 60");
    }

    /// <summary>
    ///     The residual the model check of November 11 found (interim/check V2 against V5s): a shadow-only caster whose
    ///     BASE point lies outside cascade 0's circle while its top casts into cascade 0. A 4,000 tower 15,000 up-sun of
    ///     a camera looking straight down at sun 15: its top shadows the ground right under the camera.
    /// </summary>
    [Fact]
    public void ShadowOnlyTower15000UpSun_IsAdmittedToCascade0ByItsSphere_AndRejectedAsAPoint()
    {
        var sun = SunToward(15f);
        var tower = new Caster(4000f, 200f, 15_000f);
        var origin = new Vector3(0f, tower.UpSun, 0f);
        Assert.Equal(CasterRole.ShadowOnly, TestCasterRole(origin, tower, new CameraPose(-89)));
        // Nothing else survives the view cull in this scene: the anchor falls back to the camera, the span to 0.
        var anchor = TestShadowAnchor(Camera, null);
        var span = TestSceneZSpan(null);
        var receiver = new Vector3(0f, 0f, 0f);
        var face = tower.UpSun - tower.HalfWidth;
        var occluder = new Vector3(0f, face, face * MathF.Tan(15f * MathF.PI / 180f));
        Assert.True(occluder.Z < tower.Height, "the occluder must be a point of the tower");

        var fallout4 = SunShadowCasterReachRule.For(BethesdaGame.Fallout4);
        var reach0 = fallout4.Reach(sun, Radii[0], span);
        var frustum0 = SunShadowMath.BuildLightFrustum(sun, anchor, Vector3.Zero, Radii[0], Resolution, reach0);
        var sphere = fallout4.ShadowOnlyCasterRadius(
            new Vector3(0f, 0f, tower.Height * 0.5f), SubmeshRadius(tower), Matrix4x4.CreateTranslation(origin));

        Assert.Equal(0, PickCascade([frustum0], receiver));
        Assert.True(WithinDepthRange(ClipDepth(frustum0.ViewProj, occluder)),
            "the Fallout 4 cascade 0 must rasterize the tower's occluding part");
        Assert.True(SunShadowMath.CascadeContains(
                origin - anchor, sun, Radii[0], sphere, ClassificationSlack + Snaps[0], reach0),
            $"the sphere of radius {sphere} must admit the tower to cascade 0");
        Assert.False(SunShadowMath.CascadeContains(
                origin - anchor, sun, Radii[0], 0f, ClassificationSlack + Snaps[0], reach0),
            "near miss: as a point at its base the tower is outside cascade 0's circle");

        // Today: the point is withheld from cascade 0 and cascade 0's box clips the occluder as well.
        var today = SunShadowCasterReachRule.Standard;
        Assert.Equal(0f, today.ShadowOnlyCasterRadius(
            new Vector3(0f, 0f, tower.Height * 0.5f), SubmeshRadius(tower), Matrix4x4.CreateTranslation(origin)));
        var todayFrustum0 = SunShadowMath.BuildLightFrustum(
            sun, anchor, Vector3.Zero, Radii[0], Resolution, today.Reach(sun, Radii[0], span));
        Assert.Equal(0, PickCascade([todayFrustum0], receiver));
        Assert.False(WithinDepthRange(ClipDepth(todayFrustum0.ViewProj, occluder)),
            "today's cascade 0 is expected to clip this occluder: that is the loss");
    }

    private static SweepResult Sweep(SunShadowCasterReachRule rule, float sunElevation, Caster caster)
    {
        var sun = SunToward(sunElevation);
        var tanElevation = MathF.Tan(sunElevation * MathF.PI / 180f);
        var length = caster.Height / tanElevation;
        var result = new SweepResult();
        var reaches = new float[Radii.Length];
        var frustums = new SunShadowMath.LightFrustum[Radii.Length];
        for (var pitch = 0; pitch >= -89; pitch--)
        {
            var view = new CameraPose(pitch);
            var origin = new Vector3(0f, view.GroundCentre().Y + caster.UpSun, 0f);
            var role = TestCasterRole(origin, caster, view);
            (float Min, float Max)? extent = role == CasterRole.Main ? (0f, caster.Height) : null;
            var anchor = TestShadowAnchor(Camera, extent);
            var span = TestSceneZSpan(extent);
            for (var c = 0; c < Radii.Length; c++)
            {
                reaches[c] = rule.Reach(sun, Radii[c], span);
                frustums[c] = SunShadowMath.BuildLightFrustum(
                    sun, anchor, Vector3.Zero, Radii[c], Resolution, reaches[c]);
            }

            var sphereRadius = role == CasterRole.Main
                ? MainCasterRadius(caster)
                : rule.ShadowOnlyCasterRadius(
                    new Vector3(0f, 0f, caster.Height * 0.5f), SubmeshRadius(caster),
                    Matrix4x4.CreateTranslation(origin));
            var bucket = TestClassifyCascade(new Vector4(origin, sphereRadius), anchor, sun, reaches);

            // Receivers on the shadow line, from just in front of the caster's face toward the camera; the occluder is
            // where the light ray from the receiver enters that face.
            var face = origin.Y - caster.HalfWidth;
            for (var k = 0; ReceiverStart + k * ReceiverStep < length; k++)
            {
                var receiver = new Vector3(0f, face - ReceiverStart - k * ReceiverStep, 0f);
                if (!view.OnScreen(receiver))
                {
                    continue;
                }

                if (role == CasterRole.None)
                {
                    result.NotCandidate++;
                    continue;
                }

                result.Checked++;
                var occluder = new Vector3(0f, face, (face - receiver.Y) * tanElevation);
                var picked = PickCascade(frustums, receiver);
                var drawn = picked >= 0 && bucket <= picked &&
                            WithinDepthRange(ClipDepth(frustums[picked].ViewProj, occluder));
                if (!drawn)
                {
                    result.Lost++;
                    result.FirstLostPitch ??= pitch;
                }
            }
        }

        return result;
    }

    private static Vector3 SunToward(float elevationDegrees)
    {
        var e = elevationDegrees * MathF.PI / 180f;
        return Vector3.Normalize(new Vector3(0f, MathF.Cos(e), MathF.Sin(e)));
    }

    /// <summary>
    ///     Mirrors <c>WorldView3DControl.ResolveShadowAnchor</c> (<c>WorldView3DControl.Frame.cs</c>): the camera XY with
    ///     Z clamped into the drawn set's Z extent, the camera itself when no extent is known.
    /// </summary>
    private static Vector3 TestShadowAnchor(Vector3 camera, (float Min, float Max)? extent)
    {
        return extent is { } ze
            ? new Vector3(camera.X, camera.Y, Math.Clamp(camera.Z, ze.Min, ze.Max))
            : camera;
    }

    /// <summary>
    ///     Mirrors <c>WorldView3DControl.ResolveShadowSceneZSpan</c> over
    ///     <c>ReferenceRenderer12.GetRenderedSceneWorldZExtent</c>:
    ///     the Z extent of the casters that survive the view cull (here the tower or pole from its base on the ground to
    ///     its top), 0 when none does.
    /// </summary>
    private static float TestSceneZSpan((float Min, float Max)? extent)
    {
        return extent is { } ze ? MathF.Max(ze.Max - ze.Min, 0f) : 0f;
    }

    /// <summary>
    ///     Mirrors <c>ReferenceRenderer12</c> TestCandidate: a survivor of the widened view cull is a main caster; a
    ///     frustum-rejected one inside the near caster ring, or inside the landmark band when it is large enough, is a
    ///     shadow-only caster; anything else casts nowhere.
    /// </summary>
    private static CasterRole TestCasterRole(Vector3 origin, Caster caster, CameraPose view)
    {
        var cullCentre = origin + new Vector3(0f, 0f, caster.Height * 0.5f);
        var cullRadius = SubmeshRadius(caster);
        if (view.SurvivesCull(cullCentre, cullRadius + FrustumCullMargin + CullFrustumSlack))
        {
            return CasterRole.Main;
        }

        var chebyshev = MathF.Max(MathF.Abs(cullCentre.X - Camera.X), MathF.Abs(cullCentre.Y - Camera.Y));
        if (chebyshev <= NearCasterRing + cullRadius + CullDriftSlack)
        {
            return CasterRole.ShadowOnly;
        }

        return cullRadius >= LandmarkRadius && chebyshev <= FarCasterRing + cullRadius + CullDriftSlack
            ? CasterRole.ShadowOnly
            : CasterRole.None;
    }

    /// <summary>
    ///     Mirrors <c>ReferenceRenderer12.ClassifyCascade</c>: the smallest cascade whose volume holds the sphere.
    /// </summary>
    private static int TestClassifyCascade(Vector4 sphere, Vector3 anchor, Vector3 sun, float[] reaches)
    {
        var delta = new Vector3(sphere.X, sphere.Y, sphere.Z) - anchor;
        for (var c = 0; c < Radii.Length; c++)
        {
            if (SunShadowMath.CascadeContains(delta, sun, Radii[c], sphere.W, ClassificationSlack + Snaps[c], reaches[c]))
            {
                return c;
            }
        }

        return Radii.Length;
    }

    /// <summary>Mirrors <c>shadow_sampling.hlsli</c> ShadowFactor: the first cascade holding the receiver.</summary>
    private static int PickCascade(SunShadowMath.LightFrustum[] frustums, Vector3 receiver)
    {
        var limit = 1f - 2f * 2.5f / Resolution;
        for (var c = 0; c < frustums.Length; c++)
        {
            var clip = Vector4.Transform(new Vector4(receiver, 1f), frustums[c].ViewProj);
            if (MathF.Abs(clip.X) <= limit && MathF.Abs(clip.Y) <= limit && WithinDepthRange(clip.Z))
            {
                return c;
            }
        }

        return -1;
    }

    private static float ClipDepth(Matrix4x4 viewProj, Vector3 worldPos)
    {
        return Vector4.Transform(new Vector4(worldPos, 1f), viewProj).Z;
    }

    private static bool WithinDepthRange(float clipZ)
    {
        return clipZ > 0f && clipZ < 1f;
    }

    /// <summary>A main caster's sphere: about the NIF origin at its base, radius to the farthest (top) corner.</summary>
    private static float MainCasterRadius(Caster caster)
    {
        return MathF.Sqrt(caster.Height * caster.Height + 2f * caster.HalfWidth * caster.HalfWidth);
    }

    /// <summary>The submesh's own bounding sphere radius about its centre (0, 0, height / 2).</summary>
    private static float SubmeshRadius(Caster caster)
    {
        var half = caster.Height * 0.5f;
        return MathF.Sqrt(half * half + 2f * caster.HalfWidth * caster.HalfWidth);
    }

    private enum CasterRole
    {
        Main,
        ShadowOnly,
        None
    }

    private readonly record struct Caster(float Height, float HalfWidth, float UpSun);

    private sealed class SweepResult
    {
        public int Checked { get; set; }
        public int Lost { get; set; }
        public int NotCandidate { get; set; }
        public int? FirstLostPitch { get; set; }
    }

    /// <summary>The model's camera at <see cref="Camera" />, facing +Y, pitched by whole degrees.</summary>
    private readonly struct CameraPose
    {
        private readonly Vector3 _forward;
        private readonly Vector3 _right;
        private readonly Vector3 _up;

        public CameraPose(int pitchDegrees)
        {
            var p = pitchDegrees * MathF.PI / 180f;
            _forward = new Vector3(0f, MathF.Cos(p), MathF.Sin(p));
            _right = Vector3.UnitX;
            _up = Vector3.Cross(_right, _forward);
        }

        /// <summary>Where the view axis meets the ground; the camera's ground point when it does not.</summary>
        public Vector3 GroundCentre()
        {
            if (_forward.Z >= -1e-6f)
            {
                return new Vector3(Camera.X, Camera.Y, 0f);
            }

            var t = -Camera.Z / _forward.Z;
            return new Vector3(Camera.X + _forward.X * t, Camera.Y + _forward.Y * t, 0f);
        }

        public bool OnScreen(Vector3 point)
        {
            var d = point - Camera;
            var z = Vector3.Dot(d, _forward);
            return z > NearPlane &&
                   MathF.Abs(Vector3.Dot(d, _right)) <= z * TanHalfHorizontal &&
                   MathF.Abs(Vector3.Dot(d, _up)) <= z * TanHalfVertical;
        }

        /// <summary>The widened view frustum against a sphere already grown by the cull's margin and slack.</summary>
        public bool SurvivesCull(Vector3 centre, float grownRadius)
        {
            var d = centre - Camera;
            var z = Vector3.Dot(d, _forward);
            var x = Vector3.Dot(d, _right);
            var y = Vector3.Dot(d, _up);
            var horizontal = MathF.Atan(TanHalfHorizontal) + CullWidenRadians;
            var vertical = VerticalFovDegrees * 0.5f * MathF.PI / 180f + CullWidenRadians;
            return PlaneKeeps(x, z, horizontal, grownRadius) && PlaneKeeps(-x, z, horizontal, grownRadius) &&
                   PlaneKeeps(y, z, vertical, grownRadius) && PlaneKeeps(-y, z, vertical, grownRadius) &&
                   z > -grownRadius;
        }

        private static bool PlaneKeeps(float lateral, float depth, float halfAngle, float grownRadius)
        {
            return lateral * MathF.Cos(halfAngle) - depth * MathF.Sin(halfAngle) <= grownRadius;
        }
    }
}
