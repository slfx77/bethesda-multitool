using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Scene;
using BethesdaMultitool.Core.Modeling.Scene.OblivionPsp;
using BethesdaMultitool.Core.Worlds.OblivionPsp;
using BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Core.Worlds.OblivionPsp;
using SharpGLTF.Schema2;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models.Export;
using Slfx77.Multitool.Core.Models.Inspection;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Travels.OblivionPspFixtures;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.OblivionPsp;

/// <summary>
///     The Oblivion PSP zone scene reader, <c>bmt.oblivionpsp.world</c> (psp-zone-export), over synthetic packs: the probe
///     (the catalog's zone rule), the refusal of an entry read outside its pack, <c>scene info</c> and <c>scene convert</c>
///     through every input form, the GLB's additive lowering, the game option and the chunk census.
/// </summary>
public sealed class OblivionPspZoneSceneModelReaderTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("bmt-psp-zone-scene-").FullName;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <inheritdoc />
    public void Dispose()
    {
        try
        {
            Directory.Delete(_directory, true);
        }
        catch (IOException)
        {
            // Temp cleanup only.
        }
    }

    /// <summary>
    ///     A head whose first chunk is a class registry declaring CZone is claimed, Tentative (a zone never fits the
    ///     prefix). Near misses: a registry declaring only CDoor (rival N2, "any registry"), the same registry cut one byte
    ///     short of its body, a registry chunk one byte over the shared bound (65,524 + 1, which no 64 KiB prefix holds),
    ///     and an entity chunk first (rival N1 needs 0x071C first): all NotAModel.
    /// </summary>
    [Fact]
    public void Probe_ClaimsAZoneHead()
    {
        var reader = new OblivionPspZoneSceneModelReader();
        var zone = Concat(Registry(("CZone", 1), ("CPlayerSpawner", 1)), Chunk(0x0704, new byte[16], EntryLibrary));
        var registryLength = Registry(("CZone", 1), ("CPlayerSpawner", 1)).Length;

        var claimed = reader.Probe(Candidate(zone));

        Assert.Equal(ModelProbeKind.Supported, claimed.Kind);
        Assert.Equal(ModelProbeConfidence.Tentative, claimed.Confidence);
        Assert.Equal(registryLength, claimed.Evidence!.ByteLength);
        Assert.Equal(ModelProbeKind.NotAModel, reader.Probe(Candidate(Registry(("CDoor", 1)))).Kind);
        Assert.Equal(ModelProbeKind.NotAModel, reader.Probe(Candidate(zone[..(registryLength - 1)])).Kind);
        var oversized = Chunk(0x071C, new byte[OblivionPspWorldCatalogBuilder.MaximumRegistryBytes + 1], EntryLibrary);
        Assert.Equal(ModelProbeKind.NotAModel,
            reader.Probe(Candidate(oversized[..ModelSourceCandidate.MaximumProbeBytes])).Kind);
        Assert.Equal(ModelProbeKind.NotAModel,
            reader.Probe(Candidate(Concat(Chunk(0x0704, new byte[16], EntryLibrary), zone))).Kind);
        Assert.Equal(ModelSourceCandidate.MaximumProbeBytes - 12, OblivionPspWorldCatalogBuilder.MaximumRegistryBytes);
    }

    /// <summary>
    ///     The same zone bytes read outside their pack (a loose extracted entry) are refused, naming the three input forms:
    ///     a zone binds its textures through its whole pack. Near miss: reading the entry alone would succeed and bind fewer
    ///     textures (Alpha's moss would lose its "only Beta, Delta" diagnostic).
    /// </summary>
    [Fact]
    public async Task Read_RefusesAnEntryOutsideItsPack()
    {
        using var install = OblivionPspDiscTestData.CreateInstall();
        await using var zones = OblivionPspZoneSource.Open(install.Root, OblivionPspPersistentStreamTable.Retail);
        await using (var alpha = await zones.OpenReadAsync(new AssetReference(zones.Id, "Alpha"), Token))
        await using (var file = File.Create(Path.Combine(_directory, "Alpha")))
        {
            await alpha.CopyToAsync(file, Token);
        }

        await using var folder = new FolderAssetSource(_directory);
        AssetEntry? entry = null;
        await foreach (var candidate in folder.EnumerateAsync(cancellationToken: Token))
        {
            entry = candidate;
        }

        Assert.NotNull(entry);
        var item = new ModelSourceItem(folder, entry);
        await using var input = await item.OpenReadAsync(Token);
        await using var cache = BethesdaSceneRegistration.CreateCache();
        var context = new ModelReadContext(item, input, cache);

        var refused = Assert.Throws<NotSupportedException>(() =>
            new OblivionPspZoneSceneModelReader().Read(item, context, Token));
        Assert.Contains("binds its textures through its whole pack", refused.Message, StringComparison.Ordinal);
        Assert.Contains("GR.ARC", refused.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     <c>scene info</c> reads a zone from the GR.ARC file, the ISO and the build folder with --entry (review R-4), as
    ///     format <c>bmt.oblivionpsp.world</c>, dimension 3D; the build folder without --entry needs one, and a folder
    ///     without a pack stays refused. <c>scene convert --all</c> converts the tree's and the ISO's zones (Gamma, which
    ///     offers no view, is refused on its own); a Brotherhood of Steel-shaped ISO with --all keeps the disc refusal, and
    ///     a plain directory with --entry keeps SelectionNeedsContainer.
    /// </summary>
    [Fact]
    public async Task SceneInfoAndConvert_ThroughEveryForm()
    {
        using var install = OblivionPspDiscTestData.CreateInstall();
        using var disc = OblivionPspDiscTestData.CreateDisc(install.Root);
        Assert.False(new OblivionPspZoneSceneModelReader().SupportsInspectionWithoutPixelDecoding);
        var pack = Path.Combine(install.Root, "PSP_GAME", "USRDIR", "GR.ARC");
        foreach (var (input, entry) in new[] { (pack, "Alpha"), (disc.Image, "alpha"), (install.Root, "Alpha") })
        {
            var info = await BethesdaSceneWorkflow.InfoAsync(input, entry, null, null, AmpleMemory(), Token);
            Assert.True(info.Status == ModelInfoStatus.Completed,
                $"Expected Completed for {input} --entry {entry}; got {info.Status}: {info.Reason}");
            Assert.Equal(OblivionPspWorldModelBuilder.FormatId, info.Document!.Format);
            Assert.Equal(SceneDimension.ThreeD, BethesdaSceneWorkflow.DescribeDimension(info));
        }

        var none = await Assert.ThrowsAsync<SceneUsageException>(() =>
            BethesdaSceneWorkflow.InfoAsync(install.Root, null, null, null, AmpleMemory(), Token));
        Assert.Equal(BethesdaSceneWorkflow.ContainerNeedsEntry, none.Message);
        await Assert.ThrowsAsync<FileNotFoundException>(() =>
            BethesdaSceneWorkflow.InfoAsync(_directory, "Alpha", null, null, AmpleMemory(), Token));

        foreach (var input in new[] { install.Root, disc.Image })
        {
            var output = Path.Combine(_directory, "all-" + Path.GetFileName(input));
            var result = await BethesdaSceneWorkflow.ConvertAsync(input, null, true, output,
                new ModelConvertOptions("glb"), null, memory: AmpleMemory(), cancellationToken: Token);
            Assert.Equal(4, result.Items.Count);
            Assert.Equal(3, result.Items.Count(static item => item.Outcome == ModelItemOutcome.Converted));
            Assert.Equal(3, Directory.EnumerateFiles(output, "*.glb", SearchOption.AllDirectories).Count());
        }

        using var bos = OblivionPspDiscTestData.Disc.Write("bos.iso",
            BosLevelSceneDiscFixture.Build(BosLevelSceneFixture.Files()));
        var all = await Assert.ThrowsAsync<SceneUsageException>(() => BethesdaSceneWorkflow.ConvertAsync(bos.Image,
            null, true, Path.Combine(_directory, "bos"), new ModelConvertOptions("glb"), null, memory: AmpleMemory(),
            cancellationToken: Token));
        Assert.Equal(BethesdaSceneWorkflow.DiscImageNeedsEntry, all.Message);
        var plain = await Assert.ThrowsAsync<SceneUsageException>(() => BethesdaSceneWorkflow.ConvertAsync(
            disc.Directory, "Alpha", false, Path.Combine(_directory, "plain"), new ModelConvertOptions("glb"), null,
            memory: AmpleMemory(), cancellationToken: Token));
        Assert.Equal(BethesdaSceneWorkflow.SelectionNeedsContainer, plain.Message);
    }

    /// <summary>
    ///     <c>scene convert</c> of the zone Props writes a GLB whose torch and dome glows (table entry 2, unlit, untextured,
    ///     one uniform color) the GLB writer lowers by Shared's Additive rule to transmission and emission
    ///     (KHR_materials_transmission; psp-zone-export ei-8, read from ModelGltfBlendPreparation). Near miss: drawn Blend as
    ///     before the switch, no material would carry transmission. The dome's root node is written (a positive check
    ///     only: its sky presentation is written whatever the blend, review R-17).
    /// </summary>
    [Fact]
    public async Task Convert_WritesAGlbWithTheAdditiveLowering()
    {
        using var install = OblivionPspPlacedObjectsTestData.CreateInstall();
        var output = Path.Combine(_directory, "props");

        var result = await BethesdaSceneWorkflow.ConvertAsync(install.Root, "Props", false, output,
            new ModelConvertOptions("glb"), null, memory: AmpleMemory(), cancellationToken: Token);

        Assert.Equal(ModelItemOutcome.Converted, Assert.Single(result.Items).Outcome);
        var glb = Assert.Single(Directory.EnumerateFiles(output, "*.glb", SearchOption.AllDirectories));
        var model = ModelRoot.ParseGLB(await File.ReadAllBytesAsync(glb, Token));
        Assert.Contains("KHR_materials_transmission", model.ExtensionsUsed);
        Assert.Contains(model.LogicalNodes, static node => node.Name == "CSkyDome 9");
    }

    /// <summary>
    ///     The game option: absent, auto and oblivionpsp (any case) read; shadowkey is refused naming Oblivion PSP. Near
    ///     miss: the Shadowkey rule would refuse oblivionpsp.
    /// </summary>
    [Fact]
    public void GameOption_KeepsOblivionPspOnly()
    {
        OblivionPspZoneSceneFormat.RequireOblivionPsp(new Dictionary<string, string>());
        OblivionPspZoneSceneFormat.RequireOblivionPsp(Game("auto"));
        OblivionPspZoneSceneFormat.RequireOblivionPsp(Game("oblivionpsp"));
        OblivionPspZoneSceneFormat.RequireOblivionPsp(Game("OblivionPsp"));
        var refused = Assert.Throws<ArgumentException>(() =>
            OblivionPspZoneSceneFormat.RequireOblivionPsp(Game("shadowkey")));
        Assert.Contains("other than Oblivion PSP", refused.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The census walks Alpha's eleven chunks (the registry, its own dictionary, the world, eight entities), one row
    ///     each: the registry, the dictionary and the world Typed, the entities (none a drawn placement) not. A trailing
    ///     partial chunk header fails the walk, and so does a chunk that runs past the entry.
    /// </summary>
    [Fact]
    public async Task Coverage_ClassifiesEveryChunk()
    {
        using var install = OblivionPspDiscTestData.CreateInstall();
        await using var zones = OblivionPspZoneSource.Open(install.Root, OblivionPspPersistentStreamTable.Retail);
        await using var input = await zones.OpenReadAsync(new AssetReference(zones.Id, "Alpha"), Token);
        using var copy = new MemoryStream();
        await input.CopyToAsync(copy, Token);
        var bytes = copy.ToArray();
        var read = zones.BuildModel("Alpha", Token);

        var coverage = OblivionPspZoneSceneCoverage.Build(new AssetReference(zones.Id, "Alpha"), bytes, read, Token);

        Assert.Equal(11, coverage.TotalCount);
        Assert.Equal(3, coverage.TypedCount);
        Assert.Equal(8, coverage.NativeOnlyCount + coverage.DroppedCount);
        Assert.Equal(ModelSourceCoverageKind.Typed, coverage.GetClassification("chunk:0@0x0").Kind);
        Assert.Throws<InvalidDataException>(() =>
            OblivionPspZoneSceneCoverage.Walk([.. bytes, 1, 2, 3, 4, 5], Token));
        var cut = bytes[..^1];
        Assert.Throws<InvalidDataException>(() => OblivionPspZoneSceneCoverage.Walk(cut, Token));
        Assert.Equal(11, OblivionPspZoneSceneCoverage.Walk(bytes, Token).Count);
    }

    /// <summary>
    ///     Dusk's census (the materials fixture: the registry, the world, the <c>CZone</c>, a point world light and an
    ///     atomics-only ambient light): both lights, which the document bakes into its vertex colors, are Typed with that
    ///     reason, and the <c>CZone</c> is Dropped. Near miss (the package before review F-4): every light entity Dropped,
    ///     two Typed rows.
    /// </summary>
    [Fact]
    public async Task Coverage_TypesTheBakedLights()
    {
        using var install = OblivionPspWorldMaterialsTestData.CreateInstall();
        await using var zones = OblivionPspZoneSource.Open(install.Root, OblivionPspPersistentStreamTable.Retail);
        await using var input = await zones.OpenReadAsync(new AssetReference(zones.Id, "Dusk"), Token);
        using var copy = new MemoryStream();
        await input.CopyToAsync(copy, Token);
        var read = zones.BuildModel("Dusk", Token);

        var coverage = OblivionPspZoneSceneCoverage.Build(new AssetReference(zones.Id, "Dusk"), copy.ToArray(), read,
            Token);

        Assert.Equal(2, read.Geometry.Lights.Lights.Count);
        Assert.Equal(5, coverage.TotalCount);
        Assert.Equal(4, coverage.TypedCount);
        Assert.Equal(1, coverage.DroppedCount);
        var lights = coverage.Classifications
            .Where(static row => row.Reason?.Contains("baked into the vertex colors", StringComparison.Ordinal) == true)
            .ToArray();
        Assert.Equal(2, lights.Length);
        Assert.All(lights, static row => Assert.Equal(ModelSourceCoverageKind.Typed, row.Kind));
    }

    private static ModelSourceCandidate Candidate(byte[] bytes)
    {
        return new ModelSourceCandidate(new AssetEntry(new AssetReference("test", "zone"), bytes.Length * 64L), bytes);
    }

    private static Dictionary<string, string> Game(string value)
    {
        return new Dictionary<string, string>(StringComparer.Ordinal) { [BethesdaModelRegistration.GameOption] = value };
    }

    private static ModelMemoryGate AmpleMemory()
    {
        return new ModelMemoryGate(() => new ModelMemorySample(64L * 1024 * 1024 * 1024));
    }
}
