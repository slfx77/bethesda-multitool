using System.Numerics;
using BethesdaMultitool.Core.Formats.Battlespire;
using BethesdaMultitool.Core.Modeling.Scene.Battlespire;
using BethesdaMultitool.Core.Worlds.Battlespire;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Battlespire;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Battlespire;

/// <summary>
///     The scene documents of the synthetic install: where each opens (GAME.EXE's LoadMap marker dropped onto the placed
///     geometry, else the fallback markers with the feet at the marker), the eye 72 above the feet, GAME.EXE's walk with no
///     document collision, the bounds, and the geometry element's description.
/// </summary>
public sealed class BattlespireWorldSceneTests
{
    /// <summary>
    ///     ONE opens at its first start marker, FLAD 1 at POSI (120, -40, 310), dropped onto BLOCK.3D's triangle at y -20 (the
    ///     block at (100, -20, 300) covers x 100..200, z 300..400, so the line at (120, 310) crosses it 20 below the marker):
    ///     feet at height 20, the eye 72 above, document (30,720, 23,552, -79,360), facing the map's top (native +z, document
    ///     -Z) with +Y up; the second START (FLAD 3) and the restart marker are not taken (the old eye at the marker would be
    ///     10,240 high). TWO has no start marker: it opens at its first restart (FLAD 1, (30, -6, 40)) although an rstart comes
    ///     first in the file, with the feet AT the marker (GAME.EXE's multiplayer spawn), the eye at 6 + 72 = 78: document
    ///     (7,680, 19,968, -10,240). OTHER opens at its bstart (FLAD 0, (5, -6, 7)): (1,280, 19,968, -1,792). DMXX has only a
    ///     user marker: no start pose, so the presenter frames the whole level.
    /// </summary>
    [Fact]
    public async Task Levels_OpenByTheStartRules_InOrder()
    {
        using var install = BattlespireWorldTestData.CreateInstall();
        await using var source = BattlespireWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);

        var one = await LoadAsync(source, catalog, "battlespire/level/ONE");
        var two = await LoadAsync(source, catalog, "battlespire/level/TWO");
        var other = await LoadAsync(source, catalog, "battlespire/level/OTHER");
        var loose = await LoadAsync(source, catalog, "battlespire/level/DMXX");

        Assert.Equal(BattlespireWorldStartKind.Start, one.Start.Kind);
        Assert.Equal(1, one.Start.FlatOrdinal);
        Assert.Equal(40d, one.Start.Height);
        Assert.Equal(20d, one.Start.FeetHeight);
        Assert.Equal(new BattlespireStartDropResult(-20, -20d, 1), one.Start.Drop);
        var pose = one.Document.StartPose;
        Assert.NotNull(pose);
        Assert.Equal(new Vector3(30_720, 23_552, -79_360), pose.Position);
        Assert.Equal(-Vector3.UnitZ, pose.Forward);
        Assert.Equal(Vector3.UnitY, pose.Up);

        Assert.Equal(BattlespireWorldStartKind.Restart, two.Start.Kind);
        Assert.Equal(1, two.Start.FlatOrdinal);
        Assert.Null(two.Start.Drop);
        Assert.Equal(new Vector3(7_680, 19_968, -10_240), two.Document.StartPose?.Position);

        Assert.Equal(BattlespireWorldStartKind.Bstart, other.Start.Kind);
        Assert.Equal(0, other.Start.FlatOrdinal);
        Assert.Equal(new Vector3(1_280, 19_968, -1_792), other.Document.StartPose?.Position);

        Assert.Equal(BattlespireWorldStartKind.Overview, loose.Start.Kind);
        Assert.Null(loose.Document.StartPose);
        Assert.Equal("an overview of the whole level (it has no start, restart, rstart or bstart marker)",
            loose.Start.Describe());
    }

    /// <summary>
    ///     A STRU record of kind 0x65 holding 0 on a user marker loaded after the first start marker moves the start there
    ///     (retail L5): the level's start is that FLAD (ordinal 2), named by the record; dropped onto a floor 63 below it, the
    ///     feet stand at height -40 and the eye at 32. The first start marker (ordinal 0, at map (900, -900)) is the near
    ///     miss. Without a drop (the geometry unread) the feet stay at the marker.
    /// </summary>
    [Fact]
    public void RecordedMarker_IsTheStart_OverTheFirstStartMarker()
    {
        var level = Level(new Bs6TestLevelBuilder()
            .AddFlat(1, "start", (900, -40, 900))
            .AddFlat(2, "torch", (5, -5, 5))
            .AddFlatWithStruct(3, "user", (300, -23, 300), Bs6StartMarker.RecordKind, Bs6TestLevelBuilder.Value(0)));
        var floor = BattlespireStartDrop.Drop(
            [(new Vector3(200, 40, 200), new Vector3(500, 40, 200), new Vector3(200, 40, 500))],
            new Bs6Vector(300, -23, 300));

        var start = BattlespireWorldSceneBuilder.Start(level, floor);
        var unread = BattlespireWorldSceneBuilder.Start(level, null);

        Assert.Equal(BattlespireWorldStartKind.Record, start.Kind);
        Assert.Equal(2, start.FlatOrdinal);
        Assert.Equal(new MapPoint(300, -300), start.Position);
        Assert.Equal(0, start.RecordValue);
        Assert.Equal(23d, start.Height);
        Assert.Equal(-40d, start.FeetHeight);
        Assert.Equal(new Vector3(76_800, 8_192, -76_800), BattlespireWorldSceneBuilder.StartPose(start)?.Position);
        Assert.Equal(23d, unread.FeetHeight);
        Assert.Null(unread.Drop);
        Assert.StartsWith("FLAD 2, named by a STRU record of kind 0x65 (value 0), which GAME.EXE's loader stores at " +
                          "[0x3C338C] over the first start marker; the feet 63 below it at height -40",
            start.Describe(), StringComparison.Ordinal);
        Assert.EndsWith("the feet at the marker (the level's geometry did not read, so it was not dropped), the eye 72 above",
            unread.Describe(), StringComparison.Ordinal);
    }

    /// <summary>
    ///     A Battlespire scene carries GAME.EXE's walk: no document collision (the presenter walks the shown geometry), the
    ///     options and body of <see cref="BattlespireWalkMotion" /> in the reader's native units (the eye 18,432, 72 world
    ///     units, where the shared default at the reader's 2^-14 m a unit would be about 26,218), which the document
    ///     resolves to that body. Its bounds are every position widened by 512 world units (131,072 native): ONE's positions
    ///     span document (12,800, 0, -230,400) to (230,400, 12,800, -12,800).
    /// </summary>
    [Fact]
    public async Task Scene_CarriesGameExesWalk_AtTheReadersUnits()
    {
        using var install = BattlespireWorldTestData.CreateInstall();
        await using var source = BattlespireWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);

        var one = await LoadAsync(source, catalog, "battlespire/level/ONE");

        var document = one.Document;
        Assert.Null(document.Collision);
        Assert.Same(BattlespireWalkMotion.Options, document.MotionOptions);
        Assert.Same(BattlespireWalkMotion.Body, document.WalkBody);
        Assert.Same(BattlespireWalkMotion.Body, document.ResolveWalkBody(
            WorldSceneCameraPlan.CreateMotionOptions(document, document.WorldUp)));
        Assert.Same(Bs6SceneUnits.Units, document.Units);
        Assert.Equal(Math.Pow(2, -14), document.Units.MetersPerUnit, 12);
        Assert.Equal(18_432f, WorldSceneCameraPlan.CreateMotionOptions(document, document.WorldUp).EyeHeight);
        Assert.Equal(new Vector3(-118_272, -131_072, -361_472), document.Bounds.Minimum);
        Assert.Equal(new Vector3(361_472, 143_872, 118_272), document.Bounds.Maximum);
    }

    /// <summary>
    ///     The scene's one element describes the level: its source, how many placements index the mesh list, its drawn flats
    ///     and markers, its lights, the walk and where the scene opened; any other identity has no description.
    /// </summary>
    [Fact]
    public async Task Geometry_DescribesTheLevel()
    {
        using var install = BattlespireWorldTestData.CreateInstall();
        await using var documents = BattlespireWorldDocumentSource.Open(install.Root, 1);
        var token = TestContext.Current.CancellationToken;
        var catalog = await documents.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry("battlespire/level/ONE", out var entry));

        var scene = await documents.LoadSceneAsync(entry, token);

        Assert.NotNull(scene);
        var describe = scene.DescribeElement;
        Assert.NotNull(describe);
        var details = describe(BattlespireWorldLegend.GeometryElement);
        Assert.NotNull(details);
        Assert.Equal("Lv1 The First Hall", details.DisplayName);
        Assert.Contains(Property("Category", BattlespireWorldInspection.GeometryCategory), details.Properties);
        Assert.Contains(Property("Level", "ONE.BS6 in BS6.BSA (entry 0)"), details.Properties);
        Assert.Contains(Property("Placements (OBJD)", "2 of 3 index the 2-name mesh list"), details.Properties);
        Assert.Contains(Property("Flats (FLAD)", "1 drawn as billboards, 4 markers never drawn"), details.Properties);
        Assert.Contains(Property("Lights (LITD)", "1, kept as native rows, not drawn"), details.Properties);
        Assert.Contains(Property("Walk", BattlespireWalkMotion.Summary), details.Properties);
        Assert.Contains(Property("Opens at",
                "FLAD 1, the first start marker (GAME.EXE's loader keeps the first at [0x3C338C]); the feet 20 below it at " +
                "height 20, on the topmost placed surface from 64 above to 1,024 below it (GAME.EXE's start drop, " +
                "sub_2ba21), the eye 72 above"),
            details.Properties);
        Assert.Null(describe(BattlespireWorldLegend.Element(BattlespireWorldLegend.Placement, 0)));
    }

    private static async Task<BattlespireWorldSceneResult> LoadAsync(BattlespireWorldSource source,
        WorldCatalog catalog, string entryId)
    {
        Assert.True(catalog.TryGetEntry(entryId, out var entry), "the catalog lists " + entryId);
        var scene = await source.LoadSceneAsync(entry, TestContext.Current.CancellationToken);
        Assert.NotNull(scene);
        return scene;
    }

    private static BattlespireWorldLevel Level(Bs6TestLevelBuilder builder)
    {
        var bytes = builder.Build();
        return BattlespireWorldLevel.Load(BattlespireWorldLevelSummary.Read("battlespire/level/TEST", "TEST.BS6",
            BattlespireLevelOrigin.Loose, -1, 0, bytes));
    }

    private static KeyValuePair<string, string> Property(string name, string value)
    {
        return new KeyValuePair<string, string>(name, value);
    }
}
