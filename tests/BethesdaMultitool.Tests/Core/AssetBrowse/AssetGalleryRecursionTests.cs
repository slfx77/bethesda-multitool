using BethesdaMultitool.Core.AssetBrowse;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Pins how the Include subfolders choice is kept in the workflow settings: on unless the store says exactly
///     "false", under its own key beside the view mode and the sort.
/// </summary>
public sealed class AssetGalleryRecursionTests
{
    /// <summary>
    ///     Only the exact spelling the writer uses turns it off; an absent key and every other spelling read as on
    ///     (the owner asked for on by default). Near miss: bool.TryParse, which reads "False" as off.
    /// </summary>
    /// <param name="stored">The stored text.</param>
    /// <param name="expected">The choice it reads as.</param>
    [Theory]
    [InlineData("false", false)]
    [InlineData("true", true)]
    [InlineData("False", true)]
    [InlineData("0", true)]
    [InlineData("", true)]
    [InlineData("no", true)]
    public void Parse_ReadsOnlyTheExactOffSpelling(string stored, bool expected)
    {
        Assert.Equal(expected, AssetGalleryRecursion.Parse(new Dictionary<string, string>
        {
            [AssetGalleryRecursion.SettingsKey] = stored
        }));
    }

    /// <summary>An absent key, or only the neighbors' keys, reads as on.</summary>
    [Fact]
    public void Parse_AbsentIsOn()
    {
        Assert.True(AssetGalleryRecursion.Parse(new Dictionary<string, string>()));
        Assert.True(AssetGalleryRecursion.Parse(new Dictionary<string, string>
        {
            ["Browser.Assets.Images.ViewMode"] = "list",
            [AssetGallerySort.SettingsKey] = "size:ascending"
        }));
    }

    /// <summary>Both values round-trip through the one setting, under the key beside the view mode.</summary>
    [Fact]
    public void ToSetting_RoundTripsBothValues()
    {
        Assert.Equal("Browser.Assets.Images.Recursive", AssetGalleryRecursion.SettingsKey);
        foreach (var recursive in new[] { true, false })
        {
            var setting = AssetGalleryRecursion.ToSetting(recursive);
            Assert.Equal(AssetGalleryRecursion.SettingsKey, setting.Key);
            Assert.Equal(recursive, AssetGalleryRecursion.Parse(new Dictionary<string, string>
            {
                [setting.Key] = setting.Value
            }));
        }

        Assert.Equal("false", AssetGalleryRecursion.ToSetting(false).Value);
        Assert.Equal("true", AssetGalleryRecursion.ToSetting(true).Value);
    }

    /// <summary>
    ///     The box is shown only where it changes the listing: a scope with a folder child. A leaf folder, a root with
    ///     only files and an archive opened as a source without folders hide it; a folder holding one folder, a root
    ///     with a folder and an archive with folders show it; before a scope it is hidden. Near misses: a rule that
    ///     looks at the source root (shown in a leaf folder) or at any child (shown in a folder of files only).
    /// </summary>
    [Fact]
    public void AppliesTo_IsAScopeWithAFolderChild()
    {
        using var install = new FakeGameFileSystem(("top.esm", 1), (@"meshes\a\b.nif", 2), (@"meshes\c.nif", 3));
        var root = AssetTreeBuilder.Build(install, "Data");
        var meshes = root.Children[0];
        var leaf = meshes.Children[0];
        Assert.Equal(@"meshes\a", leaf.VirtualPath);
        using var files = new FakeGameFileSystem(("a.dds", 1), ("b.nif", 2));
        using var flatArchive = new FakeGameFileSystem(("WALL.IMG", 1), ("MUSIC.VOC", 2));
        using var nestedArchive = new FakeGameFileSystem(("WALL.IMG", 1), (@"MAPS\CITY.MIF", 2));

        Assert.True(AssetGalleryRecursion.AppliesTo(root));
        Assert.True(AssetGalleryRecursion.AppliesTo(meshes));
        Assert.False(AssetGalleryRecursion.AppliesTo(leaf));
        Assert.False(AssetGalleryRecursion.AppliesTo(AssetTreeBuilder.Build(files, "Data")));
        Assert.False(AssetGalleryRecursion.AppliesTo(AssetTreeBuilder.Build(flatArchive, "GLOBAL.BSA")));
        Assert.True(AssetGalleryRecursion.AppliesTo(AssetTreeBuilder.Build(nestedArchive, "GLOBAL.BSA")));
        Assert.False(AssetGalleryRecursion.AppliesTo(null));
    }

    /// <summary>
    ///     A plugin's actor scope hides the box: the projection's scope is then the plugin, which holds no folder
    ///     (actors are not its children). Near miss: a rule that reads the folder the plugin sits in.
    /// </summary>
    [Fact]
    public async Task AppliesTo_IsFalseInAnActorScope()
    {
        var (root, plugin) = AssetActorBranchTests.PluginTree();
        var branch = AssetActorBranch.Create(plugin, AssetActorBranchTests.Rows(), AssetActorBranchTests.Races);
        await using var fixture = new RecursionFixture(root);
        await fixture.PublishAsync();
        using var gallery = new AssetGalleryProjection(new AssetTreeSelection(fixture.Browser.Current!), "",
            AssetKindFilter.All, recursive: true);

        Assert.True(gallery.TryShowScope(plugin, branch));

        Assert.Same(branch, gallery.Actors);
        Assert.False(AssetGalleryRecursion.AppliesTo(gallery.Folder));
    }
}
