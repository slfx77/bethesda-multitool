using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Viewer;

/// <summary>
///     The live frame's clear with the Viewer background setting: which purposes take it, and the inverse of the
///     scene's canonical display transform that makes the chosen color show as itself (GammaAces, or since NPC-FACE-2
///     the plain clamp of a Fallout 3 or New Vegas actor). No case sets an environment variable: Canonical reads none,
///     and the override cases are BethesdaViewerDisplayTransformOverrideTests.
/// </summary>
public sealed class ViewerBackdropClearColorTests
{
    private static readonly ViewerBackdrop GreenGray = new(ViewerBackdropKind.Color, 0x2E4A2Eu, null, null);

    private static readonly ViewerBackdrop SomeImage =
        new(ViewerBackdropKind.Image, 0x2E4A2Eu, "background-0123456789abcdef.png", "a.png");

    private static readonly ViewerBackdrop NavyAsAColor =
        new(ViewerBackdropKind.Color, ViewerBackdrop.NavyRgb, null, null);

    private static readonly GpuTonemapSettings Aces = GpuTonemapSettings.GammaAcesDefaults;

    /// <summary>The Fallout 3 actor's canonical transform, the plain clamp.</summary>
    private static readonly GpuTonemapSettings FalloutActor =
        BethesdaViewerDisplayTransformPolicy.Canonical(BethesdaGame.Fallout3, BethesdaViewerScenePurpose.NpcAppearance);

    /// <summary>
    ///     Exactly the purposes that take the navy take the setting. Near miss: a classic level (a world) or a world
    ///     reference drawn over the person's color.
    /// </summary>
    [Theory]
    [InlineData((int)BethesdaViewerScenePurpose.RawNif, true)]
    [InlineData((int)BethesdaViewerScenePurpose.ClassicMesh, true)]
    [InlineData((int)BethesdaViewerScenePurpose.NpcAppearance, true)]
    [InlineData((int)BethesdaViewerScenePurpose.CreatureAppearance, true)]
    [InlineData((int)BethesdaViewerScenePurpose.ClassicLevel, false)]
    [InlineData((int)BethesdaViewerScenePurpose.WorldReference, false)]
    [InlineData((int)BethesdaViewerScenePurpose.Unspecified, false)]
    public void TheNavysPurposesTakeTheSetting(int purposeValue, bool takes)
    {
        var purpose = (BethesdaViewerScenePurpose)purposeValue;
        Assert.Equal(takes, BethesdaViewerPresentationPolicy.TakesViewerBackdrop(purpose));
        Assert.Equal(
            takes,
            BethesdaViewerPresentationPolicy.ResolveSceneClearColor(purpose) ==
            BethesdaViewerPresentationPolicy.NavySceneClearColor);
        if (!takes)
        {
            Assert.Equal(
                BethesdaViewerPresentationPolicy.ResolveSceneClearColor(purpose),
                BethesdaViewerPresentationPolicy.ResolveSceneClearColor(purpose, GreenGray, Aces));
        }
    }

    /// <summary>
    ///     Nothing set is today's navy exactly, by the constant, for every purpose that takes the setting; the image
    ///     kind clears to the navy too (the picture is drawn over it, and a missing picture leaves it). Catches a
    ///     default that drifts from the constant the navy tests pin.
    /// </summary>
    [Theory]
    [InlineData((int)BethesdaViewerScenePurpose.RawNif)]
    [InlineData((int)BethesdaViewerScenePurpose.ClassicMesh)]
    [InlineData((int)BethesdaViewerScenePurpose.NpcAppearance)]
    public void NavyAndImage_ClearToTheNavyConstant(int purposeValue)
    {
        var purpose = (BethesdaViewerScenePurpose)purposeValue;
        Assert.Equal(
            BethesdaViewerPresentationPolicy.NavySceneClearColor,
            BethesdaViewerPresentationPolicy.ResolveSceneClearColor(purpose, ViewerBackdrop.Navy, Aces));
        Assert.Equal(
            BethesdaViewerPresentationPolicy.NavySceneClearColor,
            BethesdaViewerPresentationPolicy.ResolveSceneClearColor(purpose, SomeImage, Aces));
    }

    /// <summary>
    ///     Choosing #1A1A2E as a color gives the navy constant to five decimals: the inverse is the rule the constant
    ///     was made by. Near miss: a clear of 26/255 directly (too dark after the tonemap, the constant's own warning).
    /// </summary>
    [Fact]
    public void TheNavyAsAColor_IsTheNavyConstant()
    {
        var clear = BethesdaViewerPresentationPolicy.SceneClearForDisplayColor(ViewerBackdrop.NavyRgb, Aces);
        var navy = BethesdaViewerPresentationPolicy.NavySceneClearColor;

        Assert.Equal(navy.X, clear.X, 5);
        Assert.Equal(navy.Y, clear.Y, 5);
        Assert.Equal(navy.Z, clear.Z, 5);
        Assert.Equal(1f, clear.W);
        Assert.NotEqual(26f / 255f, clear.X, 2);
    }

    /// <summary>
    ///     NPC-FACE-2 test (d): under the Fallout 3 actor's plain clamp, #1A1A2E is cleared as (26, 26, 46) / 255
    ///     exactly, for the color kind and for the navy fallback (the navy kind and the image kind), so the clamp shows
    ///     the same 26, 26, 46 that GammaAces shows of the constant. Near miss: the GammaAces inverse kept under the
    ///     clamp would display as 37, 37, 54. An Oblivion actor (canonical GammaAces) keeps 0.14683776, 0.14683776,
    ///     0.21248831.
    /// </summary>
    [Fact]
    public void UnderTheFalloutActorClamp_TheNavyIsItsOwnBytes()
    {
        var purpose = BethesdaViewerScenePurpose.NpcAppearance;
        var bytes = new Vector4(26f / 255f, 26f / 255f, 46f / 255f, 1f);
        Assert.Equal(GpuTonemapMode.LegacyClamp, FalloutActor.Mode);

        Assert.Equal(bytes, BethesdaViewerPresentationPolicy.SceneClearForDisplayColor(ViewerBackdrop.NavyRgb,
            FalloutActor));
        Assert.Equal(bytes, BethesdaViewerPresentationPolicy.ResolveSceneClearColor(purpose, NavyAsAColor,
            FalloutActor));
        Assert.Equal(bytes, BethesdaViewerPresentationPolicy.ResolveSceneClearColor(purpose, ViewerBackdrop.Navy,
            FalloutActor));
        Assert.Equal(bytes, BethesdaViewerPresentationPolicy.ResolveSceneClearColor(purpose, SomeImage,
            FalloutActor));
        Assert.Equal(new[] { 26, 26, 46 }, ShownByTheClamp(
            BethesdaViewerPresentationPolicy.ResolveSceneClearColor(purpose, ViewerBackdrop.Navy, FalloutActor)));

        var navy = BethesdaViewerPresentationPolicy.NavySceneClearColor;
        Assert.Equal(new[] { 37, 37, 54 }, ShownByTheClamp(navy));

        var oblivion = BethesdaViewerDisplayTransformPolicy.Canonical(BethesdaGame.Oblivion, purpose);
        var gammaAcesNavy = new Vector4(0.14683776f, 0.14683776f, 0.21248831f, 1f);
        Assert.Equal(gammaAcesNavy, BethesdaViewerPresentationPolicy.ResolveSceneClearColor(purpose,
            ViewerBackdrop.Navy, oblivion));
        Assert.Equal(gammaAcesNavy, BethesdaViewerPresentationPolicy.ResolveSceneClearColor(purpose, SomeImage,
            oblivion));
        Assert.Equal(gammaAcesNavy, BethesdaViewerPresentationPolicy.ResolveSceneClearColor(purpose,
            ViewerBackdrop.Navy, Aces));
    }

    /// <summary>
    ///     Under the clamp every chosen color is its own bytes over 255, channel for channel (red to X, green to Y,
    ///     blue to Z), and the clamp shows them back unchanged. Near miss: the GammaAces inverse, which differs for
    ///     every byte but 0 and 255.
    /// </summary>
    [Fact]
    public void UnderTheFalloutActorClamp_AColorIsItsOwnBytes()
    {
        var clear = BethesdaViewerPresentationPolicy.ResolveSceneClearColor(
            BethesdaViewerScenePurpose.CreatureAppearance, GreenGray,
            BethesdaViewerDisplayTransformPolicy.Canonical(BethesdaGame.FalloutNewVegas,
                BethesdaViewerScenePurpose.CreatureAppearance));

        Assert.Equal(new Vector4(0x2E / 255f, 0x4A / 255f, 0x2E / 255f, 1f), clear);
        Assert.Equal(new[] { 0x2E, 0x4A, 0x2E }, ShownByTheClamp(clear));
        Assert.NotEqual(clear, BethesdaViewerPresentationPolicy.SceneClearForDisplayColor(0x2E4A2Eu, Aces));
    }

    /// <summary>
    ///     Every display byte 0 to 255 survives the round trip: the GammaAces display transform (the formula the navy
    ///     tests apply) of the inverse rounds back to the same byte. Catches the wrong root of the quadratic, a
    ///     missing 2.2 decode or encode, and a clamp that loses white.
    /// </summary>
    [Fact]
    public void EveryDisplayByte_RoundTripsThroughTheTonemap()
    {
        for (var value = 0; value <= 255; value++)
        {
            var scene = BethesdaViewerPresentationPolicy.InverseGammaAces(value / 255f);
            Assert.Equal(value, (int)MathF.Round(ApplyGammaAces(scene) * 255f));
        }

        Assert.Equal(0f, BethesdaViewerPresentationPolicy.InverseGammaAces(float.NaN));
        Assert.Equal(0f, BethesdaViewerPresentationPolicy.InverseGammaAces(-1f));
    }

    /// <summary>
    ///     The chosen color's channels go to the right components: red to X, green to Y, blue to Z. Near miss: the
    ///     BGR order of the swap chain.
    /// </summary>
    [Fact]
    public void ColorChannels_KeepTheirOrder()
    {
        var clear = BethesdaViewerPresentationPolicy.ResolveSceneClearColor(
            BethesdaViewerScenePurpose.RawNif,
            new ViewerBackdrop(ViewerBackdropKind.Color, 0xFF0000u, null, null),
            Aces);

        Assert.Equal(new Vector3(1f, 0f, 0f), new Vector3(
            MathF.Round(ApplyGammaAces(clear.X), 4),
            MathF.Round(ApplyGammaAces(clear.Y), 4),
            MathF.Round(ApplyGammaAces(clear.Z), 4)));
    }

    /// <summary>The GammaAces display transform as BethesdaViewerPresentationPolicyTests applies it.</summary>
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

    /// <summary>The bytes the plain clamp (tonemap.frag.hlsl mode 0, saturate) shows for a scene clear.</summary>
    private static int[] ShownByTheClamp(Vector4 clear) =>
    [
        (int)MathF.Round(Math.Clamp(clear.X, 0f, 1f) * 255f),
        (int)MathF.Round(Math.Clamp(clear.Y, 0f, 1f) * 255f),
        (int)MathF.Round(Math.Clamp(clear.Z, 0f, 1f) * 255f)
    ];
}
