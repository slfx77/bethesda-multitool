using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>; skipped when the data is missing): Model details' texture source of the person's
///     choosing on retail data. The Xbox 360 New Vegas <c>Fallout - Meshes.bsa</c> is opened alone, as Explore opens a
///     lone archive, and its eye chart sign is previewed with the PC retail <c>Fallout - Textures.bsa</c> chosen: the
///     clutter textures that model names are in that archive (and not in <c>Fallout - Textures2.bsa</c>).
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class AssetNifTextureOverrideRetailTests
{
    private const string Model = @"meshes\clutter\signs\eyechart01.nif";

    /// <summary>
    ///     The chosen PC archive heads the stated list and the scene's own list, and the model's diffuse texture resolves
    ///     from it alone; the model is stated as the console's big-endian form. Near miss: the chosen archive listed but
    ///     placed after the console's own sources.
    /// </summary>
    [Fact]
    public void The_xbox_eye_chart_reads_its_textures_from_the_chosen_pc_archive()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var meshes = RealAssetPaths.NewVegasBuilds.X360Final2010("Fallout - Meshes.bsa");
        var textures = RealAssetPaths.NewVegasBuilds.SteamDisc2010("Fallout - Textures.bsa");
        Assert.SkipWhen(meshes is null || textures is null,
            RealAssetPaths.SkipMessage("The New Vegas Xbox 360 Fallout - Meshes.bsa and PC Fallout - Textures.bsa"));
        var token = TestContext.Current.CancellationToken;
        using var session = AssetBrowseSession.OpenArchive(meshes!);
        var node = Find(session.Root, Model);

        var preview = AssetNifPreviewSource.LoadWithDetails(session, node, token, out _, out _, [textures!]);

        Assert.False(preview.TextureOverrideRefused);
        Assert.Equal(textures, preview.TextureSources[0]);
        Assert.Equal(AssetConsoleFormat.ConsoleBigEndian, preview.HeaderFormat);
        Assert.True(Assert.IsType<NifViewerInfo>(preview.Info).BlockCount > 0);
        var scene = Assert.IsType<BethesdaViewerScene>(preview.Build.Scene);
        Assert.Equal(textures, scene.TextureSourcePaths[0]);
        var diffuse = Assert.IsType<string>(scene.MeshParts.Select(static part => part.Submesh.DiffuseTexturePath)
            .First(static path => path is not null));
        Assert.EndsWith("eyechart01.dds", diffuse, StringComparison.OrdinalIgnoreCase);
        using var chosen = new NifTextureResolver(textures!);
        Assert.NotNull(chosen.GetTexture(diffuse));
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
