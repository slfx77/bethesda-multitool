using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Viewer;

/// <summary>
///     The live frame's clear with the Viewer background setting: which purposes take it, and the scene value that
///     makes the chosen color show as itself. Every standalone scene ends with the plain clamp (owner ruling of
///     December 17, 2026), which shows a scene value from 0 to 1 as itself, so that value is the color's bytes over
///     255. No case sets an environment variable; the override cases are BethesdaViewerDisplayTransformOverrideTests.
/// </summary>
public sealed class ViewerBackdropClearColorTests
{
    private static readonly ViewerBackdrop GreenGray = new(ViewerBackdropKind.Color, 0x2E4A2Eu, null, null);

    private static readonly ViewerBackdrop SomeImage =
        new(ViewerBackdropKind.Image, 0x2E4A2Eu, "background-0123456789abcdef.png", "a.png");

    private static readonly ViewerBackdrop NavyAsAColor =
        new(ViewerBackdropKind.Color, ViewerBackdrop.NavyRgb, null, null);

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
    ///     NPC-FACE-2 test (d): #1A1A2E is cleared as (26, 26, 46) / 255 exactly, for the color kind and for the navy
    ///     fallback (the navy kind and the image kind), and the clamp shows 26, 26, 46. Near miss: the former GammaAces
    ///     clear of the navy (0.14683776, 0.14683776, 0.21248831), which the clamp would show as 37, 37, 54.
    /// </summary>
    [Fact]
    public void TheNavyIsItsOwnBytes()
    {
        var purpose = BethesdaViewerScenePurpose.NpcAppearance;
        var bytes = new Vector4(26f / 255f, 26f / 255f, 46f / 255f, 1f);

        Assert.Equal(bytes, BethesdaViewerPresentationPolicy.NavySceneClearColor);
        Assert.Equal(bytes, BethesdaViewerPresentationPolicy.SceneClearForDisplayColor(ViewerBackdrop.NavyRgb));
        Assert.Equal(bytes, BethesdaViewerPresentationPolicy.ResolveSceneClearColor(purpose, NavyAsAColor));
        Assert.Equal(bytes, BethesdaViewerPresentationPolicy.ResolveSceneClearColor(purpose, ViewerBackdrop.Navy));
        Assert.Equal(bytes, BethesdaViewerPresentationPolicy.ResolveSceneClearColor(purpose, SomeImage));
        Assert.Equal(new[] { 26, 26, 46 }, ShownByTheClamp(
            BethesdaViewerPresentationPolicy.ResolveSceneClearColor(purpose, ViewerBackdrop.Navy)));

        var formerGammaAcesNavy = new Vector4(0.14683776f, 0.14683776f, 0.21248831f, 1f);
        Assert.Equal(new[] { 37, 37, 54 }, ShownByTheClamp(formerGammaAcesNavy));
    }

    /// <summary>
    ///     Every chosen color is its own bytes over 255, channel for channel (red to X, green to Y, blue to Z), and the
    ///     clamp shows them back unchanged. Near miss: the navy kept for a chosen color.
    /// </summary>
    [Fact]
    public void AColorIsItsOwnBytes()
    {
        var clear = BethesdaViewerPresentationPolicy.ResolveSceneClearColor(
            BethesdaViewerScenePurpose.CreatureAppearance, GreenGray);

        Assert.Equal(new Vector4(0x2E / 255f, 0x4A / 255f, 0x2E / 255f, 1f), clear);
        Assert.Equal(new[] { 0x2E, 0x4A, 0x2E }, ShownByTheClamp(clear));
        Assert.NotEqual(BethesdaViewerPresentationPolicy.NavySceneClearColor, clear);
    }

    /// <summary>
    ///     Every display byte 0 to 255 survives the round trip in each channel: the clamp shows the clear back as the
    ///     same byte. Catches a lost bit, a byte scaled by another divisor and a clamp that loses white.
    /// </summary>
    [Fact]
    public void EveryDisplayByte_RoundTripsThroughTheClamp()
    {
        for (var value = 0; value <= 255; value++)
        {
            var rgb = ((uint)value << 16) | ((uint)(255 - value) << 8) | (uint)value;
            var clear = BethesdaViewerPresentationPolicy.SceneClearForDisplayColor(rgb);
            Assert.Equal(new[] { value, 255 - value, value }, ShownByTheClamp(clear));
            Assert.Equal(1f, clear.W);
        }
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

        Assert.Equal(new Vector4(1f, 0f, 0f, 1f), clear);
    }

    /// <summary>The bytes the plain clamp (tonemap.frag.hlsl mode 0, saturate) shows for a scene clear.</summary>
    private static int[] ShownByTheClamp(Vector4 clear) =>
    [
        (int)MathF.Round(Math.Clamp(clear.X, 0f, 1f) * 255f),
        (int)MathF.Round(Math.Clamp(clear.Y, 0f, 1f) * 255f),
        (int)MathF.Round(Math.Clamp(clear.Z, 0f, 1f) * 255f)
    ];
}
