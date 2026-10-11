using System.Numerics;
using BethesdaMultitool.Core.Worlds.Redguard;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Redguard;

/// <summary>
///     The scene documents of the synthetic install: where each opens (the start rules, in order), the eye above the higher
///     of the start's own height and the terrain's engine ground, Cyrus's walk over the shown geometry with no document
///     collision, and the geometry element's description.
/// </summary>
public sealed class RedguardWorldSceneTests
{
    /// <summary>The walk's eye above the feet: RG.EXE's camera target, 116.6875 world units, in native units (x 256).</summary>
    private const float EyeHeight = 29_872f;

    /// <summary>
    ///     TEST under world 1 opens at WORLD.INI's start (MPMK slot 1, world (7872, -10, 55232)): its feet at 10 lie under the
    ///     engine ground there, 80, so the eye stands 80 x 256 = 20,480 plus the walk's eye height above the document origin,
    ///     at document (2,015,232, 50,352, -14,139,392), facing the map's top (native +z, document -Z). Under world 7, which
    ///     is not the start world, it opens at the first used marker, slot 0 (world (2752, -50, 60352)), whose feet at 50
    ///     stand above the ground, 40: eye 12,800 + 29,872 = 42,672.
    /// </summary>
    [Fact]
    public async Task Test_OpensAtTheRegistryStart_ElseTheFirstMarker()
    {
        using var install = RedguardWorldTestData.CreateInstall();
        await using var source = RedguardWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);

        var day = await source.LoadSceneAsync(Entry(catalog, "redguard/map/TEST"), token);
        var night = await source.LoadSceneAsync(Entry(catalog, "redguard/world/7"), token);

        Assert.NotNull(day);
        Assert.NotNull(night);
        Assert.Equal(RedguardWorldStartKind.RegistryStart, day.Start.Kind);
        Assert.Equal(1, day.Start.Ordinal);
        var pose = day.Document.StartPose;
        Assert.NotNull(pose);
        Assert.Equal(new Vector3(2_015_232f, 20_480f + EyeHeight, -14_139_392f), pose.Position);
        Assert.Equal(-Vector3.UnitZ, pose.Forward);

        Assert.Equal(RedguardWorldStartKind.Marker, night.Start.Kind);
        Assert.Equal(0, night.Start.Ordinal);
        var nightPose = night.Document.StartPose;
        Assert.NotNull(nightPose);
        Assert.Equal(new Vector3(704_512f, 12_800f + EyeHeight, -15_450_112f), nightPose.Position);
    }

    /// <summary>
    ///     Every map walks Cyrus on the shown geometry: no document collision on TEST (which has a terrain) or HALL (an
    ///     interior), so the presenter walks what it shows; both carry <see cref="RedguardWalkMotion" />'s options and body
    ///     (the eye 29,872, the camera target; a 24-unit radius, 6,144; the 50-unit step, 12,800; 11.3125 above the eye to
    ///     Cyrus's top at 128, 2,896), which the document resolves to that body. The terrain-only collision, RedguardTerrainCollision,
    ///     is the near miss: it would admit walk mode on the document and let the walker through every mesh. The reader's
    ///     units stay 1/20,480 m a unit.
    /// </summary>
    [Fact]
    public async Task Walk_IsCyrusOnTheShownGeometry()
    {
        using var install = RedguardWorldTestData.CreateInstall();
        await using var source = RedguardWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);

        var test = await source.LoadSceneAsync(Entry(catalog, "redguard/map/TEST"), token);
        var hall = await source.LoadSceneAsync(Entry(catalog, "redguard/map/HALL"), token);

        Assert.NotNull(test);
        Assert.NotNull(hall);
        foreach (var document in new[] { test.Document, hall.Document })
        {
            Assert.Null(document.Collision);
            Assert.False(document.CanWalk);
            Assert.Same(RedguardWalkMotion.Options, document.MotionOptions);
            Assert.Same(RedguardWalkMotion.Body, document.WalkBody);
            Assert.Same(RedguardWalkMotion.Body,
                document.ResolveWalkBody(WorldSceneCameraPlan.CreateMotionOptions(document, Vector3.UnitY)));
        }

        var body = RedguardWalkMotion.Body;
        Assert.Equal(EyeHeight, body.EyeHeight);
        Assert.Equal(6_144f, body.Radius);
        Assert.Equal(12_800f, body.MaximumStepHeight);
        Assert.Equal(2_896f, body.HeadClearance);
        Assert.Equal(20_480.0, test.Document.UnitsPerMeter, 6);
        Assert.Equal(EyeHeight, WorldSceneCameraPlan.CreateMotionOptions(test.Document, Vector3.UnitY).EyeHeight);
    }

    /// <summary>
    ///     HALL (world 5) has no used marker, so it opens at the first world entry naming world 5, MPOB row 1 at world
    ///     (32200, 12 up, 33200), not row 0 (world 2); LOOSE, unregistered and without markers or world entries, at its first
    ///     entry, ENTDOOR, row 0, at world (1000, 5 up, 2000). Neither has a terrain, so the feet are the row's own height.
    /// </summary>
    [Fact]
    public async Task Start_FallsBackToWorldEntries_ThenEntrances()
    {
        using var install = RedguardWorldTestData.CreateInstall();
        await using var source = RedguardWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);

        var hall = await source.LoadSceneAsync(Entry(catalog, "redguard/map/HALL"), token);
        var loose = await source.LoadLevelAsync("redguard/map/LOOSE", token);

        Assert.NotNull(hall);
        Assert.NotNull(loose);
        Assert.Equal(RedguardWorldStartKind.WorldEntry, hall.Start.Kind);
        Assert.Equal(1, hall.Start.Ordinal);
        Assert.Equal(new Vector3(32_200 * 256f, 12 * 256f + EyeHeight, -33_200 * 256f), hall.Document.StartPose!.Position);
        var start = RedguardWorldSceneBuilder.Start(loose);
        Assert.Equal(RedguardWorldStartKind.Entrance, start.Kind);
        Assert.Equal(0, start.Ordinal);
        Assert.Equal(1000.0, start.Position.X);
        Assert.Equal(65_536.0 - 2000, start.Position.Y);
        Assert.Equal(5.0, start.Height);
    }

    /// <summary>
    ///     The scene's bounds hold the terrain (document X 0 to 255 x 65,536, Z -16,777,216 to -65,536) and every placement,
    ///     widened by at least one cell; the geometry element is described with its map, terrain, the palette the reader
    ///     draws it through, the walk and where it opens, and a marker identity has no scene element.
    /// </summary>
    [Fact]
    public async Task Bounds_HoldTheTerrain_AndTheGeometryIsDescribed()
    {
        using var install = RedguardWorldTestData.CreateInstall();
        await using var documents = RedguardWorldDocumentSource.Open(install.Root, 1);
        var token = TestContext.Current.CancellationToken;
        var catalog = await documents.LoadCatalogAsync(token);
        var entry = Entry(catalog, "redguard/map/TEST");

        var scene = await documents.LoadSceneAsync(entry, token);

        Assert.NotNull(scene);
        var bounds = scene.Document.Bounds;
        Assert.True(bounds.Minimum.X <= -65_536 && bounds.Maximum.X >= 255 * 65_536 + 65_536);
        Assert.True(bounds.Minimum.Z <= -16_777_216 - 65_536 && bounds.Maximum.Z >= 0);
        var details = scene.DescribeElement!(RedguardWorldLegend.GeometryElement);
        Assert.NotNull(details);
        Assert.Equal("TEST", details.DisplayName);
        Assert.Contains(new KeyValuePair<string, string>("Map file", @"maps\TEST.RGM"), details.Properties);
        Assert.Contains(new KeyValuePair<string, string>("Terrain", "TEST.WLD"), details.Properties);
        Assert.Contains(new KeyValuePair<string, string>("Palette (3D)", "test.COL (world 1, the scene reader's plan)"),
            details.Properties);
        Assert.Contains(new KeyValuePair<string, string>("Walk", RedguardWalkMotion.Summary), details.Properties);
        Assert.Contains(new KeyValuePair<string, string>("Opens at", "MPMK slot 1 (WORLD.INI start_marker)"),
            details.Properties);
        Assert.Null(scene.DescribeElement!(RedguardWorldLegend.Element(RedguardWorldLegend.Static, 0)));
    }

    private static WorldEntry Entry(WorldCatalog catalog, string id)
    {
        Assert.True(catalog.TryGetEntry(id, out var entry), "the catalog lists " + id);
        return entry;
    }
}
