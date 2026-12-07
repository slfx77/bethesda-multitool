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
}
