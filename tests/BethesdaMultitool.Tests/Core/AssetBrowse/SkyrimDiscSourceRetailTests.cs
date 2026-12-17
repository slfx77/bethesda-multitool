using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>) check that Explore reads the 2011 Skyrim disc's installed tree (the build's
///     <c>Game</c> folder, the disc's files decrypted) as it reads the Steam install: the folder planned to its Data
///     folder and Skyrim.esm, the master's dialogue with a line's text from the disc's own string tables, and a model
///     previewed from the disc's archives with every texture it names loaded.
/// </summary>
/// <remarks>
///     Measured December 17, 2026 outside the app (<c>TestOutput/matrix-plan-20261116/SK-DISC-SOURCE/oracle</c>):
///     <c>tes5_census.py</c>, a TES5 reader of its own, gives the disc's Skyrim.esm the Steam master's SHA-256 and
///     15,037 DIAL, 31,465 INFO and 17,568 CELL records; <c>sk_line.py</c> finds "I am sworn to carry your burdens."
///     at string id 0xBE6D of the disc's Skyrim_English.ILSTRINGS and the INFO 0x00060023 of the topic
///     DialogueFollowerTradeTopic whose NAM1 names it; <c>sk_model_textures.py</c> reads the iron longsword from the
///     disc's Skyrim - Meshes.bsa and finds each of the 10 .dds names it stores in the disc's Skyrim - Textures.bsa;
///     <c>archives.out.txt</c>: the disc's Meshes, Textures, Animations, Sounds and both Voices archives and its three
///     string tables equal Steam's byte for byte; its Interface, Shaders and Misc archives differ (Misc holds 9,995
///     compiled scripts where Steam's holds 10,015).
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class SkyrimDiscSourceRetailTests
{
    private const string Disc = @"Builds\The Elder Scrolls V - Skyrim (2011-10-6, Steam Disc - Final)\Game";

    private const string Model = @"meshes\weapons\iron\longsword.nif";

    private static readonly string[] ModelTextures =
    [
        @"textures\blood\bloodedge01.dds", @"textures\blood\bloodedge01_n.dds", @"textures\blood\bloodedge01add.dds",
        @"textures\cubemaps\eyecubemap.dds", @"textures\cubemaps\shinydull_e.dds",
        @"textures\weapons\iron\ironlongsword.dds", @"textures\weapons\iron\ironlongsword_em.dds",
        @"textures\weapons\iron\ironlongsword_n.dds", @"textures\weapons\iron\ironscabbards.dds",
        @"textures\weapons\iron\ironscabbards_n.dds"
    ];

    /// <summary>
    ///     The disc's tree plans to its Data folder with Skyrim.esm as the one record candidate; the master gives the
    ///     oracle's topic, line and cell counts and Lydia's trade line with its text from the disc's strings; the
    ///     Assets pane previews the iron longsword from the disc's archives, its geometry complete, every texture
    ///     source inside the disc's Data folder, every texture it names among the model's stored names and loaded,
    ///     its own diffuse texture among them.
    /// </summary>
    /// <returns>A task that completes when the disc was read.</returns>
    [Fact]
    public async Task ExploreReadsTheDiscsTreeAsTheSteamInstall()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var game = RealAssetPaths.SampleDirectory(Disc);
        Assert.SkipWhen(game is null, RealAssetPaths.SkipMessage("the 2011 Skyrim disc's Game folder"));
        var token = TestContext.Current.CancellationToken;
        var data = Path.Combine(game!, "Data");
        var master = Path.Combine(data, "Skyrim.esm");

        var plan = ExploreSourcePlanner.Create(game!, token);

        Assert.Equal((ExploreAssetSourceKind.DataDirectory, AnalysisFileType.EsmFile),
            (plan.AssetKind, plan.AnalysisType));
        Assert.Equal(Path.GetFullPath(data), Path.GetFullPath(plan.AssetPath), StringComparer.OrdinalIgnoreCase);
        Assert.Equal(Path.GetFullPath(master), Path.GetFullPath(plan.AnalysisPath!), StringComparer.OrdinalIgnoreCase);
        Assert.Equal("Skyrim.esm", Path.GetFileName(Assert.Single(plan.RecordCandidates)));

        var result = await RealAssetEsmCache.LoadAsync(master, token);
        var records = result.Records;
        Assert.Equal((15_037, 31_465, 17_568),
            (records.DialogTopics.Count, records.Dialogues.Count, records.Cells.Count));
        var topic = Assert.Single(records.DialogTopics, entry => entry.FormId == 0x00060020u);
        Assert.Equal("DialogueFollowerTradeTopic", topic.EditorId);
        var line = Assert.Single(records.Dialogues, entry => entry.FormId == 0x00060023u);
        Assert.Equal((uint?)topic.FormId, line.TopicFormId);
        Assert.Contains(line.Responses, response => response.Text == "I am sworn to carry your burdens.");

        await using var source = BethesdaBrowseSource.Open(plan, cancellationToken: token);
        var node = Assert.Single(Descendants(source.Session.Root),
            candidate => string.Equals(candidate.VirtualPath, Model, StringComparison.OrdinalIgnoreCase));
        var prepared = AssetNifPreviewSource.Load(source.Session, node, token);
        var scene = Assert.IsType<BethesdaViewerScene>(prepared.Scene);
        Assert.True(prepared.ExternalGeometry.IsComplete);
        Assert.NotEmpty(scene.MeshParts);
        Assert.True(scene.TexturePlan is not null || scene.TextureSourcePaths.Count > 0);
        var folder = Path.GetFullPath(data) + Path.DirectorySeparatorChar;
        Assert.All(scene.TextureSourcePaths, path =>
            Assert.StartsWith(folder, Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase));
        using var textures = scene.TexturePlan is { } texturePlan
            ? new NifGpuTextureResolver(texturePlan, scene.GeneratedTextures)
            : new NifGpuTextureResolver(scene.TextureSourcePaths, scene.GeneratedTextures);
        var named = scene.MeshParts.Select(part => part.Submesh.DiffuseTexturePath)
            .Where(path => !string.IsNullOrEmpty(path)).Select(path => NifTexturePathUtility.Normalize(path!))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        Assert.Contains(@"textures\weapons\iron\ironlongsword.dds", named, StringComparer.OrdinalIgnoreCase);
        Assert.All(named, path => Assert.Contains(path, ModelTextures, StringComparer.OrdinalIgnoreCase));
        Assert.DoesNotContain(named, path => textures.GetTexture(path) is null);
    }

    private static IEnumerable<AssetNode> Descendants(AssetNode node)
    {
        foreach (var child in node.Children)
        {
            yield return child;
            foreach (var descendant in Descendants(child))
            {
                yield return descendant;
            }
        }
    }
}
