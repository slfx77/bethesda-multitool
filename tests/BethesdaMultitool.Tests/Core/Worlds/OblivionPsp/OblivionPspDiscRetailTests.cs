using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.FileFormat;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Worlds;
using BethesdaMultitool.Core.Worlds.OblivionPsp;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Browsing;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.OblivionPsp;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) that each of the six retail Oblivion PSP UMD images, as the corpus stores it
///     (the DVD-shaped CHD under <c>../Media/&lt;build&gt;</c>, read natively; a raw <c>.iso</c> beside it is preferred
///     when one is staged), is that build's install everywhere its extracted tree under <c>Sample/Builds</c> is: the disc
///     probe and Explore's rule name the game, the image gives the tree's records field for field, and the world adapter
///     opens the tree's catalog from the image, and Rhalta_2's map, scene and model.
/// </summary>
/// <remarks>
///     <para>
///         The oracle is the extracted tree, which is independent of the image reader: the corpus manifest records that
///         each build directory holds exactly the image's files (file count and total bytes equal on all six), and the
///         tree's figures are pinned against external measurements by <c>OblivionPspRecordSourceTests</c> (64, 126 and
///         87 pack entries; 1,059, 1,167 and 1,894 strings) and <c>OblivionPspWorldRetailTests</c> (the world census).
///         Pack entries: 64, 126, 137, 138, 138 and 87.
///     </para>
///     <para>
///         Cost: each catalog reads every zone entry once, and each records load scans the whole pack and the boot file
///         for names, from the tree and again out of the CHD, so a build's image tests decompress its whole pack out of
///         the CHD (up to 216,336,504 bytes, 2006-11-21) on top of reading the tree's file.
///     </para>
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class OblivionPspDiscRetailTests
{
    [Theory]
    [InlineData("2006-6-9", "iND-TESTO090606")]
    [InlineData("2006-11-21", "iND-TESTO211106")]
    [InlineData("2007-1-11", "jan 11th 07Oblivion 2")]
    [InlineData("2007-1-31", "iND-TESTO310107")]
    [InlineData("2007-2-1", "iND-TESTO010207")]
    [InlineData("2007-4-27", "iND-TESTO270407")]
    public async Task ActorModelLinksOpenTheirPackResource(string date, string image)
    {
        var (_, disc) = Resolve(date, image);
        var token = TestContext.Current.CancellationToken;
        using var analysis = await ClassicGameAnalyzer.LoadAsync(disc, token);
        await using var browser = new BrowserSession();
        var session = Assert.IsType<AssetBrowseSession>(AssetBrowseSession.TryOpenGameArchive(disc, true, token));
        await browser.ReplaceAsync(new BethesdaBrowseSource(session), token);
        var snapshot = Assert.IsType<BrowserSnapshot>(browser.Current);
        var selection = new AssetTreeSelection(snapshot, deferPreparation: true);
        var records = analysis.Records.GenericRecords;
        var recordsById = records.ToDictionary(record => record.FormId);
        var templates = records.Where(record => record.RecordType == OblivionPspRecordSource.TemplateRecordType)
            .ToDictionary(record => record.EditorId!, StringComparer.Ordinal);
        var templateModels = templates.Values.Select(record => (record, Link: RecordAssetPath.FromField("Model",
            record.Fields["Model"] as string, analysis.Records.Game))).Where(pair => pair.Link is not null).ToList();
        Assert.NotEmpty(templateModels);
        foreach (var (record, link) in templateModels)
        {
            var address = Assert.Single(link!.Candidates);
            var field = Assert.Single(EsmBrowserTreeBuilder.BuildProperties(record, analysis.Records), row => row.Name == "Model");
            Assert.Equal(address, field.Value);
            var model = Assert.IsType<AssetNode>(selection.ResolveRecordAsset(snapshot, address, link.IsModelAddress));
            Assert.Equal(address, model.ModelAddress);
            Assert.Equal(AssetNodeKind.Model, model.Kind);
            if (date == "2007-1-31" && record.EditorId == "Template_CEnemyBehaviourLoot_PrisonGuard")
            {
                Assert.True(OblivionPspModelPreview.Load(session, model, token).MeshParts.Count > 0);
            }
        }

        if (date == "2007-1-31")
        {
            var guard = Assert.Single(templates.Values, record => record.FormId == 0x6F694528);
            var razoga = Assert.Single(records, record => record.FormId == 0x6E563F4C);
            var fields = EsmBrowserTreeBuilder.BuildProperties(razoga, analysis.Records);
            var field = Assert.Single(fields, row => row.Name == "Template Model");
            var placed = Assert.IsType<RecordAssetPath>(RecordAssetPath.FromField(field.Name, field.Value, analysis.Records.Game));
            var address = Assert.Single(placed.Candidates);
            Assert.Equal(guard.Fields["Model"], address);
            Assert.NotNull(selection.ResolveRecordAsset(snapshot, address, placed.IsModelAddress));
            Assert.Equal(guard.FormId, Assert.Single(fields, row => row.Name == "Template").LinkedFormId);
            var zone = Assert.Single(records, record => record.RecordType == OblivionPspRecordSource.PackEntryRecordType &&
                record.EditorId == "Hub_1");
            Assert.Equal(zone.FormId, Assert.Single(fields, row => row.Name == "Zone").LinkedFormId);

            var placement = Assert.IsType<OblivionPspMapPlacement>(
                Assert.IsType<OblivionPspRecordLinks>(OblivionPspRecordLinks.Of(razoga)).MapPlacement);
            Assert.Equal("oblivion-psp/zone/hub_1", placement.EntryId);
            Assert.Equal(OblivionPspWorldLegend.Element(31), placement.ElementId);
            await using var maps = ClassicWorldAdapters.TryOpen(GameProfiles.For(BethesdaGame.OblivionPsp), disc, 0);
            Assert.NotNull(maps);
            var catalog = await maps.LoadCatalogAsync(token);
            Assert.True(catalog.TryGetEntry(placement.EntryId, out var entry));
            var map = await maps.LoadMapAsync(entry, token);
            Assert.NotNull(map);
            Assert.True(map.ResolveElements()!.TryGetTarget(placement.ElementId, out var marker));
            Assert.NotNull(marker);
            Assert.NotNull(map.Describe?.Invoke(marker));
        }

        foreach (var actor in records.Where(record => record.RecordType == OblivionPspRecordSource.ActorRecordType))
        {
            var fields = EsmBrowserTreeBuilder.BuildProperties(actor, analysis.Records);
            var zone = Assert.Single(fields, row => row.Name == "Zone");
            var zoneId = Assert.IsType<uint>(zone.LinkedFormId);
            Assert.Equal(OblivionPspRecordSource.PackEntryRecordType, recordsById[zoneId].RecordType);
            Assert.Equal(actor.Fields["Zone"], zone.Value);
            var template = fields.SingleOrDefault(row => row.Name == "Template");
            if (OblivionPspRecordLinks.Of(actor) is { TemplateRecordId: { } templateId })
            {
                var target = recordsById[Assert.IsType<uint>(template?.LinkedFormId)];
                Assert.Equal(templateId, target.FormId);
                Assert.Contains(target.RecordType, new[] { OblivionPspRecordSource.TemplateRecordType, OblivionPspRecordSource.PackEntryRecordType });
            }
            else
            {
                Assert.Null(template?.LinkedFormId);
            }
        }

        foreach (var template in templates.Values)
        {
            var member = Assert.Single(EsmBrowserTreeBuilder.BuildProperties(template, analysis.Records), row => row.Name == "Member");
            var packEntry = recordsById[Assert.IsType<uint>(member.LinkedFormId)];
            Assert.Equal(OblivionPspRecordSource.PackEntryRecordType, packEntry.RecordType);
            Assert.Equal(packEntry.EditorId, member.Value);
            var templateLink = Assert.Single(EsmBrowserTreeBuilder.BuildProperties(packEntry, analysis.Records), row => row.Name == "Template");
            Assert.Equal(template.FormId, templateLink.LinkedFormId);
        }
        VerifySpawnerMarkers(disc, recordsById, token);
        Assert.False(selection.IsPrepared);
    }

    private static void VerifySpawnerMarkers(string disc,
        IReadOnlyDictionary<uint, GenericEsmRecord> records,
        CancellationToken token)
    {
        using var install = OblivionPspWorldInstall.Open(disc);
        var spawners = records.Values
            .Where(record => record.RecordType == OblivionPspRecordSource.ActorRecordType)
            .Select(record =>
                (Record: record, Links: Assert.IsType<OblivionPspRecordLinks>(OblivionPspRecordLinks.Of(record))));
        var entries = install.Archive.Entries.ToDictionary(entry => entry.Name, StringComparer.Ordinal);
        foreach (var group in spawners.GroupBy(actor => actor.Links.ZoneRecordId!.Value))
        {
            token.ThrowIfCancellationRequested();
            var name = records[group.Key].FullName!;
            var content = OblivionPspEntryContent.TryRead(install.Read(entries[name]), out var error);
            Assert.True(content is not null, error);
            var byFormId = group.ToDictionary(actor => actor.Record.FormId);
            var entities = content.Entities.Where(entity => entity.ClassName is "CLootableSpawner" or "CGenericSpawner")
                .ToDictionary(entity => ClassicFormIdScheme.Compose(OblivionPspRecordSource.ActorDomain,
                    ClassicNameHash.Of($"{name}/{entity.Guid:D}", 24)));
            foreach (var (id, actor) in byFormId)
            {
                var entity = entities[id];
                if (entity.Matrix is not { Position: var position } ||
                    !float.IsFinite(position.X) || !float.IsFinite(position.Z))
                {
                    Assert.Null(actor.Links.MapPlacement);
                    continue;
                }

                var placement = Assert.IsType<OblivionPspMapPlacement>(actor.Links.MapPlacement);
                Assert.Equal(OblivionPspWorldIds.Zone(name), placement.EntryId);
                Assert.Equal(OblivionPspWorldLegend.Element(entity.Ordinal), placement.ElementId);
            }
        }
    }

    /// <summary>
    ///     ⚑ The image is detected as the install (the disc probe, Explore's rule with no refusal, and an Explore session
    ///     carrying the game) and gives the tree's records field for field: as many entry records as the pack has entries,
    ///     then the string records.
    /// </summary>
    /// <param name="date">The build's date.</param>
    /// <param name="image">The image's file name under <c>../Media/&lt;build&gt;</c>, without its extension.</param>
    /// <param name="entries">The pack's entry count.</param>
    [Theory]
    [InlineData("2006-6-9", "iND-TESTO090606", 64)]
    [InlineData("2006-11-21", "iND-TESTO211106", 126)]
    [InlineData("2007-1-11", "jan 11th 07Oblivion 2", 137)]
    [InlineData("2007-1-31", "iND-TESTO310107", 138)]
    [InlineData("2007-2-1", "iND-TESTO010207", 138)]
    [InlineData("2007-4-27", "iND-TESTO270407", 87)]
    public async Task Image_IsTheInstall_AndGivesTheTreesRecords(string date, string image, int entries)
    {
        var (tree, disc) = Resolve(date, image);
        var token = TestContext.Current.CancellationToken;
        Assert.Equal(BethesdaGame.OblivionPsp, ClassicSourceProbe.TryDetectDiscImage(disc)?.Game);
        var (profile, refusal) = AssetBrowseSession.DetectInstallFile(Path.GetFullPath(disc));
        Assert.Equal(BethesdaGame.OblivionPsp, profile?.Game);
        Assert.Null(refusal);
        using (var session = AssetBrowseSession.TryOpenGameArchive(disc))
        {
            Assert.NotNull(session);
            Assert.Equal(BethesdaGame.OblivionPsp, session.Profile?.Game);
        }

        var fromTree = (await ClassicGameAnalyzer.LoadAsync(tree, token)).Records.GenericRecords;
        var fromImage = (await ClassicGameAnalyzer.LoadAsync(disc, token)).Records.GenericRecords;

        Assert.Equal(entries,
            fromTree.Count(static record => record.RecordType == OblivionPspRecordSource.PackEntryRecordType));
        Assert.Equal(fromTree.Count, fromImage.Count);
        for (var index = 0; index < fromTree.Count; index++)
        {
            Assert.Equal((fromTree[index].FormId, fromTree[index].RecordType, fromTree[index].EditorId,
                    fromTree[index].FullName),
                (fromImage[index].FormId, fromImage[index].RecordType, fromImage[index].EditorId,
                    fromImage[index].FullName));
            Assert.Equal(fromTree[index].Fields.OrderBy(static pair => pair.Key, StringComparer.Ordinal),
                fromImage[index].Fields.OrderBy(static pair => pair.Key, StringComparer.Ordinal));
            if (OblivionPspRecordLinks.Of(fromTree[index]) is { } treeLinks)
            {
                var imageLinks = Assert.IsType<OblivionPspRecordLinks>(OblivionPspRecordLinks.Of(fromImage[index]));
                Assert.Equal(treeLinks.MapPlacement, imageLinks.MapPlacement);
            }
        }
    }

    /// <summary>
    ///     ⚑ The world adapter opens the tree's catalog from the image, field for field but the root group, which is the
    ///     image's file name; and Explore &gt; Maps' registry opens the same source over the image.
    /// </summary>
    /// <param name="date">The build's date.</param>
    /// <param name="image">The image's file name under <c>../Media/&lt;build&gt;</c>, without its extension.</param>
    [Theory]
    [InlineData("2006-6-9", "iND-TESTO090606")]
    [InlineData("2006-11-21", "iND-TESTO211106")]
    [InlineData("2007-1-11", "jan 11th 07Oblivion 2")]
    [InlineData("2007-1-31", "iND-TESTO310107")]
    [InlineData("2007-2-1", "iND-TESTO010207")]
    [InlineData("2007-4-27", "iND-TESTO270407")]
    public async Task Image_OpensTheTreesCatalog(string date, string image)
    {
        var (tree, disc) = Resolve(date, image);
        var token = TestContext.Current.CancellationToken;
        await using var fromTree = OblivionPspWorldSource.Open(tree);
        await using var fromImage = ClassicWorldAdapters.TryOpen(GameProfiles.For(BethesdaGame.OblivionPsp), disc, 0);
        Assert.NotNull(fromImage);

        var treeCatalog = await fromTree.LoadCatalogAsync(token);
        var imageCatalog = await fromImage.LoadCatalogAsync(token);

        Assert.NotEmpty(imageCatalog.Entries);
        OblivionPspDiscTestData.AssertSameCatalog(treeCatalog, imageCatalog, Path.GetFileName(disc));
    }

    /// <summary>
    ///     Rhalta_2 (2007-1-31) from the image is Rhalta_2 from the tree: its map pixel for pixel (1,668 x 2,048) and
    ///     marker for marker (267), its start, and its model (the world's 878 primitives over 64 images, then 164 placed
    ///     atomics adding 18 images) vertex for vertex and byte for byte, the model naming the pack inside the image.
    /// </summary>
    [Fact]
    public async Task Rhalta2_FromTheImage_IsRhalta2FromTheTree()
    {
        var (tree, disc) = Resolve("2007-1-31", "iND-TESTO310107");
        var token = TestContext.Current.CancellationToken;
        await using var fromTree = OblivionPspWorldSource.Open(tree);
        await using var fromImage = OblivionPspWorldSource.Open(disc);
        var treeCatalog = await fromTree.LoadCatalogAsync(token);
        var imageCatalog = await fromImage.LoadCatalogAsync(token);
        Assert.True(treeCatalog.TryGetEntry("oblivion-psp/zone/rhalta_2", out var treeEntry));
        Assert.True(imageCatalog.TryGetEntry("oblivion-psp/zone/rhalta_2", out var imageEntry));

        var treeMap = await fromTree.LoadMapAsync(treeEntry, token);
        var imageMap = await fromImage.LoadMapAsync(imageEntry, token);
        Assert.NotNull(treeMap);
        Assert.NotNull(imageMap);
        Assert.Equal((1_668, 2_048), (imageMap.Picture.Image.Width, imageMap.Picture.Image.Height));
        Assert.Equal(267, imageMap.Document.Layers.Sum(static layer => layer.Markers.Count));
        OblivionPspDiscTestData.AssertSameMap(treeMap, imageMap);

        var treeScene = await fromTree.LoadSceneAsync(treeEntry, token);
        var imageScene = await fromImage.LoadSceneAsync(imageEntry, token);
        Assert.NotNull(treeScene);
        Assert.NotNull(imageScene);
        Assert.Equal(treeScene.Start, imageScene.Start);

        var imageGeometry = await fromImage.LoadGeometryAsync(imageEntry, token);
        var treeModel = await fromTree.LoadModelAsync(treeEntry.Id, token);
        var imageModel = await fromImage.LoadModelAsync(imageEntry.Id, token);
        Assert.NotNull(imageGeometry);
        Assert.NotNull(treeModel);
        Assert.NotNull(imageModel);
        var world = OblivionPspWorldModelParts.WorldMesh(imageModel);
        Assert.NotNull(world);
        Assert.Equal(878, world.Primitives.Count);
        Assert.Equal(64, OblivionPspWorldModelParts.WorldImageCount(imageModel, imageGeometry.World.Materials.Count));
        Assert.Equal(82, imageModel.Images.Count);
        Assert.Equal(164, OblivionPspWorldModelParts.PlacedMeshes(imageModel).Length);
        OblivionPspDiscTestData.AssertSameModel(treeModel, imageModel);
        Assert.Equal(OblivionPspDiscTestData.PackInImage(disc) + "#Rhalta_2", imageModel.SourceIdentity,
            ignoreCase: true);
    }

    /// <summary>The build's tree and its image, or a skip naming whichever is not staged.</summary>
    private static (string Tree, string Image) Resolve(string date, string image)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var build = $"The Elder Scrolls Travels - Oblivion ({date}, PSP - Prototype)";
        var tree = RealAssetPaths.Travels.OblivionPspBuild(date);
        Assert.SkipWhen(tree is null, RealAssetPaths.SkipMessage("TES Travels: Oblivion PSP " + date));
        var disc = RealAssetPaths.DiscMedia(build, image + ".iso");
        Assert.SkipWhen(disc is null, RealAssetPaths.SkipMessage(build + " disc image"));
        return (tree, disc);
    }
}
