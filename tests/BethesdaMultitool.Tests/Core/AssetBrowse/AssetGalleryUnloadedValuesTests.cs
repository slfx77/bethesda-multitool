using System.Globalization;
using BethesdaMultitool.Core.AssetBrowse;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Pins the Details values the gallery sorts an unmade row by (ASSET-LAZY): exactly what a new tile reports
///     (AssetGalleryItem.RowValues before the loader publishes anything), with each kind's caption and each source
///     label worked out once.
/// </summary>
public sealed class AssetGalleryUnloadedValuesTests
{
    private static readonly EnglishResourceCatalog English = new(CultureInfo.GetCultureInfo("en-US"));

    /// <summary>
    ///     An archive texture gives its name, the English kind caption, its size, no write time, no picture size, no
    ///     duration and the archive's file name. Near miss: the source label as stored (the whole path), or a picture
    ///     size read from the node (Node.ImageInfo, which a new tile does not show).
    /// </summary>
    [Fact]
    public void ForEqualsWhatANewTileReports()
    {
        var node = new AssetNode("b.dds", @"meshes\a\b.dds", AssetNodeKind.Texture, 4_096,
            @"C:\Data\Fallout - Textures.bsa")
        { ImageInfo = new AssetImageInfo(64, 64, 1) };
        var values = new AssetGalleryUnloadedValues(kind => English.GetString(AssetKindLabels.CaptionKey(kind)));

        var row = values.For(node);

        Assert.Equal(new AssetGalleryRowValues("b.dds", "Texture", 4_096, null, null, null, "Fallout - Textures.bsa"),
            row);
    }

    /// <summary>
    ///     The Folder value is the path of the folder holding the file, the same text a new tile's FolderText shows:
    ///     meshes\a for a nested file, empty at the source root. Near misses: the file's own path, or the parent's
    ///     name only (a).
    /// </summary>
    [Fact]
    public void ForNamesTheFoldersPath()
    {
        var root = new AssetNode("Data", string.Empty, AssetNodeKind.Folder, 0);
        var meshes = new AssetNode("meshes", "meshes", AssetNodeKind.Folder, 0);
        var folder = new AssetNode("a", @"meshes\a", AssetNodeKind.Folder, 0);
        var nested = new AssetNode("b.nif", @"meshes\a\b.nif", AssetNodeKind.Model, 10, @"C:\Data");
        var top = new AssetNode("c.esm", "c.esm", AssetNodeKind.Plugin, 10, @"C:\Data");
        root.AddChild(meshes);
        root.AddChild(top);
        meshes.AddChild(folder);
        folder.AddChild(nested);
        var values = new AssetGalleryUnloadedValues(kind => English.GetString(AssetKindLabels.CaptionKey(kind)));

        Assert.Equal(@"meshes\a", values.For(nested).FolderText);
        Assert.Equal(string.Empty, values.For(top).FolderText);
    }

    /// <summary>
    ///     1,000 nodes of two kinds ask the caption function twice, and the loose file's write time is kept. Near miss:
    ///     a caption per node (1,000 calls), which is the text allocation per row a large sort must not make.
    /// </summary>
    [Fact]
    public void CaptionsOncePerKind()
    {
        var calls = 0;
        var values = new AssetGalleryUnloadedValues(kind =>
        {
            calls++;
            return English.GetString(AssetKindLabels.CaptionKey(kind));
        });
        var written = new DateTime(2026, 11, 17, 2, 0, 0, DateTimeKind.Utc);
        AssetGalleryRowValues last = default;

        for (var index = 0; index < 1_000; index++)
        {
            var kind = index % 2 == 0 ? AssetNodeKind.Texture : AssetNodeKind.Model;
            var name = "n" + index.ToString(CultureInfo.InvariantCulture);
            last = values.For(new AssetNode(name, name, kind, index, @"C:\Data", written));
        }

        Assert.Equal(2, calls);
        Assert.Equal("Data", last.SourceText);
        Assert.Equal(written, last.ModifiedUtc);
        Assert.Equal(English.GetString(AssetKindLabels.CaptionKey(AssetNodeKind.Model)), last.TypeText);
    }
}
