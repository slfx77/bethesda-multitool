using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Atmosphere;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Atmosphere;

/// <summary>
///     Pins <see cref="SunShadowCasterReachRule" />, the per-game up-sun caster reach of the sun-shadow cascades.
///     <para>
///         The confinement is the point of the first test: every game but Fallout 4 must get today's reach bit for bit
///         (the unchanged <see cref="SunShadowMath.CascadeCasterReach" /> of the same inputs) and today's point
///         shadow-only casters, so its fits, prefixes, frustums and pictures cannot move. The Fallout 4 arithmetic below
///         is the rule's own (BMT's bound, not a game number); the pitch sweep that shows it removes the loss is
///         <see cref="Fallout4SunShadowReachSweepTests" />.
///     </para>
/// </summary>
public sealed class SunShadowCasterReachRuleTests
{
    private const float Cascade0Radius = 2048f;
    private const float WidestRadius = 131_072f;
    private const float Tolerance = 0.5f;

    // The shipped ladder (WorldView3DControl.Frame.cs ShadowCascadeRadii). Each game scales it by its unit
    // (EnsureShadowLadderScale), so the confinement test runs the scaled ladder too.
    private static readonly float[] Radii = [2048f, 8192f, 32768f, 131072f];

    // Spans from a flat cell to the polluted WastelandNV survivor union of 2026-08-13.
    private static readonly float[] Spans = [0f, 2000f, 9000f, 173_000f];

    private static readonly float[] Elevations = [1f, 5f, 15f, 30f, 60f, 89f];

    public static TheoryData<BethesdaGame> GamesOtherThanFallout4 =>
        [.. Enum.GetValues<BethesdaGame>().Where(static game => game != BethesdaGame.Fallout4)];

    /// <summary>A sun at <paramref name="elevationDegrees" /> toward +Y, the azimuth of the parked design's model.</summary>
    private static Vector3 Sun(float elevationDegrees)
    {
        var e = elevationDegrees * MathF.PI / 180f;
        return Vector3.Normalize(new Vector3(0f, MathF.Cos(e), MathF.Sin(e)));
    }

    /// <summary>
    ///     Every sun the confinement test feeds both sides: the elevation sweep at two azimuths, the frame's raw
    ///     un-normalized default direction (<c>_lastResolvedSunDirection</c> starts at (0.5, 0.5, 1)), and the horizon
    ///     and zenith.
    /// </summary>
    private static IEnumerable<Vector3> Suns()
    {
        foreach (var elevation in Elevations)
        {
            var e = elevation * MathF.PI / 180f;
            yield return Sun(elevation);
            yield return Vector3.Normalize(new Vector3(0.62f * MathF.Cos(e), 0.78f * MathF.Cos(e), MathF.Sin(e)));
        }

        yield return new Vector3(0.5f, 0.5f, 1f);
        yield return new Vector3(1f, 0f, 0f);
        yield return new Vector3(0f, 0f, 1f);
    }

    private static int Bits(float value)
    {
        return BitConverter.SingleToInt32Bits(value);
    }

    [Theory]
    [MemberData(nameof(GamesOtherThanFallout4))]
    public void EveryOtherGame_TakesTodaysReachAndPointShadowOnlyCasters_BitForBit(BethesdaGame game)
    {
        var rule = SunShadowCasterReachRule.For(game);

        Assert.Same(SunShadowCasterReachRule.Standard, rule);
        Assert.False(rule.CoversCasterHeight);
        var unitScale = GameProfiles.HumanScaleFactor(game);
        var compared = 0;
        foreach (var sun in Suns())
        {
            foreach (var ladderRadius in Radii)
            {
                foreach (var radius in new[] { ladderRadius, ladderRadius * unitScale })
                {
                    foreach (var span in Spans)
                    {
                        var today = SunShadowMath.CascadeCasterReach(sun, radius, span);
                        var reach = rule.Reach(sun, radius, span);
                        Assert.True(Bits(today) == Bits(reach),
                            $"{game}: sun {sun}, radius {radius}, span {span}: rule {reach:R}, today {today:R}");
                        compared++;
                    }
                }
            }
        }

        Assert.True(compared >= 400, $"the sweep must compare a real grid; compared {compared}");

        // Shadow-only casters stay the point at their origin, whatever the bounds and the instance.
        var instance = Matrix4x4.CreateScale(1.5f) * Matrix4x4.CreateRotationZ(0.7f) *
                       Matrix4x4.CreateTranslation(1000f, 15_000f, 0f);
        Assert.Equal(0, Bits(rule.ShadowOnlyCasterRadius(new Vector3(0f, 0f, 2000f), 2019.9f, in instance)));
        Assert.Equal(0, Bits(rule.ShadowOnlyCasterRadius(Vector3.Zero, 0f, in instance)));
    }

    [Fact]
    public void Fallout4_TakesTheSunHeightRule_ChosenFromTheGameAlone()
    {
        var rule = SunShadowCasterReachRule.For(BethesdaGame.Fallout4);

        Assert.True(rule.CoversCasterHeight);
        Assert.NotSame(SunShadowCasterReachRule.Standard, rule);
        // Fallout 4 uses the classic unit, so its bounds are the constants themselves.
        Assert.Equal(1f, GameProfiles.HumanScaleFactor(BethesdaGame.Fallout4));
    }

    /// <summary>
    ///     Cascade 0 at span 0: H / sin e + 1.41422 r cot e, capped at 131,072, never below today. Near miss: the
    ///     square box's half-width alone (the first form of the design, <c>r cot e</c>) gives 12,729.4, 46,280.3 and
    ///     138,145.9 before the cap; the rule takes the circle around the box, as
    ///     <see cref="SunShadowMath.CascadeLateralReachFactor" /> does, because above the light basis switch the box
    ///     turns about the light axis.
    /// </summary>
    [Theory]
    [InlineData(60f, 13_219.2f, 2_560f)]
    [InlineData(15f, 49_446.3f, 2_797.6f)]
    [InlineData(5f, 131_072f, 2_885.3f)]
    public void Fallout4Cascade0Reach_CoversTheCasterHeight_AndNeverFallsBelowToday(
        float elevation, float expected, float today)
    {
        var sun = Sun(elevation);
        var rule = SunShadowCasterReachRule.For(BethesdaGame.Fallout4);

        var reach = rule.Reach(sun, Cascade0Radius, 0f);
        var standard = SunShadowMath.CascadeCasterReach(sun, Cascade0Radius, 0f);

        Assert.Equal(expected, reach, Tolerance);
        Assert.Equal(today, standard, Tolerance);
        Assert.True(reach >= standard, $"sun {elevation}: the Fallout 4 reach {reach} fell below today's {standard}");
    }

    [Fact]
    public void Fallout4Reach_IsTheMaxOfTodaysAndTheSunHeightReach_OverTheWholeGrid()
    {
        var rule = SunShadowCasterReachRule.For(BethesdaGame.Fallout4);
        foreach (var sun in Suns())
        {
            foreach (var radius in Radii)
            {
                foreach (var span in Spans)
                {
                    var today = SunShadowMath.CascadeCasterReach(sun, radius, span);
                    var sunHeight = SunShadowCasterReachRule.SunHeightReach(
                        sun, radius, SunShadowCasterReachRule.Fallout4CasterHeight,
                        SunShadowCasterReachRule.Fallout4ReachCeiling);
                    var reach = rule.Reach(sun, radius, span);

                    Assert.True(Bits(MathF.Max(today, sunHeight)) == Bits(reach),
                        $"sun {sun}, radius {radius}, span {span}: {reach:R} is not max({today:R}, {sunHeight:R})");
                    Assert.True(float.IsFinite(reach), $"sun {sun}, radius {radius}: reach {reach}");
                }
            }
        }
    }

    [Fact]
    public void Fallout4Reach_KeepsTheCascadeVolumesNested()
    {
        // The prefix submission needs nested volumes: a caster in cascade c must also be in c + 1. Every input of
        // CascadeContains already grows with the radius; the reach must too.
        var rule = SunShadowCasterReachRule.For(BethesdaGame.Fallout4);
        foreach (var sun in Suns())
        {
            foreach (var span in Spans)
            {
                for (var c = 1; c < Radii.Length; c++)
                {
                    var inner = rule.Reach(sun, Radii[c - 1], span);
                    var outer = rule.Reach(sun, Radii[c], span);
                    Assert.True(outer >= inner, $"sun {sun}, span {span}: cascade {c} reach {outer} < {inner}");
                }
            }
        }
    }

    [Fact]
    public void NearMisses_TodaysShortReach_AndASunHeightReachWithoutTheMax()
    {
        var sun15 = Sun(15f);

        // Today's cascade 0 at sun 15: 2,797.6 at span 0, 2,901.2 at span 400 (the verifier's figure). This is the reach
        // that clips a tall caster a few thousand units up-sun while the receivers look for it in cascade 0.
        Assert.Equal(2_797.6f, SunShadowMath.CascadeCasterReach(sun15, Cascade0Radius, 0f), Tolerance);
        Assert.Equal(2_901.2f, SunShadowMath.CascadeCasterReach(sun15, Cascade0Radius, 400f), Tolerance);

        // The sun-height term alone stops at the ceiling for the widest cascade, below today's 179,048.5: without the
        // max the widest box would get SHORTER. The rule keeps today's value there.
        var withoutMax = SunShadowCasterReachRule.SunHeightReach(
            sun15, WidestRadius, SunShadowCasterReachRule.Fallout4CasterHeight,
            SunShadowCasterReachRule.Fallout4ReachCeiling);
        var today = SunShadowMath.CascadeCasterReach(sun15, WidestRadius, 0f);
        Assert.Equal(131_072f, withoutMax, Tolerance);
        Assert.Equal(179_048.5f, today, Tolerance);
        Assert.Equal(today, SunShadowCasterReachRule.For(BethesdaGame.Fallout4).Reach(sun15, WidestRadius, 0f));

        // The square's half-width form of the first design draft, for the record: 46,280.3 at sun 15.
        var squareForm = SunShadowCasterReachRule.SunHeightReach(
            sun15, Cascade0Radius / SunShadowMath.CascadeLateralReachFactor,
            SunShadowCasterReachRule.Fallout4CasterHeight, SunShadowCasterReachRule.Fallout4ReachCeiling);
        Assert.Equal(46_280.3f, squareForm, Tolerance);
    }

    [Fact]
    public void Fallout4Reach_StaysFiniteAtTheHorizonAndTheZenith()
    {
        var rule = SunShadowCasterReachRule.For(BethesdaGame.Fallout4);

        // Horizon: the sun-height term takes the ceiling instead of dividing by zero.
        Assert.Equal(131_072f, rule.Reach(new Vector3(1f, 0f, 0f), Cascade0Radius, 0f), Tolerance);
        // Zenith: only the height bound remains, above today's 1.25 r box.
        Assert.Equal(10_000f, rule.Reach(new Vector3(0f, 0f, 1f), Cascade0Radius, 0f), Tolerance);
        // A direction below the horizon is measured from |z|, as the standard helper does.
        var sun = Sun(15f);
        Assert.Equal(
            rule.Reach(sun, Cascade0Radius, 0f),
            rule.Reach(new Vector3(sun.X, sun.Y, -sun.Z), Cascade0Radius, 0f),
            Tolerance);
    }

    [Fact]
    public void Fallout4ShadowOnlyCaster_TakesTheSphereAboutItsOriginThatHoldsTheSubmeshSphere()
    {
        var rule = SunShadowCasterReachRule.For(BethesdaGame.Fallout4);
        // A 4,000 tower of half-width 200 with its origin at the base: submesh sphere centre (0, 0, 2000), radius
        // sqrt(2000^2 + 2 x 200^2) = 2,019.9; about the origin that is 2,000 + 2,019.9.
        var localCenter = new Vector3(0f, 0f, 2000f);
        var localRadius = MathF.Sqrt(2000f * 2000f + 2f * 200f * 200f);
        var placed = Matrix4x4.CreateTranslation(0f, 15_000f, 0f);

        Assert.Equal(4_019.9f, rule.ShadowOnlyCasterRadius(localCenter, localRadius, in placed), Tolerance);

        // Rotation about the origin (what physics-lite sway applies) cannot move the geometry out of it.
        var turned = Matrix4x4.CreateRotationX(0.3f) * Matrix4x4.CreateRotationZ(1.1f) * placed;
        Assert.Equal(4_019.9f, rule.ShadowOnlyCasterRadius(localCenter, localRadius, in turned), Tolerance);

        // Scale takes the largest axis, as the renderer's own world bounds radius does.
        var stretched = Matrix4x4.CreateScale(1f, 1f, 2f) * placed;
        Assert.Equal(2f * 4_019.9f, rule.ShadowOnlyCasterRadius(localCenter, localRadius, in stretched), 1f);

        // Malformed bounds fall back to today's point instead of a NaN that no cascade would admit.
        Assert.Equal(0f, rule.ShadowOnlyCasterRadius(new Vector3(float.NaN, 0f, 0f), localRadius, in placed));
    }

    /// <summary>
    ///     The frustum fit (frame end) and the classification (arm time) must take their reach from the one rule the
    ///     reference renderer chose from its game; a second direct call of the standard helper on either side would let
    ///     Fallout 4 submit against one reach and rasterize against another.
    /// </summary>
    [Fact]
    public void FrustumFitAndClassification_ReadTheRenderersOneRule()
    {
        var frame = SourceContract.ReadAppSource("WorldView3DControl.Frame.cs");
        var renderer = SourceContract.ReadSource(
            "src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering", "D3D12", "ReferenceRenderer12.cs");

        Assert.DoesNotContain("SunShadowMath.CascadeCasterReach(", frame, StringComparison.Ordinal);
        Assert.DoesNotContain("SunShadowMath.CascadeCasterReach(", renderer, StringComparison.Ordinal);
        Assert.DoesNotContain("SunShadowCasterReachRule.For(", frame, StringComparison.Ordinal);
        Assert.Equal(1, SourceContract.CountOccurrences(renderer, "SunShadowCasterReachRule.For("));

        Assert.Contains("ShadowCasterReachRule = SunShadowCasterReachRule.For(game);", renderer,
            StringComparison.Ordinal);
        Assert.Contains("_references.ShadowCasterReachRule.Reach(", frame, StringComparison.Ordinal);
        var fit = SourceContract.Extract(renderer, "(float Min, float Max)? buildZExtent)", "private static (");
        SourceContract.AssertOrder(fit, "if (ShadowCascadeCullEnabled)",
            "casterReaches[cascade] = ShadowCasterReachRule.Reach(", "fit.SceneZSpan);");
        var shadowClassify = SourceContract.Extract(
            renderer, "case CascadeBatchSortPhase.ShadowClassify:", "case CascadeBatchSortPhase.ShadowScatter:");
        SourceContract.AssertOrder(shadowClassify,
            "ShadowCasterReachRule.ShadowOnlyCasterRadius(",
            "new Vector4(center, radius), fit, lateralBasis, casterReaches, cursor.Slack);");
    }
}
