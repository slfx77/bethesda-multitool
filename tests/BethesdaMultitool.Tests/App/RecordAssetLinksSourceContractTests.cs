using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

public sealed class RecordAssetLinksSourceContractTests
{
    [Fact]
    public void DestinationOwnsNavigationAfterLeavingRecords()
    {
        var row = SourceContract.ReadAppSource("RecordAssetLinks.cs");
        var reveal = SourceContract.Extract(row, "private async Task<bool> RevealAsync(", "private async Task PlayAsync(");
        SourceContract.AssertOrder(reveal, "CreateLinkedTokenSource(source.CancellationToken)",
            "rowToken.Register(request.Cancel)", "assets.RevealRecordAssetAsync(source, path,",
            "beforeNavigation.Dispose();", "request.Token.ThrowIfCancellationRequested();", "activateAssets();");
    }

    [Fact]
    public void InlinePictureUsesTheSelectedSourcesDecoderAndKeepsItsAspectRatio()
    {
        var row = SourceContract.ReadAppSource("RecordAssetLinks.cs");
        Assert.Contains("MaxWidth = 256, MaxHeight = 256, Stretch = Stretch.Uniform", row, StringComparison.Ordinal);
        // The old row's picture and the Records page's opened row draw it the same way (LoadPictureAsync).
        var image = SourceContract.Extract(row, "private async Task LoadPictureAsync(", "// The first of a field's");
        SourceContract.AssertOrder(image, "await ResolveFirstAsync(source, asset.Candidates, token)",
            "source.AcquireLease()", "Task.Run(", "AssetThumbnailSource.TryRender(", "token.IsCancellationRequested",
            "target.Source =");
        Assert.Contains("LoadPictureAsync(source, asset, value, target, row, ShowStatus, token);", row,
            StringComparison.Ordinal);
        Assert.Contains("_ = LoadPictureAsync(source, asset, value, image, row, ShowStatus, lifetime.Token);", row,
            StringComparison.Ordinal);
    }

    [Fact]
    public void PictureIsReadOnlyWhileItsChevronShowsIt()
    {
        var row = SourceContract.ReadAppSource("RecordAssetLinks.cs");
        // Hidden at the start, and the one call that reads the file asks whether the picture is shown.
        Assert.Contains("var picture = new PropertyRowExpansion(false);", row, StringComparison.Ordinal);
        Assert.Equal(1, SourceContract.CountOccurrences(row, "LoadImageAsync(source, image, lifetime.Token)"));
        Assert.Contains(
            "if (image is not null && picture.IsExpanded) _ = LoadImageAsync(source, image, lifetime.Token);", row,
            StringComparison.Ordinal);
        // A press flips the state, renames the chevron, then Refresh drops the picture or reads it.
        var press = SourceContract.Extract(row, "toggle.Click +=", "row.Loaded +=");
        SourceContract.AssertOrder(press, "picture.TrySet(!picture.IsExpanded, out _);",
            "ShowToggleState(toggle, picture, value);", "Refresh();");
        // The chevron is a button with an AutomationId, named for what a press does and for which file.
        Assert.Contains("AutomationProperties.SetAutomationId(toggle, \"Records.AssetPicture.Toggle\");", row,
            StringComparison.Ordinal);
        var state = SourceContract.Extract(row, "private static void ShowToggleState(",
            "private async Task<bool> RevealAsync(");
        SourceContract.AssertOrder(state, "picture.Glyph", "RecordPictureToggle.NameKey(picture.IsExpanded), value)",
            "AutomationProperties.SetName(toggle, name);");
    }

    /// <summary>
    ///     The chevron's box hugs its glyph across (owner, review page update 141, December 8: "its hotbox is too
    ///     wide"). The Windows App SDK's SubtleButtonStyle sets no MinWidth and a 1 epx border, and both chevrons
    ///     advance 12 epx at size 12 in Segoe Fluent Icons and in Segoe MDL2 Assets, its fallback on Windows 10, so
    ///     the box is 12 + 0 + 0 (side padding) + 1 + 1 (border) = 14 epx wide, down from 24 (MinWidth 24 over
    ///     12 + 4 + 4 + 1 + 1 = 22); it stays 24 epx tall. The path starts 5 epx after it, where the 24 epx circle on
    ///     the chevron's middle (WCAG 2.2, 2.5.8, spacing of a target under 24 epx) ends: 12 - 14 / 2 = 5.
    ///     Near miss: MinWidth 24 brings the 24 epx box back and side padding 4 widens it to 22 epx; ColumnSpacing 4
    ///     puts the path 1 epx inside the circle; a border or focus visual set on the chevron changes its width or
    ///     drops the style's focus frame.
    /// </summary>
    [Fact]
    public void PictureChevronHugsItsGlyphAcrossAndStaysATallTarget()
    {
        var row = SourceContract.ReadAppSource("RecordAssetLinks.cs");
        var toggle = SourceContract.Extract(row, "private static Button PictureToggle()",
            "private static void ShowToggleState(");
        SourceContract.AssertOrderIgnoringWhitespace(toggle, "Content = new FontIcon { FontSize = 12 },",
            "Style = (Style)Application.Current.Resources[\"SubtleButtonStyle\"],",
            "Padding = new Thickness(0, 2, 0, 2), MinWidth = 14, MinHeight = 24,");
        Assert.DoesNotContain("MinWidth = 24", toggle, StringComparison.Ordinal);
        Assert.DoesNotContain("BorderThickness", toggle, StringComparison.Ordinal);
        Assert.DoesNotContain("FocusVisual", toggle, StringComparison.Ordinal);
        var line = SourceContract.Extract(row, "private static Grid PathLine(",
            "private static Button PictureToggle()");
        SourceContract.AssertContainsIgnoringWhitespace(
            "new Grid { ColumnSpacing = 5, HorizontalAlignment = HorizontalAlignment.Left };", line);
    }
}
