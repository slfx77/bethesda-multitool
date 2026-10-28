using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Scene;
using BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Rendering.TopDown;
using BethesdaMultitool.Core.Worlds;
using BethesdaMultitool.Core.Worlds.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;
using LevelFixture = BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel.BosLevelFixture;
using static BethesdaMultitool.Tests.Core.Worlds.BrotherhoodOfSteel.BosLevelWorldTestData;
using Fixture = BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel.BosLevelSceneFixture;
using Instances = BethesdaMultitool.Tests.Core.Worlds.BrotherhoodOfSteel.BosLevelWorldInstancesTestData;

namespace BethesdaMultitool.Tests.Core.Worlds.BrotherhoodOfSteel;

/// <summary>
///     The Brotherhood of Steel top view (bos-map-layers, design 3.A.5 to 3.A.8) over the synthetic tree
///     (<see cref="BosLevelWorldTestData" />): the ladder, the hidden sets, the shared surface sets, the lighting surface
///     and the source's disposal during a first build. Each case carries the near miss it rules out.
/// </summary>
public sealed class BosLevelWorldTopViewTests
{
    /// <summary>
    ///     ⚑ The ladder is the automap's rectangle at 4 pixels a world unit with the reduction bounded at 2, and the
    ///     textured set is built with scene.collision hidden: the same scene built with no hidden set keeps the ground
    ///     terraces too, so it keeps more triangles. ⛔ Near miss: drawing scene.collision (the terraces lie above the drawn
    ///     top on 10.6% to 17.4% of covered retail texels, tv-2).
    /// </summary>
    [Fact]
    public async Task TexturedSet_HidesTheTerraces_OnTheAutomapsLadder()
    {
        using var install = CreateTree();
        await using var source = BosLevelWorldSource.Open(install.Root, 1);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry(LevelId, out var entry));
        var summary = source.CatalogResult!.Levels[LevelId];
        var export = await source.PrepareExportAsync(summary, token);

        var textured = await source.LoadSurfacesAsync(summary, BosLevelWorldTopViewPaint.Textured, export.Ladder, token);

        Assert.Equal(BosLevelWorldFrame.AutomapBounds(export.Placement), textured.Ladder.Bounds);
        Assert.Equal(new MapPoint(export.Placement.West, -export.Placement.North), textured.Ladder.Origin);
        Assert.Equal(BosLevelWorldTopView.FinestPixelsPerUnit, textured.Ladder.FinestPixelsPerUnit);
        Assert.Equal(BosLevelWorldTopView.ReductionSteps, textured.MaximumReductionSteps);
        Assert.False(textured.HasDirectPath);
        Assert.Contains(SceneLayerKinds.LayerId(SceneLayerKinds.Collision),
            BosLevelWorldTopView.Options(export.Ladder).HiddenLayerSets);

        var scene = await source.LoadSceneAsync(entry, token);
        Assert.NotNull(scene);
        var shown = await WorldTopDown.BuildAsync(BosLevelWorldTopView.Scene(scene),
            (key, readToken) => source.LoadModelAsync(key, readToken), new TopDownBuildOptions(export.Ladder), token);
        Assert.True(shown.Census.TrianglesKept > textured.Census.TrianglesKept,
            $"{shown.Census.TrianglesKept} kept with the terraces, {textured.Census.TrianglesKept} without");
        Assert.True(textured.Census.TrianglesKept > 0);
    }

    /// <summary>
    ///     ⚑ Owner call O-4 (bos-level-instances, design 4.B.7): the textured top view reads the world, the ground and the
    ///     placed objects and leaves the actors and their held weapons out (they are the actor markers): the source's set
    ///     sees exactly the triangles of the filtered scene, and the posed gunslinger and its pistols add triangles to a set
    ///     built over every instance. ⛔ Near miss: the unfiltered scene, which sees more; the filter keeps the world, the
    ///     ground and the crate and drops the actor and both weapons.
    /// </summary>
    [Fact]
    public async Task TexturedSet_LeavesOutActorsAndTheirWeapons()
    {
        using var install = Instances.CreateTree();
        await using var source = BosLevelWorldSource.Open(install.Root, 1);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry(LevelId, out var entry));
        var summary = source.CatalogResult!.Levels[LevelId];
        var export = await source.PrepareExportAsync(summary, token);
        var scene = await source.LoadSceneAsync(entry, token);
        Assert.NotNull(scene);

        var textured = await source.LoadSurfacesAsync(summary, BosLevelWorldTopViewPaint.Textured, export.Ladder, token);
        var everything = await WorldTopDown.BuildAsync(scene.Document,
            (key, readToken) => source.LoadModelAsync(key, readToken), BosLevelWorldTopView.Options(export.Ladder),
            token);

        var filtered = BosLevelWorldTopView.Scene(scene);
        Assert.Equal([BosLevelWorldIds.GeometryElement, BosLevelWorldIds.ObjectElement(Instances.Crate),
                BosLevelWorldIds.GroundElement],
            filtered.Instances.Select(static instance => instance.Id));
        Assert.False(BosLevelWorldTopView.IsDrawn(BosLevelWorldIds.ActorElement(Instances.Gunslinger)));
        Assert.False(BosLevelWorldTopView.IsDrawn(BosLevelWorldIds.WeaponElement(Instances.Gunslinger, 0)));
        Assert.True(BosLevelWorldTopView.IsDrawn(BosLevelWorldIds.ObjectElement(Instances.Crate)));
        Assert.Empty(textured.Census.FailedInstances);
        Assert.True(everything.Census.TrianglesSeen > textured.Census.TrianglesSeen,
            $"{everything.Census.TrianglesSeen} seen with the actor and its weapons, {textured.Census.TrianglesSeen} without");
    }

    /// <summary>
    ///     ⚑ One set per level and picture (design 3.A.6): the height layer renders the textured set itself, and the source
    ///     keeps it, so a second request is the same instance; the lighting set is another, of one untextured material,
    ///     bos.lighting, with no image (review D-12: no texture decoded). ⛔ Near miss: a lighting set built from the
    ///     textured surfaces would carry the elements' own materials and images.
    /// </summary>
    [Fact]
    public async Task Sets_AreSharedByPicture()
    {
        using var install = CreateTree();
        await using var source = BosLevelWorldSource.Open(install.Root, 1);
        var token = TestContext.Current.CancellationToken;
        await source.LoadCatalogAsync(token);
        var summary = source.CatalogResult!.Levels[LevelId];
        var export = await source.PrepareExportAsync(summary, token);

        var textured = await source.LoadSurfacesAsync(summary, BosLevelWorldTopViewPaint.Textured, export.Ladder, token);
        var heights = await source.LoadSurfacesAsync(summary, BosLevelWorldTopViewPaint.Height, export.Ladder, token);
        var lighting = await source.LoadSurfacesAsync(summary, BosLevelWorldTopViewPaint.Lighting, export.Ladder, token);

        Assert.Same(textured, heights);
        Assert.NotSame(textured, lighting);
        var material = Assert.Single(lighting.Materials);
        Assert.Equal(BosLevelSceneWorld.LightingMaterialName, material.Name);
        Assert.Equal(SceneAlphaMode.Opaque, material.AlphaMode);
        Assert.Null(lighting.Image(material.Image));
        Assert.True(lighting.Census.TrianglesKept > 0);
        Assert.DoesNotContain(textured.Materials, static candidate =>
            candidate.Name == BosLevelSceneWorld.LightingMaterialName);
    }

    /// <summary>
    ///     ⚑ The lighting layer shows Cf itself (review D-15): LightingTexel is the sRGB transfer of Cf / 255, so a display
    ///     encodes 0x80 (the unlit 1.0) as 128, 0x40 as 64 and 0xFF as 255. ⛔ Near miss: the textured route's WhiteTexel,
    ///     min(255, (255 x Cf) &gt;&gt; 7), gives (255, 127, 255) for (0x80, 0x40, 0xFF).
    /// </summary>
    [Fact]
    public void LightingTexel_ShowsTheVertexColorItself()
    {
        Assert.Equal((byte)128, TopDownImage.LinearToSrgb(BosLevelSceneWorld.LightingTexel(0x80)));
        Assert.Equal((byte)64, TopDownImage.LinearToSrgb(BosLevelSceneWorld.LightingTexel(0x40)));
        Assert.Equal((byte)255, TopDownImage.LinearToSrgb(BosLevelSceneWorld.LightingTexel(0xFF)));
        Assert.Equal((byte)0, TopDownImage.LinearToSrgb(BosLevelSceneWorld.LightingTexel(0)));
        Assert.Equal((byte)255, TopDownImage.LinearToSrgb(BosLevelSceneWorld.WhiteTexel(0x80)));
        Assert.Equal((byte)127, TopDownImage.LinearToSrgb(BosLevelSceneWorld.WhiteTexel(0x40)));
        Assert.Equal((byte)255, TopDownImage.LinearToSrgb(BosLevelSceneWorld.WhiteTexel(0xFF)));
    }

    /// <summary>
    ///     ⚑ A lighting tile's pixel IS the element's Cf (review S2): the TST world elements, rendered through the lighting
    ///     set, show on every fully covered pixel the S11 color <see cref="BosLevelSceneLighting" /> computes for the same
    ///     fixture (no light reaches them, so every pool vertex carries the unlit color min(255, B + A)), within 1 for the
    ///     sRGB round trip. The expected color comes from the lighting model, never from the lighting document's vertices.
    ///     ⛔ Near misses, each asserted to differ from Cf first so the check can fail: the textured route's
    ///     <see cref="BosLevelSceneWorld.WhiteTexel" /> encoding of the same Cf, and a white pixel (COLOR_0 dropped on the
    ///     untextured unlit material).
    /// </summary>
    [Fact]
    public async Task LightingTiles_ShowTheElementsVertexColor()
    {
        using var install = CreateTree();
        // The generic record saturates B + A to white. Give this check distinct, unsaturated channels:
        // A at +0xC0 is (0, 16, 32), B at +0xD0 is (32, 64, 96), hence Cf is (32, 80, 128).
        var level = LevelFixture.LevelRecord(Fixture.LevelKey, []);
        new byte[] { 0, 16, 32 }.CopyTo(level, 0xC0);
        new byte[] { 32, 64, 96 }.CopyTo(level, 0xD0);
        install.Write(Fixture.DataFilePath, LevelFixture.DataFile(LevelFixture.Record(level),
            LevelFixture.Record(LevelFixture.Plain(0, Fixture.ActorKey, 24))));
        var token = TestContext.Current.CancellationToken;
        var lighting = await FixtureLightingAsync(install.Root, token);
        Assert.True(lighting.Elements > 0);
        Assert.True(lighting.LitVertices == 0,
            $"{lighting.LitVertices} lit pool vertices: the pointwise check needs every vertex at the unlit color");
        var unlit = lighting.Unlit;
        var expected = (Red: (int)unlit.Red, Green: (int)unlit.Green, Blue: (int)unlit.Blue);
        Assert.Equal((32, 80, 128), expected);
        var whiteTexel = (Red: (int)TopDownImage.LinearToSrgb(BosLevelSceneWorld.WhiteTexel(unlit.Red)),
            Green: (int)TopDownImage.LinearToSrgb(BosLevelSceneWorld.WhiteTexel(unlit.Green)),
            Blue: (int)TopDownImage.LinearToSrgb(BosLevelSceneWorld.WhiteTexel(unlit.Blue)));
        Assert.True(Distance(expected, whiteTexel) > 1,
            $"Cf {expected} and its WhiteTexel encoding {whiteTexel} must differ for the check to discriminate");
        Assert.True(Distance(expected, (255, 255, 255)) > 1, $"Cf {expected} must differ from white");

        await using var source = BosLevelWorldSource.Open(install.Root, 1);
        await source.LoadCatalogAsync(token);
        var summary = source.CatalogResult!.Levels[LevelId];
        var export = await source.PrepareExportAsync(summary, token);
        var set = await source.LoadSurfacesAsync(summary, BosLevelWorldTopViewPaint.Lighting, export.Ladder, token);
        var width = set.Ladder.PixelWidth(0);
        var height = set.Ladder.PixelHeight(0);
        var pixels = TopDownRasterizer.Render(set, 0, 0, 0, width, height, token);

        var covered = 0;
        for (var offset = 0; offset < pixels.Length; offset += 4)
        {
            if (pixels[offset + 3] != byte.MaxValue)
            {
                continue;
            }

            covered++;
            var shown = (Red: (int)pixels[offset], Green: (int)pixels[offset + 1], Blue: (int)pixels[offset + 2]);
            Assert.True(Distance(shown, expected) <= 1,
                $"pixel {offset / 4}: shown {shown}, Cf {expected} (WhiteTexel would show {whiteTexel})");
        }

        Assert.True(covered > 0, "no fully covered lighting pixel");
    }

    /// <summary>
    ///     ⚑ The height tile source's ramp spans the textured set's OPAQUE and MASK corners; a level of its tiles paints
    ///     only grays (equal channels) or transparency. ⛔ Near miss: the surface paint of the same tile, which carries the
    ///     textures' colors.
    /// </summary>
    [Fact]
    public async Task HeightTiles_PaintGrays()
    {
        using var install = CreateTree();
        await using var source = BosLevelWorldSource.Open(install.Root, 1);
        var token = TestContext.Current.CancellationToken;
        await source.LoadCatalogAsync(token);
        var summary = source.CatalogResult!.Levels[LevelId];
        var export = await source.PrepareExportAsync(summary, token);
        var set = await source.LoadSurfacesAsync(summary, BosLevelWorldTopViewPaint.Height, export.Ladder, token);
        var ramp = BosLevelWorldTopView.HeightRamp(set);
        var level = set.Ladder.LevelCount - 1;
        var width = set.Ladder.PixelWidth(level);
        var height = set.Ladder.PixelHeight(level);

        var heights = TopDownRasterizer.RenderHeights(set, level, 0, 0, width, height, ramp, token);

        var covered = 0;
        for (var offset = 0; offset < heights.Length; offset += 4)
        {
            if (heights[offset + 3] == 0)
            {
                continue;
            }

            covered++;
            Assert.Equal(heights[offset], heights[offset + 1]);
            Assert.Equal(heights[offset], heights[offset + 2]);
        }

        Assert.True(covered > 0);
        Assert.True(ramp.Maximum >= ramp.Minimum);
    }

    /// <summary>
    ///     ⚑ Disposing the source while a tile's first build runs (review D-6): the disposal retires the tile sources first
    ///     (each awaiting its build, which needs the gate) and only then takes the gate, so it completes; the tile load
    ///     either finished or was canceled or refused, and a later load is refused. ⛔ Near miss: a disposal that took the
    ///     gate first would wait for a build that waits for the gate.
    /// </summary>
    [Fact]
    public async Task Disposal_DuringAFirstBuild_Completes()
    {
        using var install = CreateTree();
        var source = BosLevelWorldSource.Open(install.Root, 1);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry(LevelId, out var entry));
        var map = await source.LoadMapAsync(entry, token);
        Assert.NotNull(map);
        var tiles = map.Tiles;
        Assert.NotNull(tiles);
        var coarsest = tiles.Top.Levels.Count - 1;

        var load = tiles.Top.LoadTileAsync(new MapTileKey(coarsest, 0, 0), token).AsTask();
        await source.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(60), token);

        var outcome = await Record.ExceptionAsync(() => load);
        Assert.True(outcome is null or OperationCanceledException or ObjectDisposedException, outcome?.ToString());
        await Assert.ThrowsAsync<ObjectDisposedException>(async () =>
            await tiles.Top.LoadTileAsync(new MapTileKey(coarsest, 0, 0), token));
        await Assert.ThrowsAsync<ObjectDisposedException>(async () => await source.LoadCatalogAsync(token));
    }

    /// <summary>
    ///     The TST level's S11 lighting as the world build computes it, read straight from the fixture files (the level's
    ///     data file and its companions under <paramref name="root" />) by inspection, so no pixel is decoded.
    /// </summary>
    private static async Task<BosLevelSceneLighting> FixtureLightingAsync(string root, CancellationToken token)
    {
        await using var assets = new FolderAssetSource(root);
        await using var levels = BethesdaSceneWorkflow.OpenLevelCompanions(null);
        var full = Path.Combine(root, Fixture.DataFilePath.Replace('/', Path.DirectorySeparatorChar));
        var item = new ModelSourceItem(assets,
            new AssetEntry(new AssetReference(assets.Id, Fixture.DataFilePath), new FileInfo(full).Length,
                Provenance: full));
        await using var stream = await item.OpenReadAsync(token);
        var cache = BethesdaModelRegistration.CreateCache();
        try
        {
            var context = new ModelReadContext(item, stream, cache, ModelNativeDetail.Metadata,
                companionResolver: levels.ResolveAsync, purpose: ModelReadPurpose.Inspection);
            var bytes = await File.ReadAllBytesAsync(full, token);
            var inputs = BosLevelSceneLoad.Load(item, context, bytes, token);
            return BosLevelSceneWorld.Build(inputs, ModelReadPurpose.Inspection, BosLevelSceneTextureCodec.Instance,
                token).Lighting;
        }
        finally
        {
            await cache.DisposeAsync();
        }
    }

    private static int Distance((int Red, int Green, int Blue) a, (int Red, int Green, int Blue) b)
    {
        return Math.Max(Math.Abs(a.Red - b.Red), Math.Max(Math.Abs(a.Green - b.Green), Math.Abs(a.Blue - b.Blue)));
    }
}
