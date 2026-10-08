using System.Numerics;
using BethesdaMultitool.Core.Worlds.Daggerfall;
using Slfx77.Multitool.Core.Maps;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Daggerfall;

/// <summary>
///     The dungeon scene documents of the synthetic install (<see cref="DaggerfallWorldTestData" />): the start rules, the
///     pose, the absent collision and motion, the bounds and the geometry's description, pinned against values worked out
///     by hand.
/// </summary>
public sealed class DaggerfallWorldSceneTests
{
    private const string HoldDungeon = "daggerfall/location/17/0/dungeon";

    /// <summary>
    ///     Test Hold opens at its start marker, object 2 of slot 0's block at block position (1,000, -64, 600): map point
    ///     (1,000, 1,448), height 64, so the eye stands at document (256,000, 16,384, 370,688) with no eye height added,
    ///     facing the map's top (-Z) with +Y up; no document collision and no motion options (the shared defaults apply).
    /// </summary>
    [Fact]
    public async Task Hold_OpensAtItsStartMarker()
    {
        var scene = await LoadAsync(DaggerfallWorldTestData.CreateInstall());

        Assert.Equal(DaggerfallDungeonStartKind.StartMarker, scene.Start.Kind);
        Assert.Equal(0, scene.Start.Slot);
        Assert.Equal(2, scene.Start.Ordinal);
        Assert.Equal(new MapPoint(1000, 1448), scene.Start.Position);
        Assert.Equal(64, scene.Start.Height);
        var pose = scene.Document.StartPose;
        Assert.NotNull(pose);
        Assert.Equal(new Vector3(256_000, 16_384, 370_688), pose.Position);
        Assert.Equal(-Vector3.UnitZ, pose.Forward);
        Assert.Null(scene.Document.Collision);
        Assert.Null(scene.Document.MotionOptions);
        Assert.Equal(Vector3.UnitY, scene.Document.WorldUp);
        Assert.Equal(Vector3.UnitY, scene.Document.MapPlaneNormal);
    }

    /// <summary>
    ///     Without a start marker in the start block, the scene opens at the start block's center, map (1,024, 1,024), at
    ///     block height 0: document (262,144, 0, 262,144); the map has no start marker.
    /// </summary>
    [Fact]
    public async Task WithoutAStartMarker_OpensAtTheStartBlocksCenter()
    {
        using var install = DaggerfallWorldTestData.CreateInstall(startMarker: false);
        await using var source = DaggerfallWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry(HoldDungeon, out var entry));

        var scene = await source.LoadSceneAsync(entry, token);
        var map = await source.LoadMapAsync(entry, token);

        Assert.NotNull(scene);
        Assert.NotNull(map);
        Assert.Equal(DaggerfallDungeonStartKind.BlockCenter, scene.Start.Kind);
        Assert.Equal(0, scene.Start.Slot);
        Assert.Equal(new Vector3(262_144, 0, 262_144), scene.Document.StartPose?.Position);
        Assert.Empty(map.Document.Layers.Single(static layer => layer.Id == DaggerfallDungeonMapBuilder.StartLayerId)
            .Markers);
        Assert.Contains("the center of slot 0's block", scene.Start.Describe(), StringComparison.Ordinal);
    }

    /// <summary>
    ///     The bounds hold every block square ((0, -2,048) to (4,096, 4,096) on the map) and every object (heights 0 to
    ///     100), widened by 1,024 block units: document (-262,144, -262,144, -786,432) to (1,310,720, 287,744, 1,310,720).
    /// </summary>
    [Fact]
    public async Task Bounds_HoldEveryBlockAndObject()
    {
        var scene = await LoadAsync(DaggerfallWorldTestData.CreateInstall());

        Assert.Equal(new Vector3(-262_144, -262_144, -786_432), scene.Document.Bounds.Minimum);
        Assert.Equal(new Vector3(1_310_720, 287_744, 1_310_720), scene.Document.Bounds.Maximum);
    }

    /// <summary>
    ///     The one geometry element is described by its record path, its resolved blocks (two of three) and its start; any
    ///     other identity, a map marker's included, has no scene description.
    /// </summary>
    [Fact]
    public async Task Geometry_IsDescribed_AndNothingElse()
    {
        using var install = DaggerfallWorldTestData.CreateInstall();
        await using var source = DaggerfallWorldDocumentSource.Open(install.Root, 4);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry(HoldDungeon, out var entry));

        var presentation = await source.LoadSceneAsync(entry, token);

        Assert.NotNull(presentation);
        Assert.Same(entry, presentation.Entry);
        var describe = presentation.DescribeElement;
        Assert.NotNull(describe);
        var details = describe(DaggerfallDungeonLegend.GeometryElement);
        Assert.NotNull(details);
        Assert.Equal("Dungeon: Test Hold", details.DisplayName);
        Assert.Contains(new KeyValuePair<string, string>("Dungeon record", "MAPS.BSA Daggerfall/Test Hold"),
            details.Properties);
        Assert.Contains(new KeyValuePair<string, string>("Blocks", "2 of 3 slots resolve in BLOCKS.BSA"),
            details.Properties);
        Assert.Contains(new KeyValuePair<string, string>("Opens at",
            "the start marker (TEXTURE.199 record 10, object 2 of slot 0's block)"), details.Properties);
        Assert.Null(describe(DaggerfallDungeonLegend.Element(DaggerfallDungeonLegend.StartMarker, 0, 2)));
    }

    private static async Task<DaggerfallDungeonSceneResult> LoadAsync(DaggerfallWorldTestData.Install install)
    {
        using (install)
        {
            await using var source = DaggerfallWorldSource.Open(install.Root);
            var token = TestContext.Current.CancellationToken;
            var catalog = await source.LoadCatalogAsync(token);
            Assert.True(catalog.TryGetEntry(HoldDungeon, out var entry));
            var scene = await source.LoadSceneAsync(entry, token);
            Assert.NotNull(scene);
            return scene;
        }
    }
}
