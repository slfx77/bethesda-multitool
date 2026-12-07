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
        var image = SourceContract.Extract(row, "async Task LoadImageAsync(", "async Task OpenAsync(");
        SourceContract.AssertOrder(image, "await ResolveAsync(source, token)", "source.AcquireLease()",
            "Task.Run(", "AssetThumbnailSource.TryRender(", "token.IsCancellationRequested", "target.Source =");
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
}
