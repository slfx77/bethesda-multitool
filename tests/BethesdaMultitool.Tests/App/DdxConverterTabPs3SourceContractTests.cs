using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     Source pins for the DDX converter tab's scan (App/** builds only in the Windows target, so it cannot run
///     headless): a New Vegas PlayStation 3 container, which <c>DdxHeaderFormat.Describe</c> names <c>3PZO</c> (tested
///     for real in Ps3TexturePathTests), is selected by default like a 3XDO or 3XDR row and counted in the status line
///     only when a folder holds one, so an Xbox 360 folder's line reads exactly as before.
///     The conversion it starts is <c>DdxConverter.ConvertSelectedFilesAsync</c>, tested for real there too.
/// </summary>
public sealed class DdxConverterTabPs3SourceContractTests
{
    [Fact]
    public void Scan_SelectsAndCountsPs3Containers()
    {
        var source = SourceContract.ReadAppSource("DdxConverterTab.xaml.cs");

        Assert.Contains("IsSelected = formatDesc is DdxHeaderFormat.Xdo or DdxHeaderFormat.Xdr or DdxHeaderFormat.Pzo",
            source, StringComparison.Ordinal);
        Assert.Contains("var pzoCount = _ddxFiles.Count(f => f.FormatDescription == DdxHeaderFormat.Pzo);", source,
            StringComparison.Ordinal);
        Assert.Contains("StatusTextBlock.Text = pzoCount == 0", source, StringComparison.Ordinal);
        Assert.Contains("? $\"Found {_ddxFiles.Count} DDX files. {xdoCount} 3XDO, {xdrCount} 3XDR.\"", source,
            StringComparison.Ordinal);
        Assert.Contains("{xdoCount} 3XDO, {xdrCount} 3XDR, {pzoCount} 3PZO.", source, StringComparison.Ordinal);
    }
}
