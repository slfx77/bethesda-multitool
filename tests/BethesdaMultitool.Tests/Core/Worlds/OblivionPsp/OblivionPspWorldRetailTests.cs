using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Worlds;
using BethesdaMultitool.Core.Worlds.OblivionPsp;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.OblivionPsp;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the Oblivion PSP world adapter on the six dated UMD builds, against figures
///     measured outside the C# code.
/// </summary>
/// <remarks>
///     <para>
///         Sources: the world census and its independent verifier (<c>TestOutput/oblivion-psp-world-census-20261013</c> and
///         <c>-verify-20261013</c>: zones, the WORLD table of every world, textured zones, separate collision worlds, the
///         2007-1-31 trigger joins) and this package's own Python readers written from those reports, not their scripts
///         (<c>TestOutput/oblivion-psp-world-adapter-20261013/scratch</c>: <c>m03_census</c> reproduces the census tables
///         exactly; <c>m07_pins</c> the render-world texture census, the joins of every build, the start rule, the markers
///         by legend category and Rhalta_2; <c>m09_model_pins</c> the model's primitives, images and kept triangles).
///     </para>
///     <para>
///         The render world's texture references are fewer than the census's (which counts collision-world materials too):
///         2006-6-9 1,039 of 1,128, 2006-11-21 12,066 of 12,148 (10,583 of 10,663 in the entry), 2007-1-11 16,356 of 16,357,
///         2007-1-31 and 2007-2-1 16,495 of 16,496, 2007-4-27 929 of 929.
///     </para>
///     <para>
///         Texture binding (TestOutput/psp-2006-11-21-textures-20261026: binding verifier claims C15 to C18, design
///         measurements D1 to D4 over the six packs with the design's own walker): of the 1,483 2006-11-21 references its
///         zones do not hold, 50 bind the persistent stream Body (GlenpointOb_1 30, Glenpoint_5 20: warrior01 to warrior10,
///         Body's rasters 13 to 22, which shadow Heads' copies 27 to 36) and 1,433, whose rasters ship only in other zones,
///         stay untextured as the game draws them; 2007-1-11's 30 bind Body (rasters 0 to 9, no other persistent copy).
///         Unbound rests on D3: no non-zone, non-persistent stream holds a name the chain leaves unbound
///         (<see cref="UnboundNames_NoClassOrUiStreamHoldsThem" /> pins it).
///     </para>
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class OblivionPspWorldRetailTests
{
    /// <summary>The per-build census (see the type remarks), keyed by the build's date.</summary>
    private static readonly Dictionary<string, BuildCensus> Census = new(StringComparer.Ordinal)
    {
        ["2006-6-9"] = new BuildCensus(2, 1, 2, (51, 60_668, 89_852), 2, 0, 0, (76, 69_383, 102_828),
            (1_039, 0, 0, 1_039, 0, 0), (3, 2, 0, 1, 2), [3, 3, 24, 7, 7, 0, 49, 0, 9, 63, 24], ""),
        ["2006-11-21"] = new BuildCensus(61, 10, 30, (1_560, 940_274, 1_442_386), 25, 36, 0,
            (1_809, 1_073_278, 1_676_954), (12_066, 10_583, 50, 0, 1_433, 1_433), (119, 112, 5, 2, 110),
            [136, 119, 295, 246, 106, 18, 816, 26, 352, 373, 547], "Body 50"),
        ["2007-1-11"] = new BuildCensus(71, 11, 47, (1_696, 1_513_212, 2_199_585), 47, 23, 1,
            (1_759, 1_672_506, 2_356_447), (16_356, 16_326, 30, 0, 0, 0), (133, 127, 5, 1, 126),
            [150, 133, 696, 492, 137, 20, 1_228, 29, 442, 469, 793], "Body 30"),
        ["2007-1-31"] = new BuildCensus(72, 11, 47, (1_633, 1_513_275, 2_198_134), 49, 23, 0,
            (1_696, 1_670_043, 2_320_997), (16_495, 16_495, 0, 0, 0, 0), (133, 127, 5, 1, 126),
            [151, 133, 697, 492, 159, 20, 1_260, 31, 441, 478, 797], ""),
        ["2007-2-1"] = new BuildCensus(72, 11, 47, (1_633, 1_513_275, 2_198_134), 49, 23, 0,
            (1_696, 1_670_043, 2_320_997), (16_495, 16_495, 0, 0, 0, 0), (133, 127, 5, 1, 126),
            [151, 133, 697, 492, 159, 20, 1_260, 31, 441, 478, 797], ""),
        ["2007-4-27"] = new BuildCensus(3, 2, 3, (222, 97_549, 141_663), 3, 0, 0, (225, 103_659, 146_185),
            (929, 929, 0, 0, 0, 0), (6, 4, 0, 2, 1), [5, 6, 71, 36, 45, 0, 103, 2, 22, 6, 75], "")
    };

    /// <summary>
    ///     The extensions of the entries in both recognized packs that are not chunk streams: the .sdb string databases, the
    ///     .jpg and .png images and unlockables.xml (11 in each; TestOutput/psp-2006-11-21-textures-20261026/fix/out).
    /// </summary>
    private static readonly string[] NonStreamExtensions = [".jpg", ".png", ".sdb", ".xml"];

    /// <summary>Warrior01 to warrior10, the Body rasters the 2006-11-21 and 2007-1-11 Glenpoint worlds bind.</summary>
    private static readonly string[] Warriors =
    [
        "warrior01", "warrior02", "warrior03", "warrior04", "warrior05", "warrior06", "warrior07", "warrior08",
        "warrior09", "warrior10"
    ];

    /// <summary>
    ///     Each build's catalog matches the census: every zone offers both views, grouped by its areas; the render worlds'
    ///     sectors, triangles and vertices; the textured zones; where collision comes from; every world read (render plus
    ///     separate collision) equals the census WORLD table; the texture census through the zone's chain (own entry,
    ///     persistent streams by the stream that binds them, loose dictionary, none, and of those the references another
    ///     zone holds); the persistent streams read for 2006-11-21 and 2007-1-11 only, each chain complete there; the
    ///     trigger joins; the placed entities by legend category; and every zone opens its scene
    ///     (<see cref="AssertEveryZoneOpensItsScene" />).
    /// </summary>
    /// <param name="date">The build's date.</param>
    [Theory]
    [InlineData("2006-6-9")]
    [InlineData("2006-11-21")]
    [InlineData("2007-1-11")]
    [InlineData("2007-1-31")]
    [InlineData("2007-2-1")]
    [InlineData("2007-4-27")]
    public async Task Build_MatchesTheCensus_AndOpensEveryZone(string date)
    {
        var expected = Census[date];
        await using var source = OpenRetail(date);
        var catalog = await source.LoadCatalogAsync(TestContext.Current.CancellationToken);
        var result = source.CatalogResult!;
        var zones = result.Zones.Values.ToArray();

        Assert.Equal(expected.Zones, catalog.Entries.Count);
        Assert.All(catalog.Entries, static entry => Assert.True(entry.HasMap2D && entry.HasScene3D, entry.Id));
        Assert.Equal(expected.Areas, catalog.Groups.Count(static group => group.ParentId == OblivionPspWorldIds.BuildGroup));
        Assert.Equal(expected.Textured, zones.Count(static zone => zone.World!.IsTextured));
        Assert.Equal(expected.RenderWorlds, (zones.Sum(static zone => zone.World!.Sectors),
            zones.Sum(static zone => zone.World!.Triangles), zones.Sum(static zone => zone.World!.Vertices)));
        Assert.Equal(expected.Separate, zones.Count(static zone => zone.Collision == OblivionPspCollisionSource.Separate));
        Assert.Equal(expected.RenderCollision,
            zones.Count(static zone => zone.Collision == OblivionPspCollisionSource.RenderWorld));
        Assert.Equal(expected.Fallback, zones.Count(static zone => zone.Collision == OblivionPspCollisionSource.Fallback));
        var separate = zones.Where(static zone => zone.CollisionWorld is not null).ToArray();
        Assert.Equal(expected.Separate, separate.Length);
        Assert.Equal(expected.AllWorlds,
            (expected.RenderWorlds.Sectors + separate.Sum(static zone => zone.CollisionWorld!.Sectors),
                expected.RenderWorlds.Triangles + separate.Sum(static zone => zone.CollisionWorld!.Triangles),
                expected.RenderWorlds.Vertices + separate.Sum(static zone => zone.CollisionWorld!.Vertices)));

        var textures = zones.Select(static zone => zone.Textures!).ToArray();
        var elsewhere = zones.Sum(zone => zone.Textures!.MissingReferenceCounts
            .Where(pair => result.Elsewhere(pair.Key, zone.EntryName).Count > 0).Sum(static pair => pair.Value));
        Assert.Equal(expected.Textures, (textures.Sum(static census => census.References),
            textures.Sum(static census => census.InEntry), textures.Sum(static census => census.InPersistent),
            textures.Sum(static census => census.InLooseDictionary),
            textures.Sum(static census => census.MissingReferences), elsewhere));
        var holders = textures.SelectMany(static census => census.PersistentCounts)
            .GroupBy(static pair => pair.Key, StringComparer.Ordinal)
            .OrderBy(static group => group.Key, StringComparer.Ordinal)
            .Select(static group => $"{group.Key} {group.Sum(static pair => pair.Value)}");
        Assert.Equal(expected.PersistentHolders, string.Join(", ", holders));
        var recognized = date is "2006-11-21" or "2007-1-11";
        Assert.Equal(recognized, result.Persistent.IsRead);
        Assert.Equal(recognized, result.Persistent.IsComplete);
        Assert.All(zones, zone => Assert.Equal(recognized, zone.TextureChain.IsComplete));
        Assert.All(textures, census => Assert.Equal(recognized, census.ChainRead));

        var links = result.Links;
        Assert.Equal(expected.Links, (links.Count, links.Count(static link => link.ResolvedKey is not null && link.ExactCase),
            links.Count(static link => link.ResolvedKey is not null && !link.ExactCase),
            links.Count(static link => link.ResolvedKey is null), links.Count(static link => link.EntranceFound)));

        var categories = new int[OblivionPspWorldLegend.Legend.Categories.Count];
        foreach (var zone in zones)
        {
            var markers = OblivionPspWorldMarkers.Build(zone);
            foreach (var marker in markers.Links.Concat(markers.Entities))
            {
                categories[marker.CategoryIndex]++;
            }
        }

        Assert.Equal(expected.Markers, categories);
        await AssertEveryZoneOpensItsScene(source, catalog, date);
    }

    /// <summary>
    ///     Every zone of a build opens a 3D document: a scene in the zone's frame with one instance (its model key the
    ///     zone's identity, at the identity) and a start pose at a <c>CPlayerSpawner</c>, by the documented rule: June 2006
    ///     at "initial" (eyes 1.75 and 1.6 from each zone's camera), every later zone at "1" but 2007-4-27's
    ///     Demo3_Anticlere_1b, whose one spawner is unnamed; every 2007 eye 1.5.
    /// </summary>
    private static async Task AssertEveryZoneOpensItsScene(OblivionPspWorldSource source, WorldCatalog catalog,
        string date)
    {
        var token = TestContext.Current.CancellationToken;
        var kinds = new Dictionary<OblivionPspWorldStartKind, int>();
        foreach (var entry in catalog.Entries)
        {
            var scene = await source.LoadSceneAsync(entry, token);
            Assert.NotNull(scene);
            Assert.True(scene.Document.Coordinates.HasSameFrame(entry.Coordinates!), entry.Id);
            var instance = Assert.Single(scene.Document.Instances);
            Assert.Equal(entry.Id, instance.ModelKey);
            Assert.Equal(Matrix4x4.Identity, instance.Transform);
            Assert.NotNull(scene.Document.StartPose);
            kinds[scene.Start.Kind] = kinds.GetValueOrDefault(scene.Start.Kind) + 1;
            if (date != "2006-6-9")
            {
                Assert.Equal(1.5f, scene.Start.EyeHeight);
            }
        }

        var zones = catalog.Entries.Count;
        switch (date)
        {
            case "2006-6-9":
                Assert.Equal(zones, kinds[OblivionPspWorldStartKind.Initial]);
                Assert.Equal(1.75f, (await Scene(source, catalog, "1_1_prison")).Start.EyeHeight);
                Assert.Equal(1.6f, (await Scene(source, catalog, "1_2_crypt")).Start.EyeHeight);
                break;
            case "2007-4-27":
                Assert.Equal(2, kinds[OblivionPspWorldStartKind.FirstEntrance]);
                Assert.Equal(1, kinds[OblivionPspWorldStartKind.FirstSpawner]);
                Assert.Equal(OblivionPspWorldStartKind.FirstSpawner,
                    (await Scene(source, catalog, "demo3_anticlere_1b")).Start.Kind);
                break;
            default:
                Assert.Equal(zones, kinds[OblivionPspWorldStartKind.FirstEntrance]);
                break;
        }
    }

    /// <summary>
    ///     Every 2007-1-31 zone's model builds its render world: one primitive per material with a triangle (16,682 over the
    ///     72 zones, in the world mesh), one image per distinct texture name that resolves (3,085, the document's first
    ///     images), no world texture problem, and every triangle but the six with a repeated corner drawn (1,513,269 of
    ///     1,513,275). The placed objects follow in the same documents (OblivionPspPlacedObjectsRetailTests), so these are
    ///     the world's shares, not the documents' totals.
    /// </summary>
    [Fact]
    public async Task EveryJanuary31Model_DrawsItsWorld()
    {
        await using var source = OpenRetail("2007-1-31");
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        long primitives = 0, images = 0, triangles = 0, diagnostics = 0;
        foreach (var entry in catalog.Entries)
        {
            var geometry = await source.LoadGeometryAsync(entry, token);
            var model = await source.LoadModelAsync(entry.Id, token);
            Assert.NotNull(geometry);
            Assert.NotNull(model);
            images += OblivionPspWorldModelParts.WorldImageCount(model, geometry.World.Materials.Count);
            diagnostics += OblivionPspWorldModelParts.WorldDiagnostics(model).Length;
            var world = OblivionPspWorldModelParts.WorldMesh(model)?.Primitives ?? [];
            primitives += world.Count;
            triangles += world.Sum(static primitive => primitive.Indices.Count / 3);
        }

        Assert.Equal(16_682L, primitives);
        Assert.Equal(3_085L, images);
        Assert.Equal(0L, diagnostics);
        Assert.Equal(1_513_269L, triangles);
    }

    /// <summary>
    ///     Rhalta_2 (2007-1-31, entry 127): its entry's detail, group, frame and markers; its start at the spawner named
    ///     "1" (entity 3) at (-20.734, 5.488, 42.952) facing +X; its map's picture (86.81 x 106.63 units at 2,048 pixels on
    ///     the longer side: 1,668 x 2,048); its model's world, 878 primitives over 64 images, and its 74 placed objects
    ///     (164 atomics, 18 more images; OblivionPspPlacedObjectsRetailTests). Explore's own path reaches the source: the
    ///     classic locator names Oblivion PSP for the build, and the registry's source maps the browsed pack entry to the
    ///     zone.
    /// </summary>
    [Fact]
    public async Task Rhalta2_DetailStartMapAndModel()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Travels.OblivionPspBuild("2007-1-31");
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("TES Travels: Oblivion PSP 2007-1-31"));
        var token = TestContext.Current.CancellationToken;
        var profile = GameProfiles.For(BethesdaGame.OblivionPsp);
        Assert.Equal(BethesdaGame.OblivionPsp, ClassicGameLocator.DetectRootForFile(Path.Combine(root, "_"))?.Profile.Game);
        await using (var registered = ClassicWorldAdapters.TryOpen(profile, root, 0))
        {
            Assert.NotNull(registered);
            Assert.Equal("oblivion-psp/zone/rhalta_2", registered.EntryForAsset(@"PSP_GAME\USRDIR\GR.ARC\Rhalta_2"));
        }

        await using var source = OblivionPspWorldSource.Open(root);
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry("oblivion-psp/zone/rhalta_2", out var entry));
        Assert.Equal("Rhalta_2", entry.Label);
        Assert.Equal("oblivion-psp.area/rhalta", entry.GroupId);
        Assert.Equal(267L, entry.ContentCount);
        Assert.Equal(
            "GR.ARC entry 127; world: 56 sectors, 39,837 triangles, 50,964 vertices, textured, prelit " +
            "(flags 0x4001003D); collision: a separate world of 2,501 triangles (not walked yet); textures: 878 of 878 " +
            "in the entry; exits: Rhalta_3 (1), Rhalta_1 (2); entrances: 1, 2; OPAK 0x4F26CF0E", entry.Detail);
        var frame = entry.DefaultFrame!.Value;
        Assert.Equal(-31.6578999, frame.X, 3);
        Assert.Equal(-59.0178223, frame.Y, 3);
        Assert.Equal(86.8085003, frame.Width, 3);
        Assert.Equal(106.6291237, frame.Height, 3);

        var scene = await source.LoadSceneAsync(entry, token);
        Assert.NotNull(scene);
        Assert.Equal(OblivionPspWorldStartKind.FirstEntrance, scene.Start.Kind);
        Assert.Equal(3, scene.Start.EntityOrdinal);
        Assert.Equal(-20.7338085, scene.Start.Feet.X, 3);
        Assert.Equal(5.4879975, scene.Start.Feet.Y, 3);
        Assert.Equal(42.9524651, scene.Start.Feet.Z, 3);
        Assert.Equal(1.0, scene.Start.Forward.X, 4);
        Assert.Equal(0.0, scene.Start.Forward.Z, 4);

        var map = await source.LoadMapAsync(entry, token);
        Assert.NotNull(map);
        Assert.Equal((1_668, 2_048), (map.Picture.Image.Width, map.Picture.Image.Height));
        Assert.Equal(267, map.Document.Layers.Sum(static layer => layer.Markers.Count));
        Assert.Equal(4, map.Document.Layers.Single(static layer => layer.Id == OblivionPspWorldMapBuilder.LinksLayerId)
            .Markers.Count);
        Assert.True(map.Picture.CoveredPixels > 0);

        var geometry = await source.LoadGeometryAsync(entry, token);
        var model = await source.LoadModelAsync(entry.Id, token);
        Assert.NotNull(geometry);
        Assert.NotNull(model);
        var world = OblivionPspWorldModelParts.WorldMesh(model);
        Assert.NotNull(world);
        Assert.Equal(878, world.Primitives.Count);
        Assert.Equal(64, OblivionPspWorldModelParts.WorldImageCount(model, geometry.World.Materials.Count));
        Assert.Empty(OblivionPspWorldModelParts.WorldDiagnostics(model));
    }

    /// <summary>
    ///     The names whose rasters ship only in other zones stay untextured, as the game draws them (every other zone is
    ///     released and purged before a zone's stream loads; verifier C7 to C9): GlenpointOb_2's 355 references name 87
    ///     rasters, GlenpointOb_3's 58 and GlenpointOb_4's 82, all held only by AnticlereOb zones, and RhaltaOb_7's one,
    ///     RP_Chain, by six Rhalta zones; each world binds no image for them and carries one INFORMATION diagnostic per name
    ///     (texture-unbound), naming the holders. Near miss: the old any-entry first match would texture all 1,433.
    ///     2007-1-11's GlenpointOb_3, whose CZoneCollision attaches nothing, falls back to the render world.
    /// </summary>
    [Fact]
    public async Task CrossEntryTextures_AreReported_AndTheCollisionFallbackHolds()
    {
        await using var november = OpenRetail("2006-11-21");
        var token = TestContext.Current.CancellationToken;
        var catalog = await november.LoadCatalogAsync(token);
        var glenpoint = november.CatalogResult!.Zones["glenpointob_2"];
        Assert.Equal((355, 0, 0, 355), (glenpoint.Textures!.References, glenpoint.Textures.InEntry,
            glenpoint.Textures.InPersistent, glenpoint.Textures.MissingReferences));
        var strings = SharedStrings.Create(CultureInfo.InvariantCulture);
        foreach (var (key, unbound, holder, imageless) in new[]
                 {
                     ("glenpointob_2", 87, "AnticlereOb_", true), ("glenpointob_3", 58, "AnticlereOb_", true),
                     ("glenpointob_4", 82, "AnticlereOb_", true),
                     ("rhaltaob_7", 1, "only Rhalta_2, Rhalta_3, Rhalta_4, Rhalta_5, Rhalta_6, rhalta_1 hold it", false)
                 })
        {
            var entry = Entry(catalog, key);
            var geometry = await november.LoadGeometryAsync(entry, token);
            var model = await november.LoadModelAsync(entry.Id, token);
            Assert.NotNull(geometry);
            Assert.NotNull(model);
            var world = OblivionPspWorldModelParts.WorldDiagnostics(model);
            Assert.Equal(unbound, world.Length);
            Assert.All(world, diagnostic =>
            {
                Assert.Equal(OblivionPspWorldModelBuilder.TextureUnboundCode, diagnostic.Code);
                Assert.Equal(SceneDiagnosticSeverity.Information, diagnostic.Severity);
                Assert.Contains(holder, diagnostic.Message.Resolve(strings), StringComparison.Ordinal);
            });
            Assert.All(geometry.Materials.Where(static material => material.Outcome == OblivionPspTextureOutcome.Unbound),
                static material => Assert.Null(material.Texture));
            if (imageless)
            {
                Assert.Equal(0, OblivionPspWorldModelParts.WorldImageCount(model, geometry.World.Materials.Count));
            }
        }

        await using var january = OpenRetail("2007-1-11");
        await january.LoadCatalogAsync(token);
        Assert.Equal(OblivionPspCollisionSource.Fallback, january.CatalogResult!.Zones["glenpointob_3"].Collision);
    }

    /// <summary>
    ///     The persistent tail binds as the game's find walks it (verifier C17; design D2): GlenpointOb_1 and Glenpoint_5
    ///     (2006-11-21) and GlenpointOb_1 (2007-1-11), whose own dictionaries are empty, bind warrior01 to warrior10 to the
    ///     persistent stream Body, each at Body's raster (2006-11-21 22, 21, 18, 20, 19, 15, 14, 13, 16, 17; 2007-1-11 9, 8,
    ///     5, 7, 6, 2, 1, 0, 3, 4), shadowing Heads' copy in 2006-11-21 (27 to 36: the near miss oldest first binds those)
    ///     and none in 2007-1-11; ten world images, no world diagnostic.
    /// </summary>
    /// <param name="date">The build's date.</param>
    /// <param name="key">The zone's key.</param>
    /// <param name="shadowed">The later persistent copies each binding shadows.</param>
    /// <param name="ordinals">Body's raster ordinals of warrior01 to warrior10.</param>
    [Theory]
    [InlineData("2006-11-21", "glenpointob_1", 1, new[] { 22, 21, 18, 20, 19, 15, 14, 13, 16, 17 })]
    [InlineData("2006-11-21", "glenpoint_5", 1, new[] { 22, 21, 18, 20, 19, 15, 14, 13, 16, 17 })]
    [InlineData("2007-1-11", "glenpointob_1", 0, new[] { 9, 8, 5, 7, 6, 2, 1, 0, 3, 4 })]
    public async Task PersistentChain_BindsAsTheGameFinds(string date, string key, int shadowed, int[] ordinals)
    {
        await using var source = OpenRetail(date);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        var entry = Entry(catalog, key);

        var geometry = await source.LoadGeometryAsync(entry, token);
        var model = await source.LoadModelAsync(entry.Id, token);

        Assert.NotNull(geometry);
        Assert.NotNull(model);
        var bindings = new SortedDictionary<string, OblivionPspTextureBinding>(StringComparer.Ordinal);
        foreach (var material in geometry.Materials)
        {
            if (material is { Texture: { } texture, Binding: { } binding })
            {
                bindings[texture.Name] = binding;
            }
        }

        Assert.Equal(Warriors, bindings.Keys);
        Assert.All(bindings.Values, binding => Assert.Equal((OblivionPspDictionaryRole.Persistent, "Body", shadowed),
            (binding.Role, binding.EntryName, binding.Shadowed)));
        Assert.Equal(ordinals, bindings.Values.Select(static binding => binding.RasterOrdinal));
        Assert.DoesNotContain(bindings.Values, static binding => binding.EntryName == "Heads");
        Assert.Equal(10, OblivionPspWorldModelParts.WorldImageCount(model, geometry.World.Materials.Count));
        Assert.Empty(OblivionPspWorldModelParts.WorldDiagnostics(model));
    }

    /// <summary>
    ///     The zone's own dictionary comes first (verifier C13; design D4): Rhalta_6 binds T_NME_Rhalta_Mage_A_01 to its own
    ///     raster (2006-11-21 56, 2007-1-11 58), shadowing the persistent Body copy (62 and 26), which decodes the same; the
    ///     binding identity is what tells the rules apart. Near miss: the persistent streams first would bind Body's.
    /// </summary>
    /// <param name="date">The build's date.</param>
    /// <param name="own">Rhalta_6's raster ordinal.</param>
    /// <param name="body">Body's raster ordinal of the same name.</param>
    [Theory]
    [InlineData("2006-11-21", 56, 62)]
    [InlineData("2007-1-11", 58, 26)]
    public async Task PersistentChain_OwnDictionaryComesFirst(string date, int own, int body)
    {
        const string name = "T_NME_Rhalta_Mage_A_01";
        await using var source = OpenRetail(date);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);

        var geometry = await source.LoadGeometryAsync(Entry(catalog, "rhalta_6"), token);

        Assert.NotNull(geometry);
        var binding = Assert.Single(geometry.Materials
            .Where(material => material.Texture is { } texture &&
                               OblivionPspTextureNameComparer.Instance.Equals(texture.Name, name))
            .Select(static material => material.Binding).Distinct());
        Assert.Equal(new OblivionPspTextureBinding(OblivionPspDictionaryRole.Zone, geometry.Zone.EntryName, 0, own, 1),
            binding);
        var bodyDictionary = Assert.Single(source.CatalogResult!.Persistent.LoadOrder,
            static live => live.EntryName == "Body").Dictionary;
        Assert.NotNull(bodyDictionary);
        Assert.True(OblivionPspTextureNameComparer.Instance.Equals(name, bodyDictionary.Rasters[body].ExactName));
    }

    /// <summary>
    ///     The Unbound outcome ("untextured, as the game draws it") rests on a measurement, not on a rule BMT applies: BMT
    ///     does not search the non-zone streams that may be live (class templates, UI; verifier open item 1). This pins
    ///     design D3 over both recognized packs: every name the chain leaves unbound, world and placed, is held by no
    ///     texture dictionary of any entry that is neither a zone nor a persistent stream. Controls: the scan reads those
    ///     streams (SFX_Blue_Flame, which the persistent Effects / Effects2 bind, is in the CEnemyBehaviourLoot class
    ///     streams of both builds), every chain is complete, and the scanned population is D3's: of the entries that are
    ///     neither a zone nor a persistent stream every chunk stream reads (D3's 48 and 43, one texture dictionary each),
    ///     and only the 11 that are not chunk streams are refused, each by its extension, so a reader regression that
    ///     refuses a class or UI stream fails here instead of leaving it unmeasured (the counts reproduced by
    ///     TestOutput/psp-2006-11-21-textures-20261026/fix/out/s3_other_streams.txt with the design's own walker).
    /// </summary>
    /// <param name="date">The build's date.</param>
    /// <param name="scanned">The entries that are neither a zone nor a persistent stream.</param>
    /// <param name="streams">Those that are chunk streams, every one of which must read (D3).</param>
    /// <param name="dictionaries">The texture dictionaries those streams hold.</param>
    /// <param name="rasters">The rasters of those dictionaries.</param>
    [Theory]
    [InlineData("2006-11-21", 59, 48, 48, 668)]
    [InlineData("2007-1-11", 54, 43, 43, 523)]
    public async Task UnboundNames_NoClassOrUiStreamHoldsThem(string date, int scanned, int streams, int dictionaries,
        int rasters)
    {
        await using var source = OpenRetail(date);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        var result = source.CatalogResult!;
        var list = result.Persistent.List;
        Assert.NotNull(list);
        Assert.True(result.Persistent.IsComplete);

        var unbound = new HashSet<string>(OblivionPspTextureNameComparer.Instance);
        foreach (var entry in catalog.Entries)
        {
            var geometry = await source.LoadGeometryAsync(entry, token);
            Assert.NotNull(geometry);
            Assert.True(geometry.Chain.IsComplete, entry.Id);
            for (var index = 0; index < geometry.Materials.Count; index++)
            {
                if (geometry.Materials[index].Outcome == OblivionPspTextureOutcome.Unbound &&
                    geometry.World.Materials[index].Texture is { } reference)
                {
                    unbound.Add(reference.Name);
                }
            }

            foreach (var material in geometry.Objects.Placements.Concat(geometry.Objects.SkyDomes)
                         .SelectMany(static placement => placement.Atomics)
                         .SelectMany(static atomic => atomic.Materials))
            {
                if (material.Texture?.Outcome == OblivionPspTextureOutcome.Unbound &&
                    material.Material.Texture is { } texture)
                {
                    unbound.Add(texture.Name);
                }
            }
        }

        var zones = result.Zones.Values.Select(static zone => zone.EntryName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var persistent = list.LoadOrder.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var held = new HashSet<string>(OblivionPspTextureNameComparer.Instance);
        var overlap = new List<string>();
        var refused = new List<(string Name, string? Error)>();
        var scannedCount = 0;
        var dictionaryCount = 0;
        var rasterCount = 0;
        using (var install = OblivionPspWorldInstall.Open(source.Root))
        {
            foreach (var entry in install.Archive.Entries)
            {
                if (zones.Contains(entry.Name) || persistent.Contains(entry.Name))
                {
                    continue;
                }

                scannedCount++;
                var bytes = install.Read(entry);
                if (OblivionPspEntryContent.TryRead(bytes, out var error) is not { } content)
                {
                    refused.Add((entry.Name, error));
                    continue;
                }

                foreach (var resource in content.Resources.Where(static candidate => string.Equals(candidate.TypeName,
                             OblivionPspResourceWrapper.TextureDictionaryType, StringComparison.Ordinal)))
                {
                    var dictionary = OblivionPspWorldTextures.ReadDictionary(install, entry, bytes, resource, out _);
                    Assert.NotNull(dictionary);
                    dictionaryCount++;
                    rasterCount += dictionary.Rasters.Count;
                    foreach (var name in dictionary.Rasters.Select(static raster => raster.ExactName).OfType<string>())
                    {
                        held.Add(name);
                        if (unbound.Contains(name))
                        {
                            overlap.Add(entry.Name + ": " + name);
                        }
                    }
                }
            }
        }

        Assert.Equal(scanned, scannedCount);
        Assert.All(refused, static item => Assert.Contains(Path.GetExtension(item.Name), NonStreamExtensions));
        Assert.Equal(streams, scannedCount - refused.Count);
        Assert.Equal(dictionaries, dictionaryCount);
        Assert.Equal(rasters, rasterCount);
        Assert.NotEmpty(unbound);
        Assert.Contains(held, static name => OblivionPspTextureNameComparer.Instance.Equals(name, "SFX_Blue_Flame"));
        Assert.Empty(overlap);
    }

    private static WorldEntry Entry(WorldCatalog catalog, string key)
    {
        Assert.True(catalog.TryGetEntry(OblivionPspWorldIds.ZonePrefix + key, out var entry), key);
        return entry;
    }

    private static OblivionPspWorldSource OpenRetail(string date)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Travels.OblivionPspBuild(date);
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("TES Travels: Oblivion PSP " + date));
        return OblivionPspWorldSource.Open(root);
    }

    private static async Task<OblivionPspWorldSceneResult> Scene(OblivionPspWorldSource source, WorldCatalog catalog,
        string key)
    {
        Assert.True(catalog.TryGetEntry(OblivionPspWorldIds.ZonePrefix + key, out var entry));
        var scene = await source.LoadSceneAsync(entry, TestContext.Current.CancellationToken);
        Assert.NotNull(scene);
        return scene;
    }

    /// <summary>One build's expected figures (see the type remarks).</summary>
    private sealed record BuildCensus(
        int Zones,
        int Areas,
        int Textured,
        (int Sectors, long Triangles, long Vertices) RenderWorlds,
        int Separate,
        int RenderCollision,
        int Fallback,
        (int Sectors, long Triangles, long Vertices) AllWorlds,
        (int References, int InEntry, int InPersistent, int InLoose, int Missing, int Elsewhere) Textures,
        (int Triggers, int Exact, int Case, int None, int Found) Links,
        int[] Markers,
        string PersistentHolders);
}
