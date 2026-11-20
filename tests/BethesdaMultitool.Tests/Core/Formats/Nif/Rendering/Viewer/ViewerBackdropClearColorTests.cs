using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Viewer;

/// <summary>
///     The live frame's clear with the Viewer background setting: which purposes take it, and the inverse of GammaAces
///     that makes the chosen color show as itself.
/// </summary>
public sealed class ViewerBackdropClearColorTests
{
    private static readonly ViewerBackdrop GreenGray = new(ViewerBackdropKind.Color, 0x2E4A2Eu, null, null);

    private static readonly ViewerBackdrop SomeImage =
        new(ViewerBackdropKind.Image, 0x2E4A2Eu, "background-0123456789abcdef.png", "a.png");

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
                BethesdaViewerPresentationPolicy.ResolveSceneClearColor(purpose, GreenGray));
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
            BethesdaViewerPresentationPolicy.ResolveSceneClearColor(purpose, ViewerBackdrop.Navy));
        Assert.Equal(
            BethesdaViewerPresentationPolicy.NavySceneClearColor,
            BethesdaViewerPresentationPolicy.ResolveSceneClearColor(purpose, SomeImage));
    }

    /// <summary>
    ///     Choosing #1A1A2E as a color gives the navy constant to five decimals: the inverse is the rule the constant
    ///     was made by. Near miss: a clear of 26/255 directly (too dark after the tonemap, the constant's own warning).
    /// </summary>
    [Fact]
    public void TheNavyAsAColor_IsTheNavyConstant()
    {
        var clear = BethesdaViewerPresentationPolicy.SceneClearForDisplayColor(ViewerBackdrop.NavyRgb);
        var navy = BethesdaViewerPresentationPolicy.NavySceneClearColor;

        Assert.Equal(navy.X, clear.X, 5);
        Assert.Equal(navy.Y, clear.Y, 5);
        Assert.Equal(navy.Z, clear.Z, 5);
        Assert.Equal(1f, clear.W);
        Assert.NotEqual(26f / 255f, clear.X, 2);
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
            new ViewerBackdrop(ViewerBackdropKind.Color, 0xFF0000u, null, null));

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
}
