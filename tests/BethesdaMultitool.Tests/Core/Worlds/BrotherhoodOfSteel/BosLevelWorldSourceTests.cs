using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Worlds.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Worlds;
using Xunit;
using static BethesdaMultitool.Tests.Core.Worlds.BrotherhoodOfSteel.BosLevelWorldTestData;

namespace BethesdaMultitool.Tests.Core.Worlds.BrotherhoodOfSteel;

/// <summary>
///     The Brotherhood of Steel world source over the synthetic tree and its ISO image (<see cref="BosLevelWorldTestData" />):
///     the catalog, each level's scene through the S1 loader and the S7 ground, the model through the scene reader, the
///     presentation and the source's refusals.
/// </summary>
public sealed class BosLevelWorldSourceTests
{
    /// <summary>
    ///     The catalog lists every level directory in the locator's order under one group per chapter directory: TST with its
    ///     map and scene, labeled by the long name its string database names and its directory code; NOW and BAD listed with the
    ///     reason each opens nothing (a world its clump does not hold, read from the clump's table; no level record). ALL.DDF,
    ///     the master table at the data root, is no level directory's file and is not listed.
    /// </summary>
    [Fact]
    public async Task Catalog_ListsEveryLevelDirectory_WithItsLongNameOrWhyItOpensNothing()
    {
        using var install = CreateTree();
        await using var source = BosLevelWorldSource.Open(install.Root, 3);
        var token = TestContext.Current.CancellationToken;

        var catalog = await source.LoadCatalogAsync(token);

        Assert.Equal(3, catalog.SourceGeneration);
        Assert.Equal(["bos.chapter/data/c1", "bos.chapter/data/c3", "bos.chapter/data/t"],
            catalog.Groups.Select(static group => group.Id));
        Assert.Equal(["Chapter 1 (C1)", "Chapter 3 (C3)", "T"], catalog.Groups.Select(static group => group.Label));
        Assert.Equal([LevelId, NoWorldId, NotALevelId], catalog.Entries.Select(static entry => entry.Id));

        var level = catalog.Entries[0];
        Assert.Equal("TEST_1a (TST)", level.Label);
        Assert.Equal(WorldEntryKind.Level, level.Kind);
        Assert.Equal("bos.chapter/data/c1", level.GroupId);
        Assert.Equal(WorldCapabilities.Map2D | WorldCapabilities.Scene3D, level.Capabilities);
        Assert.Equal("DATA/C1/TST/TST.DDF, long name from TST.SDB (its name hash is the level record's key)",
            level.Detail);
        Assert.Equal(LevelId, level.Coordinates?.WorldId);
        Assert.Null(level.UnavailableReason);

        var noWorld = catalog.Entries[1];
        Assert.Equal(NoWorldLongName + " (NOW)", noWorld.Label);
        Assert.Equal(WorldCapabilities.None, noWorld.Capabilities);
        Assert.Equal(string.Create(CultureInfo.InvariantCulture,
                $"NOW.DDF: the level record's world (slot 0, tag 0x{BosLevelFixture.WorldTag:X8}) is not a section " +
                $"of NOW.CLP, so the level has no world to draw"),
            noWorld.UnavailableReason);

        var notALevel = catalog.Entries[2];
        Assert.Equal("BAD", notALevel.Label);
        Assert.Equal(WorldCapabilities.None, notALevel.Capabilities);
        Assert.Equal("BAD.DDF: holds no level record (class 8), so it is not a level.", notALevel.UnavailableReason);
    }

    /// <summary>
    ///     ⚑ TST's scene opens at its default Player1 (placement 2) on the floor search there, 25, the eye 49.5 above, facing
    ///     +y; the one instance is the level's composed geometry at identity, keyed by the level's identity; the document's
    ///     full collision is the engine's own (the floor search and the wall sweep, no ground-only source and no walk body),
    ///     with Nadia's walk, +Z up and the reader's units. The ground answers 25 for an eye at 15.
    /// </summary>
    [Fact]
    public async Task Scene_OpensAtTheDefaultPlayer_OnTheEnginesFloor()
    {
        using var install = CreateTree();
        await using var source = BosLevelWorldSource.Open(install.Root, 1);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);

        var scene = await source.LoadSceneAsync(Entry(catalog, LevelId), token);

        Assert.NotNull(scene);
        var document = scene.Document;
        Assert.Equal(BosLevelWorldStartKind.DefaultPlayer, scene.Start.Kind);
        Assert.Equal(2, scene.Start.Placement);
        Assert.Equal(new Vector3(106, 41, 74.5f), document.StartPose?.Position);
        Assert.Equal(Vector3.UnitZ, document.WorldUp);
        Assert.Same(BosLevelSceneUnits.Units, document.Units);
        var instance = Assert.Single(document.Instances);
        Assert.Equal(BosLevelWorldIds.GeometryElement, instance.Id);
        Assert.Equal(LevelId, instance.ModelKey);
        Assert.Equal(Matrix4x4.Identity, instance.Transform);
        Assert.Null(document.GroundCollision);
        Assert.Null(document.WalkBody);
        var collision = Assert.IsType<BosLevelWorldCollision>(document.Collision);
        Assert.Same(scene.Level.World, collision.World);
        Assert.Equal(25f, collision.SampleGround(new Vector3(106, 41, 15), Vector3.UnitZ, token));
        Assert.True(collision.CanResolveHorizontal);
        Assert.True(document.CanWalk);
        Assert.Same(BosLevelWorldWalkMotion.Options, document.MotionOptions);
        Assert.Equal(BosPlatform.Ps2, scene.Level.Level.Platform);
        Assert.Equal(4, scene.Level.Placements?.Entries.Count);
    }

    /// <summary>
    ///     The model key resolves to the scene reader's composition of the level (one decode path, <c>bmt.bos.level</c>),
    ///     named by the long name the reader verifies, which declares the <c>scene.collision</c> set (the ground tables'
    ///     terraces, a drawn layer only), default-off, holding the ground document's root; a key the catalog does not hold as
    ///     a level with a scene (NOW, an unknown key) resolves to nothing, and no sprite key resolves.
    /// </summary>
    [Fact]
    public async Task Model_IsTheSceneReadersLevel_DeclaringTheCoveredCollisionSet()
    {
        using var install = CreateTree();
        await using var source = BosLevelWorldSource.Open(install.Root, 1);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        var scene = await source.LoadSceneAsync(Entry(catalog, LevelId), token);
        Assert.NotNull(scene);
        var content = scene.Document.Content;
        Assert.NotNull(content);

        var model = await content.LoadModelAsync(LevelId, token);

        Assert.NotNull(model);
        Assert.Equal(BosLevelSceneFormat.FormatId, model.SourceFormat);
        Assert.Equal("TEST_1a", model.Name);
        var collision = Assert.Single(model.LayerSets, static set => set.Id == BosLevelWorldSceneBuilder.CollisionLayerSet);
        Assert.Single(collision.Members);
        Assert.False(collision.DefaultOn);
        Assert.Null(await content.LoadModelAsync(NoWorldId, token));
        Assert.Null(await content.LoadModelAsync("bos/level/data/c9/none", token));
        Assert.Null(await content.LoadSpriteAsync("anything", token));
    }

    /// <summary>
    ///     A disc image: the catalog lists the same three entries, but NOW offers a map and a scene, its world not checked
    ///     until it opens (a disc image's clump is read whole); TST's scene, model and map read out of the image as from the
    ///     tree, and NOW's scene and map are both refused with the S1 loader's reason.
    /// </summary>
    [Fact]
    public async Task DiscImage_ChecksTheWorldWhenTheLevelOpens()
    {
        using var install = CreateDisc();
        await using var source = BosLevelWorldSource.Open(install.Image, 1);
        var token = TestContext.Current.CancellationToken;

        var catalog = await source.LoadCatalogAsync(token);

        Assert.Equal([LevelId, NoWorldId, NotALevelId], catalog.Entries.Select(static entry => entry.Id));
        var noWorld = catalog.Entries[1];
        Assert.Equal(WorldCapabilities.Map2D | WorldCapabilities.Scene3D, noWorld.Capabilities);
        Assert.Contains("its world is checked when the level opens", noWorld.Detail, StringComparison.Ordinal);
        Assert.Equal(WorldCapabilities.None, catalog.Entries[2].Capabilities);
        var scene = await source.LoadSceneAsync(Entry(catalog, LevelId), token);
        Assert.NotNull(scene);
        Assert.Equal(new Vector3(106, 41, 74.5f), scene.Document.StartPose?.Position);
        var model = await scene.Document.Content!.LoadModelAsync(LevelId, token);
        Assert.NotNull(model);
        Assert.Equal(BosLevelSceneFormat.FormatId, model.SourceFormat);
        var refused = await Assert.ThrowsAsync<NotSupportedException>(async () =>
            await source.LoadSceneAsync(noWorld, token));
        Assert.Contains("ships no world for NOW", refused.Message, StringComparison.Ordinal);
        var map = await source.LoadMapAsync(Entry(catalog, LevelId), token);
        Assert.NotNull(map);
        Assert.Equal(AutomapIndices(), map.Automap.Indices);
        var refusedMap = await Assert.ThrowsAsync<NotSupportedException>(async () =>
            await source.LoadMapAsync(noWorld, token));
        Assert.Contains("ships no world for NOW", refusedMap.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The presentation describes the one geometry element (the level, its file, the console, the ground, the walls, the
    ///     walk, what of the engine's walk is not reproduced, the black it clears to and where it opened) and nothing else,
    ///     and its document, the one the presenter and <c>render classic-world</c> draw, declares the frame clear (near
    ///     miss: no background, BMT's state before 2026-10-21); the map presentation wraps the level's map (the automap
    ///     and the starts, <see cref="BosLevelWorldMapTests" />) for the same entry; a stale entry is refused by both.
    /// </summary>
    [Fact]
    public async Task Presentation_DescribesTheGeometry_AndOffersTheMap()
    {
        using var install = CreateTree();
        await using var source = BosLevelWorldDocumentSource.Open(install.Root, 2);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        var entry = Entry(catalog, LevelId);

        var presentation = await source.LoadSceneAsync(entry, token);
        var map = await source.LoadMapAsync(entry, token);

        Assert.NotNull(presentation);
        Assert.NotNull(map);
        Assert.Same(entry, map.Entry);
        Assert.Same(BosLevelClearBackground.Instance, presentation.Document.ScreenBackground);
        Assert.Equal(2, map.Document.Layers.Count);
        Assert.Equal(BosLevelWorldMapBuilder.AutomapLayerId, map.Document.Layers[0].Id);
        Assert.Equal(BosLevelWorldMapBuilder.StartsLayerId, map.Document.Layers[1].Id);
        Assert.NotNull(presentation.DescribeElement);
        var details = presentation.DescribeElement(BosLevelWorldIds.GeometryElement);
        Assert.NotNull(details);
        Assert.Equal("TEST_1a (TST)", details.DisplayName);
        var properties = details.Properties.ToDictionary(static pair => pair.Key, static pair => pair.Value);
        Assert.Equal("DATA/C1/TST/TST.DDF", properties["Level file"]);
        Assert.Equal("PS2", properties["Console"]);
        Assert.Equal(BosLevelWorldInspection.Ground, properties["Ground"]);
        Assert.Equal(BosLevelWorldInspection.Walls, properties["Walls"]);
        Assert.Equal(BosLevelWorldWalkMotion.Summary, properties["Walk"]);
        Assert.Equal(BosLevelWorldWalkMotion.NotReproduced, properties["Walk not reproduced"]);
        Assert.Equal(BosLevelWorldInspection.NotDrawn, properties["Not drawn"]);
        Assert.DoesNotContain("not decoded", properties["Not drawn"], StringComparison.Ordinal);
        Assert.Equal(BosLevelClearBackground.Summary, properties["Background"]);
        Assert.StartsWith("black, ", properties["Background"], StringComparison.Ordinal);
        Assert.Contains("0x0018C3D0", properties["Background"], StringComparison.Ordinal);
        Assert.Contains("0x00090070", properties["Background"], StringComparison.Ordinal);
        Assert.StartsWith("placement 2, the Player1 entry with a default property", properties["Opens at"],
            StringComparison.Ordinal);
        Assert.Null(presentation.DescribeElement(7));
        var stale = new WorldEntry(LevelId, entry.Label, entry.Kind, entry.GroupId, entry.Capabilities, 9);
        await Assert.ThrowsAsync<ArgumentException>(async () => await source.LoadSceneAsync(stale, token));
        await Assert.ThrowsAsync<ArgumentException>(async () => await source.LoadMapAsync(stale, token));
    }

    /// <summary>
    ///     ⚑ The geometry's Background line follows the screen background the scene document declares: the frame
    ///     clear's summary for the S4 fixture level. ⛔ Near miss: the same scene over a document that declares none
    ///     (BMT's state before 2026-10-21) reads <see cref="BosLevelWorldInspection.NoBackground" />, so the panel
    ///     cannot claim a black clear the view does not draw.
    /// </summary>
    [Fact]
    public async Task Inspection_BackgroundLine_FollowsTheDocument()
    {
        using var install = CreateTree();
        await using var source = BosLevelWorldSource.Open(install.Root, 2);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        var entry = Entry(catalog, LevelId);
        var scene = await source.LoadSceneAsync(entry, token);
        Assert.NotNull(scene);
        var undeclared = scene with
        {
            Document = new WorldSceneDocument(scene.Document.Coordinates, scene.Document.WorldUp,
                scene.Document.Units, scene.Document.Bounds)
        };

        var declared = BackgroundLine(entry, scene);
        var none = BackgroundLine(entry, undeclared);

        Assert.Same(BosLevelClearBackground.Instance, scene.Document.ScreenBackground);
        Assert.Null(undeclared.Document.ScreenBackground);
        Assert.Equal(BosLevelClearBackground.Summary, declared);
        Assert.Equal(BosLevelWorldInspection.NoBackground, none);
    }

    /// <summary>
    ///     The source reads nothing when opened (a missing root is refused by name only), and a tree with no level directory
    ///     yields an empty catalog; disposal refuses later loads.
    /// </summary>
    [Fact]
    public async Task Source_OpensLazily_AndRefusesLoadsOnceDisposed()
    {
        var missing = Path.Combine(Path.GetTempPath(), "bmt-no-bos-" + Guid.NewGuid().ToString("N"));
        Assert.Throws<DirectoryNotFoundException>(() => BosLevelWorldSource.Open(missing));
        using var empty = new Install();
        await using var source = BosLevelWorldSource.Open(empty.Root, 4);
        var token = TestContext.Current.CancellationToken;

        var catalog = await source.LoadCatalogAsync(token);
        await source.DisposeAsync();

        Assert.Empty(catalog.Entries);
        Assert.Empty(catalog.Groups);
        await Assert.ThrowsAsync<ObjectDisposedException>(async () => await source.LoadCatalogAsync(token));
    }

    private static WorldEntry Entry(WorldCatalog catalog, string id)
    {
        Assert.True(catalog.TryGetEntry(id, out var entry), "the catalog lists " + id);
        return entry;
    }

    /// <summary>The Background line the Inspection panel shows for a scene's geometry.</summary>
    private static string BackgroundLine(WorldEntry entry, BosLevelWorldSceneResult scene)
    {
        var details = BosLevelWorldInspection.DescribeSceneElement(entry, scene, BosLevelWorldIds.GeometryElement);
        Assert.NotNull(details);
        return details.Properties.ToDictionary(static pair => pair.Key, static pair => pair.Value)["Background"];
    }
}
