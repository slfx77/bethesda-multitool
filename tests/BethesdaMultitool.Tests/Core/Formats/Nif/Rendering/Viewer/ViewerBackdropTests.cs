using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Viewer;

/// <summary>The Viewer background setting's typed color and its environment rule.</summary>
public sealed class ViewerBackdropTests
{
    [Fact]
    public void LegacyNavyDisplaysTheDefaultColorWhileImageRemembersItsChosenColor()
    {
        var legacy = new ViewerBackdrop(ViewerBackdropKind.Navy, 0x8A60BE, null, null);
        Assert.Equal(ViewerBackdrop.NavyRgb, legacy.DisplayedRgb);
        Assert.Equal(0x8A60BEu, (legacy with { Kind = ViewerBackdropKind.Image }).DisplayedRgb);
    }

    private static readonly string[] MalformedHex =
    [
        "", " ", "#", "#1A1A2", "#1A1A2E0", "1A1A2", "#1A1A2G", "#FFF", "#FF1A1A2E", "##1A1A2E", "0x1A1A2E", "navy",
        "#1A 1A2E", "+1A1A2E"
    ];

    /// <summary>
    ///     Six hexadecimal digits with or without one '#', either case, spaces around them ignored, are read exactly.
    ///     Catches a reader that drops the '#' rule, reads the channels in another order, or is case sensitive.
    /// </summary>
    [Theory]
    [InlineData("#1A1A2E", 0x1A1A2Eu)]
    [InlineData("1a1a2e", 0x1A1A2Eu)]
    [InlineData("  #00ff80 ", 0x00FF80u)]
    [InlineData("#000000", 0x000000u)]
    [InlineData("FFFFFF", 0xFFFFFFu)]
    [InlineData("#123456", 0x123456u)]
    public void SixDigits_AreRead(string text, uint expected)
    {
        Assert.True(ViewerBackdrop.TryParseHex(text, out var rgb));
        Assert.Equal(expected, rgb);
    }

    /// <summary>
    ///     Near misses: five or seven digits, a letter past F, three-digit and alpha forms, two '#', a 0x prefix, a
    ///     name, a space inside and a sign are all refused (a malformed color never becomes a color).
    /// </summary>
    [Fact]
    public void MalformedColors_AreRefused()
    {
        foreach (var text in MalformedHex)
        {
            Assert.False(ViewerBackdrop.TryParseHex(text, out var rgb), text);
            Assert.Equal(0u, rgb);
        }

        Assert.False(ViewerBackdrop.TryParseHex(null, out _));
    }

    /// <summary>
    ///     Fix list M1: showing the card must not save. Another valid color typed is saved; near misses, none saved:
    ///     the card's own text arriving late (TextChanged is raised after the code that set it returned), the stored
    ///     color typed again (in another case too), a partial text, an empty box.
    /// </summary>
    [Fact]
    public void TypedColor_IsSavedOnlyWhenThePersonChoseAnother()
    {
        Assert.True(ViewerBackdrop.ShouldSaveTypedColor("#2E4A2E", ViewerBackdrop.NavyRgb, "#1A1A2E", out var rgb));
        Assert.Equal(0x2E4A2Eu, rgb);

        Assert.False(ViewerBackdrop.ShouldSaveTypedColor("#1A1A2E", 0x2E4A2Eu, "#1A1A2E", out rgb));
        Assert.Equal(0u, rgb);
        Assert.False(ViewerBackdrop.ShouldSaveTypedColor("#1A1A2E", ViewerBackdrop.NavyRgb, null, out _));
        Assert.False(ViewerBackdrop.ShouldSaveTypedColor("1a1a2e", ViewerBackdrop.NavyRgb, "#1A1A2E", out _));
        Assert.False(ViewerBackdrop.ShouldSaveTypedColor("#2E4A2", ViewerBackdrop.NavyRgb, "#1A1A2E", out _));
        Assert.False(ViewerBackdrop.ShouldSaveTypedColor("", ViewerBackdrop.NavyRgb, "#1A1A2E", out _));
    }

    /// <summary>The written form is '#' and six upper-case digits; the bits above 24 are dropped.</summary>
    [Fact]
    public void ToHex_WritesSixUpperCaseDigits()
    {
        Assert.Equal("#1A1A2E", ViewerBackdrop.ToHex(ViewerBackdrop.NavyRgb));
        Assert.Equal("#00FF80", ViewerBackdrop.ToHex(0x00FF80u));
        Assert.Equal("#000001", ViewerBackdrop.ToHex(0xFF000001u));
    }

    /// <summary>
    ///     Under any FALLOUT_VIEWER_* variable the live views draw the navy whatever is stored, so an automated capture
    ///     or a renderer override never sees the person's background; without one they draw what is stored. Near miss:
    ///     the rule reversed, or only the color kind gated.
    /// </summary>
    [Fact]
    public void ForEnvironment_GivesTheNavyUnderAViewerVariable()
    {
        var color = new ViewerBackdrop(ViewerBackdropKind.Color, 0x2E4A2Eu, null, null);
        var image = new ViewerBackdrop(ViewerBackdropKind.Image, 0x2E4A2Eu, "background-0123456789abcdef.png", "a.png");

        Assert.Same(color, ViewerBackdrop.ForEnvironment(color, defaultEnvironment: true));
        Assert.Same(image, ViewerBackdrop.ForEnvironment(image, defaultEnvironment: true));
        Assert.Equal(ViewerBackdrop.Navy, ViewerBackdrop.ForEnvironment(color, defaultEnvironment: false));
        Assert.Equal(ViewerBackdrop.Navy, ViewerBackdrop.ForEnvironment(image, defaultEnvironment: false));
    }
}
