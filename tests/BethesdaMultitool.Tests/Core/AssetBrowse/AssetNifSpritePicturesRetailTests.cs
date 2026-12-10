using System.Buffers.Binary;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>; skipped when the data is missing): the Assets preview's sprite pictures on retail
///     data. The PC New Vegas <c>Fallout - Meshes.bsa</c> is opened alone, as Explore opens a lone archive, and the
///     Goodsprings saloon sign is saved as four isometric pictures at 256 pixels.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class AssetNifSpritePicturesRetailTests : IDisposable
{
    private const string Model = @"meshes\architecture\goodsprings\nv_gs-saloon-sign.nif";

    private readonly string _root = Directory.CreateTempSubdirectory("bmt-assets-sprites-retail-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    /// <summary>
    ///     Four non-empty PNGs whose longest edge is 256 pixels are written under the chosen stem's isometric names, and
    ///     the chosen file is gone. Near miss: four empty or missing views of a model the preview draws.
    /// </summary>
    [Fact]
    public async Task The_saloon_sign_saves_four_isometric_pictures()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var meshes = RealAssetPaths.NewVegasBuilds.Steam2022("Fallout - Meshes.bsa");
        Assert.SkipWhen(meshes is null, RealAssetPaths.SkipMessage("The New Vegas PC Fallout - Meshes.bsa"));
        using var session = AssetBrowseSession.OpenArchive(meshes!);
        var node = Find(session.Root, Model);
        var chosen = Path.Combine(_root, "saloon-sign.png");
        File.WriteAllBytes(chosen, []);

        var written = await AssetNifSpritePictures.RenderAsync(session, node, chosen, 256,
            AssetSpriteViews.ToCamera(AssetSpriteViewSet.Isometric, 30), null, TestContext.Current.CancellationToken);

        Assert.Equal(
            new[] { "saloon-sign_ne.png", "saloon-sign_nw.png", "saloon-sign_sw.png", "saloon-sign_se.png" },
            written.Select(static path => Path.GetFileName(path)).ToArray());
        foreach (var path in written)
        {
            var bytes = File.ReadAllBytes(path);
            Assert.True(bytes.Length > 24);
            Assert.Equal((byte)0x89, bytes[0]);
            Assert.Equal("PNG"u8.ToArray(), bytes[1..4]);
            var width = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(16, 4));
            var height = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(20, 4));
            Assert.Equal(256, Math.Max(width, height));
        }

        Assert.False(File.Exists(chosen));
    }

    /// <summary>The node at a backslash path below the tree's root, folder by folder.</summary>
    private static AssetNode Find(AssetNode root, string path)
    {
        var node = root;
        foreach (var part in path.Split('\\'))
        {
            node = Assert.Single(node.Children, child => child.Name.Equals(part, StringComparison.OrdinalIgnoreCase));
        }

        return node;
    }
}
