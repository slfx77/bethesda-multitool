using System.Security.Cryptography;
using BethesdaMultitool.CLI.Commands.Analysis;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Core.WorldData;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>) check that Explore reads both Oblivion Game of the Year Edition discs and the
///     Shivering Isles disc in place, as it reads the 2006 DVD (<see cref="InstallerPluginRetailTests" />): the
///     disc's set opened at its data1.hdr, the master it plans analyzed from the mounted bytes, and a model read from
///     an archive inside the set.
/// </summary>
/// <remarks>
///     Measured December 17, 2026 outside the app (<c>TestOutput/matrix-plan-20261116/OB-GOTY-DISCS/oracle</c>): each
///     plugin extracted with its stored MD5 checked and hashed with sha256sum; disc 1's Oblivion.esm is the 2006
///     DVD's; disc 2's and the Shivering Isles disc's (with Shivering Isles' world in it) the Steam release's, as are
///     disc 2's Knights.esp and both discs' 85-byte DLCShiveringIsles.esp. <c>tes4_dialogue.py</c>, a TES4 reader
///     of its own, counted each master's DIAL, INFO and CELL records and found the pinned line and cell;
///     <c>bsa103_pick.py</c> read each model from the Steam release's copy of the same archive. <c>tes4_land.py</c>
///     counted the worlds holding cells and the exterior squares whose LAND has heights, an exterior cell without XCLC
///     at grid (0, 0) and a child world's cell taking its root world's LAND at the same grid point, as the engine
///     loads them (disc 1: 57 worlds and 27,126 squares; disc 2 and Shivering Isles: 84 and 31,835); the Maps view's
///     flat default planes, laid where a cell has no LAND heights, are not counted.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class OblivionGotyDiscRetailTests
{
    private const string Goty = "The Elder Scrolls IV - Oblivion - Game of the Year Edition (2007-8-21, PC - Final)";
    private const string ShiveringIsles = "The Elder Scrolls IV - Shivering Isles (2007-3-5, PC - Final)";

    /// <summary>
    ///     The disc's plugins are offered as the descriptor table names them, its Oblivion.esm planned and read from
    ///     the set at the measured digest, with the oracle's topic, line and cell counts and its pinned line and cell,
    ///     and a model read through the set equals the independent read. The Maps view's exterior index holds the
    ///     oracle's worlds and squares with LAND heights, and the CPU world preview draws a 4 x 4 cell square of
    ///     Tamriel; the disc folder is left unchanged.
    /// </summary>
    /// <param name="build">The disc's build.</param>
    /// <param name="disc">The disc's folder in the build; empty for a one-disc build.</param>
    /// <param name="plugins">The plugins the set holds, in name order, separated by <c>|</c>.</param>
    /// <param name="digest">The master's SHA-256.</param>
    /// <param name="topics">The master's DIAL records.</param>
    /// <param name="lines">The master's INFO records.</param>
    /// <param name="cells">The master's CELL records.</param>
    /// <param name="info">The pinned INFO's form id.</param>
    /// <param name="topic">The pinned INFO's topic.</param>
    /// <param name="text">The start of the pinned INFO's first response.</param>
    /// <param name="cell">The pinned cell's form id.</param>
    /// <param name="cellName">The pinned cell's EditorID.</param>
    /// <param name="worlds">The worlds holding cells.</param>
    /// <param name="squares">The exterior squares with LAND heights.</param>
    /// <param name="asset">The model read through the set.</param>
    /// <param name="assetDigest">The model's SHA-256.</param>
    /// <returns>A task that completes when the disc was read.</returns>
    [Theory]
    [InlineData(Goty, "Disc 1", "Oblivion.esm", "947971d205ad0232b6d798ac9e7b273c8aed7465b82f59532c89b250a533378e",
        2_871, 14_414, 30_263, 0x0018B2A8u, "ADMIREHATE", "Don't talk such rot.", 0x000149B0u, "SageGlenHollow",
        57, 27_126, @"meshes\architecture\cathedral\cathedralcloisterrec01.nif",
        "d7f385b500b2c2680442ac310ddc441419e933e08fc9737effbef8047340dcba")]
    [InlineData(Goty, "Disc 2", "DLCShiveringIsles.esp|Knights.esp|Oblivion.esm",
        "a26e21ea8c3041f8737ffb3a266129dedb7f8a88590625ecfecd5eb7f66b4a70", 3_817, 19_278, 35_494, 0x0007EA9Fu,
        "SE02Gatekeeper", "I'm glad you took my advice and killed him.", 0x00012F55u, "SENSCastleSheogorath",
        84, 31_835, @"meshes\dungeons\ruinexteriors\expasswalltower01.nif",
        "87c53b2780d0a3d5754448b60c82312a4fdfc2c6383da88c413149858702d553")]
    [InlineData(ShiveringIsles, "", "DLCShiveringIsles.esp|Oblivion.esm",
        "a26e21ea8c3041f8737ffb3a266129dedb7f8a88590625ecfecd5eb7f66b4a70", 3_817, 19_278, 35_494, 0x0007EA9Fu,
        "SE02Gatekeeper", "I'm glad you took my advice and killed him.", 0x00012F55u, "SENSCastleSheogorath",
        84, 31_835, @"meshes\dungeons\ruinexteriors\expasswalltower01.nif",
        "87c53b2780d0a3d5754448b60c82312a4fdfc2c6383da88c413149858702d553")]
    public async Task ExploreReadsTheDiscsMasterAndAModelInPlace(string build, string disc, string plugins,
        string digest,
        int topics, int lines, int cells, uint info, string topic, string text, uint cell, string cellName,
        int worlds, int squares, string asset, string assetDigest)
    {
        ArgumentNullException.ThrowIfNull(plugins);
        BucketBTestGuard.SkipUnlessEnabled();
        var header = RealAssetPaths.SampleFile(Path.Combine("Builds", build, disc, "data1.hdr"));
        Assert.SkipWhen(header is null, RealAssetPaths.SkipMessage($"{build} {disc}"));
        var root = Path.GetDirectoryName(header)!;
        var before = DiscFiles(root);
        var token = TestContext.Current.CancellationToken;
        var plan = ExploreSourcePlanner.Create(header!, token);
        Assert.Equal(plugins.Split('|'), plan.MountedCandidates.Select(member => member.Name));
        var source = Assert.IsType<InstallerPluginSource>(plan.MountedPrimary);
        Assert.Equal("Oblivion.esm", source.Name);
        Assert.False(File.Exists(source.Identity));

        using var result = await UnifiedAnalyzer.AnalyzeMountedPluginAsync(source.Identity, source.OpenRead,
            cancellationToken: token);
        var bytes = Assert.IsType<byte[]>(result.RawResult.MountedPluginBytes);
        Assert.Equal(digest, Convert.ToHexStringLower(SHA256.HashData(bytes)));
        var records = result.Records;
        Assert.Equal((topics, lines, cells),
            (records.DialogTopics.Count, records.Dialogues.Count, records.Cells.Count));
        var dial = Assert.Single(records.DialogTopics, entry => entry.EditorId == topic);
        var line = Assert.Single(records.Dialogues, entry => entry.FormId == info);
        Assert.Equal((uint?)dial.FormId, line.TopicFormId);
        Assert.Contains(line.Responses,
            response => response.Text?.StartsWith(text, StringComparison.Ordinal) == true);
        Assert.Contains(records.Cells, entry => entry.FormId == cell && entry.EditorId == cellName);

        var mapped = records.Worldspaces.Where(world => world.Cells.Count > 0).ToList();
        var index = WorldRenderCache.BuildExteriorCellIndex(mapped);
        var tamriel = mapped.MaxBy(candidate => candidate.Cells.Count)!;
        var preview = WorldPreviewCommand.Render(records, tamriel, 0, 0, 4, HeightmapColorScheme.Green, true, token);
        Assert.Equal((worlds, squares, "Tamriel", 16), (mapped.Count,
            index.Count(pair => pair.Value.Heightmap is { IsEngineDefault: false }), tamriel.EditorId ?? "",
            preview.CellCount));

        using var files = source.OpenAssets();
        var read = Assert.IsType<GameFileReadResult>(files.TryReadAllBytesBounded(asset, 4 * 1024 * 1024));
        Assert.Equal(assetDigest, Convert.ToHexStringLower(SHA256.HashData(read.Data)));
        Assert.Equal(before, DiscFiles(root));
    }

    /// <summary>
    ///     The Assets pane previews a Shivering Isles model from the disc that carries it through the pane's own
    ///     preparation: its geometry complete and each of the 13 textures it names loaded from the disc's Shivering
    ///     Isles texture archive (its strings, read outside the app by <c>oracle/si_model_textures.py</c>, name 13
    ///     .dds files, all in that archive); the disc folder is left unchanged.
    /// </summary>
    /// <param name="build">The disc's build.</param>
    /// <param name="disc">The disc's folder in the build; empty for a one-disc build.</param>
    /// <returns>A task that completes when the model was previewed.</returns>
    [Theory]
    [InlineData(Goty, "Disc 2")]
    [InlineData(ShiveringIsles, "")]
    public async Task TheAssetsPanePreviewsAShiveringIslesModelFromTheDisc(string build, string disc)
    {
        const string model = @"meshes\dungeons\ruinexteriors\expasswalltower01.nif";
        BucketBTestGuard.SkipUnlessEnabled();
        var header = RealAssetPaths.SampleFile(Path.Combine("Builds", build, disc, "data1.hdr"));
        Assert.SkipWhen(header is null, RealAssetPaths.SkipMessage($"{build} {disc}"));
        var root = Path.GetDirectoryName(header)!;
        var before = DiscFiles(root);
        var token = TestContext.Current.CancellationToken;
        await using (var source = BethesdaBrowseSource.Open(ExploreSourcePlanner.Create(header!, token),
                         cancellationToken: token))
        {
            var node = Assert.Single(Descendants(source.Session.Root),
                candidate => string.Equals(candidate.VirtualPath, model, StringComparison.OrdinalIgnoreCase));

            var prepared = AssetNifPreviewSource.Load(source.Session, node, token);

            var scene = Assert.IsType<BethesdaViewerScene>(prepared.Scene);
            Assert.True(prepared.ExternalGeometry.IsComplete);
            Assert.NotEmpty(scene.MeshParts);
            using var textures = new NifTextureResolver(Assert.IsType<AssetSourcePlan>(scene.TexturePlan));
            var named = scene.MeshParts.Select(part => part.Submesh.DiffuseTexturePath)
                .Where(path => !string.IsNullOrEmpty(path)).Select(path => path!)
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            Assert.Equal((13, 0), (named.Count, named.Count(path => textures.GetTexture(path) is null)));
        }

        Assert.Equal(before, DiscFiles(root));
    }

    /// <summary>
    ///     The Actors tab's service, given the disc's mount as its mesh and texture source, lists the master's people
    ///     and creatures and builds Haskill with every texture he names loaded, his suit's
    ///     <c>textures\clothes\sehaskill\haskil.dds</c> among them: no archive but the disc's Shivering Isles texture
    ///     archive holds it. Measured December 17, 2026 outside the app
    ///     (<c>TestOutput/matrix-plan-20261116/OB-SI-ACTORS/oracle</c>): <c>tes4_actors.py</c> counted 2,482 NPC_ and
    ///     914 CREA records in the master both discs carry (1,978 and 574 in the 2006 DVD's, the service's counts
    ///     there) and found SEHaskill at 0x000133C0, whose one outfit item is SEHaskillSuit
    ///     (Clothes\SEHaskill\Suit.NIF); <c>suit_textures.py</c> read that model's one texture name and found it
    ///     only in DLCShiveringIsles - Textures.bsa, both discs' copy of which is Steam's byte for byte.
    /// </summary>
    /// <param name="build">The disc's build.</param>
    /// <param name="disc">The disc's folder in the build; empty for a one-disc build.</param>
    /// <returns>A task that completes when Haskill was built.</returns>
    [Theory]
    [InlineData(Goty, "Disc 2")]
    [InlineData(ShiveringIsles, "")]
    public async Task TheActorsServiceBuildsHaskillFromTheDisc(string build, string disc)
    {
        const string suit = @"textures\clothes\sehaskill\haskil.dds";
        BucketBTestGuard.SkipUnlessEnabled();
        var header = RealAssetPaths.SampleFile(Path.Combine("Builds", build, disc, "data1.hdr"));
        Assert.SkipWhen(header is null, RealAssetPaths.SkipMessage($"{build} {disc}"));
        var root = Path.GetDirectoryName(header)!;
        var before = DiscFiles(root);
        var token = TestContext.Current.CancellationToken;
        var source = Assert.IsType<InstallerPluginSource>(ExploreSourcePlanner.Create(header!, token).MountedPrimary);
        using (var result = await UnifiedAnalyzer.AnalyzeMountedPluginAsync(source.Identity, source.OpenRead,
                   cancellationToken: token))
        {
            var bytes = Assert.IsType<byte[]>(result.RawResult.MountedPluginBytes);
            var scan = Assert.IsType<EsmRecordScanResult>(result.RawResult.EsmRecords);
            var discovery = AssetSourceDiscovery.FromInstaller(source);
            Assert.True(discovery.HasMeshes, "The installer mount offers no mesh source.");
            using var service = NpcBrowserService.TryCreateFromAnalyzedEsm(new ByteArrayMemoryAccessor(bytes),
                bytes.LongLength, scan, scan.BigEndianRecords > 0, source.Identity, discovery,
                cancellationToken: token, useExternalStrings: false);
            Assert.NotNull(service);
            var haskill = Assert.Single(service.GetNpcList(),
                row => string.Equals(row.EditorId, "SEHaskill", StringComparison.Ordinal));

            var scene = service.BuildViewerScene(haskill.FormId, headOnly: false, noEquip: false, noWeapon: false,
                cancellationToken: token);

            Assert.Equal((2_482, 914, 0x000133C0u), (service.NpcCount, service.CreatureCount, haskill.FormId));
            Assert.NotNull(scene);
            Assert.Equal(BethesdaGame.Oblivion, scene.Game);
            using var textures = new NifTextureResolver(Assert.IsType<AssetSourcePlan>(discovery.TexturePlan));
            var named = scene.MeshParts.Select(part => part.Submesh.DiffuseTexturePath)
                .Where(path => !string.IsNullOrEmpty(path)).Select(path => path!)
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var missing = named.Where(path =>
                !scene.GeneratedTextures.ContainsKey(NifTexturePathUtility.Normalize(path)) &&
                textures.GetTexture(path) is null).ToList();
            Assert.Contains(named, path => string.Equals(NifTexturePathUtility.Normalize(path),
                NifTexturePathUtility.Normalize(suit), StringComparison.OrdinalIgnoreCase));
            Assert.True(missing.Count == 0, "Haskill: not loaded: " + string.Join("; ", missing.Take(10)));
        }

        Assert.Equal(before, DiscFiles(root));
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

    private static string[] DiscFiles(string root) => Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
        .Select(path => new FileInfo(path))
        .Select(file => $"{file.FullName}|{file.Length}|{file.LastWriteTimeUtc.Ticks}")
        .Order(StringComparer.Ordinal).ToArray();
}
