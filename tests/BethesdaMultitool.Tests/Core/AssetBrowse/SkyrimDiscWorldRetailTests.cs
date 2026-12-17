using BethesdaMultitool.CLI.Commands.Analysis;
using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.WorldData;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>) check that the 2011 Skyrim disc's installed tree (the build's <c>Game</c>
///     folder, its files decrypted) gives the Maps view its land and the Actors view Lydia from the disc's own files:
///     Tamriel's squares with heights and its 2D preview, and Lydia built from the disc's master and archives.
/// </summary>
/// <remarks>
///     Measured December 17, 2026 outside the app (<c>TestOutput/matrix-plan-20261116/SK-DISC-WORLD/oracle</c>):
///     <c>tes5_land.py</c>, a TES5 reader of its own, finds Tamriel (0x0000003C) with 11,187 cells, 11,186 of them
///     exterior squares, every one with a LAND holding heights, the four around the origin among them;
///     <c>lydia_files.py</c> finds Lydia's FaceGen head and face tint and the steel cuirass, boots, gauntlets and
///     shield she wears in the disc's Meshes and Textures archives. The disc's Skyrim.esm equals the Steam master
///     byte for byte (SK-DISC-SOURCE's <c>tes5_census.py</c>), whose Lydia SkyrimActorSourceRetailTests pins.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class SkyrimDiscWorldRetailTests
{
    private const string Disc = @"Builds\The Elder Scrolls V - Skyrim (2011-10-6, Steam Disc - Final)\Game\Data";

    private const uint Lydia = 0x000A2C8E;

    /// <summary>
    ///     Tamriel's 11,186 squares carry their LAND heights in the Maps view's cell index, and its preview around the
    ///     origin draws 16 cells.
    /// </summary>
    /// <returns>A task that completes when the world was read.</returns>
    [Fact]
    public async Task TamrielsLandComesFromTheDisc()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var data = RealAssetPaths.SampleDirectory(Disc);
        Assert.SkipWhen(data is null, RealAssetPaths.SkipMessage("the 2011 Skyrim disc's Data folder"));
        var token = TestContext.Current.CancellationToken;

        var result = await RealAssetEsmCache.LoadAsync(Path.Combine(data!, "Skyrim.esm"), token);
        var records = result.Records;
        var tamriel = Assert.Single(records.Worldspaces, world => world.EditorId == "Tamriel");
        var index = WorldRenderCache.BuildExteriorCellIndex([tamriel]);
        var preview = WorldPreviewCommand.Render(records, tamriel, 0, 0, 4, HeightmapColorScheme.Green, true, token);

        Assert.Equal((0x0000003Cu, 11_186, 16), (tamriel.FormId,
            index.Count(pair => pair.Value.Heightmap is { IsEngineDefault: false }), preview.CellCount));
    }

    /// <summary>
    ///     Lydia is built from the disc's master with her FaceGen head and steel outfit, every texture source inside
    ///     the disc's Data folder and every diffuse texture she names loaded.
    /// </summary>
    /// <returns>A task that completes when Lydia was built.</returns>
    [Fact]
    public async Task LydiaIsBuiltFromTheDiscsFiles()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var data = RealAssetPaths.SampleDirectory(Disc);
        Assert.SkipWhen(data is null, RealAssetPaths.SkipMessage("the 2011 Skyrim disc's Data folder"));
        var token = TestContext.Current.CancellationToken;
        var master = Path.Combine(data!, "Skyrim.esm");
        var archives = BsaDiscovery.Discover(master);
        Assert.True(archives.HasMeshes);

        var loaded = await RealAssetEsmCache.LoadAsync(master, token);
        Assert.NotNull(loaded.Accessor);
        var scan = Assert.IsType<EsmRecordScanResult>(loaded.RawResult.EsmRecords);
        var resolver = NpcAppearanceResolver.Build(new MmfMemoryAccessor(loaded.Accessor),
            loaded.RawResult.FileSize, scan.MainRecords, scan.BigEndianRecords > 0, scan.Game,
            cancellationToken: token);
        resolver.DescribeSingleSource(master);
        using var service = NpcBrowserService.TryCreateFromResolver(resolver, master, archives,
            cancellationToken: token, selectedSources: NpcOriginalSkyrimSources.FromParsedSource(loaded, token));
        Assert.NotNull(service);
        var viewer = service.BuildViewerScene(Lydia, headOnly: false, noEquip: false, noWeapon: true,
            cancellationToken: token);

        Assert.NotNull(viewer);
        string[] parts =
        [
            @"facegeom\Skyrim.esm\000A2C8E.nif", @"F\CuirassLight_1.nif", @"F\Boots_1.nif", @"F\Gauntlets_1.nif",
            @"Steel\Shield.nif"
        ];
        Assert.All(parts, part => Assert.Contains(viewer.MeshParts, mesh =>
            mesh.Submesh.SourceNifPath?.EndsWith(part, StringComparison.OrdinalIgnoreCase) == true));
        var folder = Path.GetFullPath(data!) + Path.DirectorySeparatorChar;
        Assert.True(viewer.TexturePlan is not null || viewer.TextureSourcePaths.Count > 0);
        Assert.All(viewer.TextureSourcePaths, path =>
            Assert.StartsWith(folder, Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase));
        using var textures = viewer.TexturePlan is { } texturePlan
            ? new NifGpuTextureResolver(texturePlan, viewer.GeneratedTextures)
            : new NifGpuTextureResolver(viewer.TextureSourcePaths, viewer.GeneratedTextures);
        var named = viewer.MeshParts.Select(part => part.Submesh.DiffuseTexturePath)
            .Where(path => !string.IsNullOrEmpty(path)).Select(path => path!)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        Assert.NotEmpty(named);
        Assert.DoesNotContain(named, path => textures.GetTexture(path) is null);
    }
}
