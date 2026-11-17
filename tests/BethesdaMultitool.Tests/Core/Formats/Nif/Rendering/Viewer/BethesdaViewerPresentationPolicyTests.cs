using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Camera;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Viewer;

public sealed class BethesdaViewerPresentationPolicyTests
{
    // The purpose enum is internal, so a public theory parameter cannot name it (CS0051).
    // Passing the ordinal and casting is the repo's established workaround.
    [Theory]
    [InlineData((int)BethesdaViewerScenePurpose.NpcAppearance)]
    [InlineData((int)BethesdaViewerScenePurpose.CreatureAppearance)]
    public void ActorAppearanceStartsHeadOn(int purposeValue)
    {
        var orbit = BethesdaViewerPresentationPolicy.ResolveInitialOrbit(
            (BethesdaViewerScenePurpose)purposeValue,
            false);

        Assert.Equal(0f, orbit.AzimuthDegrees);
        Assert.Equal(0f, orbit.ElevationDegrees);

        // Assembled actors face +Y. Pin the actual camera vector as well as the angle so a future
        // change cannot copy the legacy sprite renderer's different 90-degree convention again.
        Assert.Equal(
            Vector3.UnitY,
            OrthoViewProjBuilder.EyeDirection(
                orbit.AzimuthDegrees,
                orbit.ElevationDegrees));
    }

    [Theory]
    [InlineData((int)BethesdaViewerScenePurpose.Unspecified)]
    [InlineData((int)BethesdaViewerScenePurpose.RawNif)]
    [InlineData((int)BethesdaViewerScenePurpose.WorldReference)]
    [InlineData((int)BethesdaViewerScenePurpose.ClassicMesh)]
    [InlineData((int)BethesdaViewerScenePurpose.ClassicLevel)]
    public void NonActorSceneRetainsThreeQuarterDefault(int purposeValue)
    {
        var orbit = BethesdaViewerPresentationPolicy.ResolveInitialOrbit(
            (BethesdaViewerScenePurpose)purposeValue,
            false);

        Assert.Equal(315f, orbit.AzimuthDegrees);
        Assert.Equal(30f, orbit.ElevationDegrees);
    }

    [Fact]
    public void DedicatedRawSkyRetainsHorizonFramingOverride()
    {
        var orbit = BethesdaViewerPresentationPolicy.ResolveInitialOrbit(
            BethesdaViewerScenePurpose.RawNif,
            true);

        Assert.Equal(315f, orbit.AzimuthDegrees);
        Assert.Equal(-30f, orbit.ElevationDegrees);
    }

    [Theory]
    [InlineData((int)BethesdaViewerScenePurpose.NpcAppearance)]
    [InlineData((int)BethesdaViewerScenePurpose.CreatureAppearance)]
    public void ActorPointerOrbitMatchesSisterToolDirectManipulation(int purposeValue)
    {
        var purpose = (BethesdaViewerScenePurpose)purposeValue;
        var initial = BethesdaViewerPresentationPolicy.ResolveInitialOrbit(
            purpose,
            false);
        var degrees = BethesdaViewerPresentationPolicy.OrbitDegreesForPointerDelta(
            new Vector2(20f, 10f),
            purpose);

        Assert.Equal(new Vector2(7f, 3.5f), degrees);

        var initialEye = OrthoViewProjBuilder.EyeDirection(
            initial.AzimuthDegrees,
            initial.ElevationDegrees);
        var (screenRight, screenUp) = OrthoViewProjBuilder.CameraBasis(
            initial.AzimuthDegrees,
            initial.ElevationDegrees);
        var afterRightDrag = OrthoViewProjBuilder.EyeDirection(
            initial.AzimuthDegrees + degrees.X,
            initial.ElevationDegrees);
        var afterDownDrag = OrthoViewProjBuilder.EyeDirection(
            initial.AzimuthDegrees,
            initial.ElevationDegrees + degrees.Y);

        // Three.js OrbitControls treats the pointer as directly manipulating the model: a rightward
        // drag moves the eye screen-left (so the model follows right), while a downward drag moves
        // the eye screen-up (so the model follows down).
        Assert.True(Vector3.Dot(afterRightDrag - initialEye, screenRight) < 0f);
        Assert.True(Vector3.Dot(afterDownDrag - initialEye, screenUp) > 0f);
    }

    [Fact]
    public void RawMeshPointerOrbitRetainsInspectionDirection()
    {
        var degrees = BethesdaViewerPresentationPolicy.OrbitDegreesForPointerDelta(
            new Vector2(20f, 10f),
            BethesdaViewerScenePurpose.RawNif);

        Assert.Equal(new Vector2(7f, 3.5f), degrees);
    }

    /// <summary>
    ///     A classic level orbits like a classic model (the purpose is a defined value). Near miss: an enum value the
    ///     pointer policy does not know returns no orbit at all.
    /// </summary>
    [Theory]
    [InlineData((int)BethesdaViewerScenePurpose.ClassicMesh)]
    [InlineData((int)BethesdaViewerScenePurpose.ClassicLevel)]
    public void ClassicPointerOrbitRetainsInspectionDirection(int purposeValue)
    {
        Assert.Equal(
            new Vector2(7f, 3.5f),
            BethesdaViewerPresentationPolicy.OrbitDegreesForPointerDelta(
                new Vector2(20f, 10f),
                (BethesdaViewerScenePurpose)purposeValue));
    }

    [Theory]
    [InlineData(float.NaN, 1f)]
    [InlineData(1f, float.PositiveInfinity)]
    public void NonFinitePointerOrbitIsIgnored(float x, float y)
    {
        Assert.Equal(
            Vector2.Zero,
            BethesdaViewerPresentationPolicy.OrbitDegreesForPointerDelta(
                new Vector2(x, y),
                BethesdaViewerScenePurpose.NpcAppearance));
    }

    [Fact]
    public void UnknownScenePurposePointerOrbitIsIgnored()
    {
        Assert.Equal(
            Vector2.Zero,
            BethesdaViewerPresentationPolicy.OrbitDegreesForPointerDelta(
                new Vector2(10f, 10f),
                (BethesdaViewerScenePurpose)int.MaxValue));
    }

    [Theory]
    [InlineData((int)BethesdaViewerScenePurpose.RawNif)]
    [InlineData((int)BethesdaViewerScenePurpose.NpcAppearance)]
    [InlineData((int)BethesdaViewerScenePurpose.CreatureAppearance)]
    [InlineData((int)BethesdaViewerScenePurpose.ClassicMesh)]
    public void ModelAndActorSceneClearTonemapsToLegacyPurpleNavyBackground(int purposeValue)
    {
        var sceneClear = BethesdaViewerPresentationPolicy.ResolveSceneClearColor(
            (BethesdaViewerScenePurpose)purposeValue);
        var displayed = new Vector3(
            ApplyGammaAces(sceneClear.X),
            ApplyGammaAces(sceneClear.Y),
            ApplyGammaAces(sceneClear.Z));

        Assert.Equal(26f / 255f, displayed.X, 5);
        Assert.Equal(26f / 255f, displayed.Y, 5);
        Assert.Equal(46f / 255f, displayed.Z, 5);
        Assert.Equal(1f, sceneClear.W);
    }

    /// <summary>
    ///     The Model Tools viewer and the Explore > Assets preview (a raw NIF or one classic model) take the actor
    ///     viewer's navy by its one name. Near miss: the raw-NIF or classic-model branch left on the near-black (the
    ///     owner's "black"), or a second constant that drifts from the actor value.
    /// </summary>
    [Theory]
    [InlineData((int)BethesdaViewerScenePurpose.RawNif)]
    [InlineData((int)BethesdaViewerScenePurpose.NpcAppearance)]
    [InlineData((int)BethesdaViewerScenePurpose.CreatureAppearance)]
    [InlineData((int)BethesdaViewerScenePurpose.ClassicMesh)]
    public void ModelAndActorSceneClearIsTheNamedNavy(int purposeValue)
    {
        Assert.Equal(
            BethesdaViewerPresentationPolicy.NavySceneClearColor,
            BethesdaViewerPresentationPolicy.ResolveSceneClearColor(
                (BethesdaViewerScenePurpose)purposeValue));
        Assert.Equal(
            new Vector4(0.14683776f, 0.14683776f, 0.21248831f, 1f),
            BethesdaViewerPresentationPolicy.NavySceneClearColor);
    }

    /// <summary>
    ///     Classic levels (worlds) keep their backdrop; the purposes no live view produces keep it too. Near miss: a
    ///     navy returned for every purpose, or the level left on the single model's purpose.
    /// </summary>
    [Theory]
    [InlineData((int)BethesdaViewerScenePurpose.Unspecified)]
    [InlineData((int)BethesdaViewerScenePurpose.WorldReference)]
    [InlineData((int)BethesdaViewerScenePurpose.ClassicLevel)]
    public void OtherSceneClearRetainsNeutralBackground(int purposeValue)
    {
        Assert.Equal(
            new Vector4(0.025f, 0.03f, 0.04f, 1f),
            BethesdaViewerPresentationPolicy.ResolveSceneClearColor(
                (BethesdaViewerScenePurpose)purposeValue));
    }

    private static float ApplyGammaAces(float gammaEncodedSceneValue)
    {
        var linear = MathF.Pow(gammaEncodedSceneValue, 2.2f);
        var mapped = Math.Clamp(
            linear * (2.51f * linear + 0.03f) /
            (linear * (2.43f * linear + 0.59f) + 0.14f),
            0f,
            1f);
        return MathF.Pow(mapped, 1f / 2.2f);
    }
}