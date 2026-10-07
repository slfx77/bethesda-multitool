using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Localization;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>Pins what the gallery's context menu copies, in which order, and that its captions exist in the English resources.</summary>
public sealed class AssetCopyCommandsTests
{
    /// <summary>A file in a folder offers its name, then its source-relative path.</summary>
    [Fact]
    public void For_OffersTheNameThenTheSourceRelativePath()
    {
        using var fs = new FakeGameFileSystem((@"ARENA2\TEXTURE.000", 10));
        var root = AssetTreeBuilder.Build(fs, "root");
        var leaf = Assert.Single(Assert.Single(root.Children).Children);

        var commands = AssetCopyCommands.For(leaf);

        Assert.Equal(new[]
        {
            new AssetCopyCommand("AssetGallery_CopyName", "TEXTURE.000"),
            new AssetCopyCommand("AssetGallery_CopyPath", @"ARENA2\TEXTURE.000")
        }, commands);
    }

    /// <summary>A file at the source root still offers its path, which there equals its name.</summary>
    [Fact]
    public void For_ARootLevelFileStillOffersItsPath()
    {
        using var fs = new FakeGameFileSystem(("GLOBAL.BSA", 10));
        var leaf = Assert.Single(AssetTreeBuilder.Build(fs, "root").Children);

        Assert.Equal(new[] { "GLOBAL.BSA", "GLOBAL.BSA" }, AssetCopyCommands.For(leaf).Select(command => command.Text));
    }

    /// <summary>The source root has no relative path, so only its name can be copied.</summary>
    [Fact]
    public void For_TheSourceRootOffersOnlyItsName()
    {
        using var fs = new FakeGameFileSystem(("a.dds", 1));

        var command = Assert.Single(AssetCopyCommands.For(AssetTreeBuilder.Build(fs, "Arena")));

        Assert.Equal(new AssetCopyCommand("AssetGallery_CopyName", "Arena"), command);
        Assert.Throws<ArgumentNullException>(() => AssetCopyCommands.For(null!));
    }

    /// <summary>
    ///     Every caption the asset browser UX additions bind exists in the embedded English resources, is not
    ///     blank, and uses no em or en dash. The menu captions are read by key at run time, the rest through
    ///     RuntimeLocalization.Uid, so a missing key would otherwise only show up in the running GUI.
    /// </summary>
    [Theory]
    [InlineData(AssetCopyCommands.CopyNameKey)]
    [InlineData(AssetCopyCommands.CopyPathKey)]
    [InlineData("AssetTypeFilter_Scope.Text")]
    [InlineData("AssetPreview_SpriteSheet.Content")]
    [InlineData("AssetPreview_SpriteSheet.[using:Microsoft.UI.Xaml.Controls]ToolTipService.ToolTip")]
    [InlineData("AssetPreview_Sheet")]
    [InlineData("AssetPreview_SheetTooLarge")]
    public void Captions_ExistInTheEnglishResources(string key)
    {
        Assert.True(EnglishResources.All.TryGetValue(key, out var text), key);
        Assert.False(string.IsNullOrWhiteSpace(text), key);
        Assert.DoesNotContain((char)0x2014, text);
        Assert.DoesNotContain((char)0x2013, text);
    }
}
