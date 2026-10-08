using System.Numerics;
using BethesdaMultitool.Core.Modeling.Scene.Battlespire;
using BethesdaMultitool.Core.Worlds.Battlespire;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Battlespire;

/// <summary>
///     The scene documents of the synthetic install: where each opens (the start rules, in order), the eye at the marker's
///     own POSI, no document collision and the shared motion defaults, the bounds, and the geometry element's description.
/// </summary>
public sealed class BattlespireWorldSceneTests
{
    /// <summary>
    ///     ONE opens at its first start marker, FLAD 1 at POSI (120, -40, 310): document (30,720, 10,240, -79,360), the eye
    ///     at the POSI itself, facing the map's top (native +z, document -Z) with +Y up; the second START (FLAD 3) and the
    ///     restart marker are not taken. TWO has no start marker: it opens at its first restart (FLAD 1, (30, -6, 40):
    ///     document (7,680, 1,536, -10,240)) although an rstart comes first in the file. OTHER opens at its bstart (FLAD 0,
    ///     (5, -6, 7): document (1,280, 1,536, -1,792)). DMXX has only a user marker: no start pose, so the presenter frames
    ///     the whole level.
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
        var pose = one.Document.StartPose;
        Assert.NotNull(pose);
        Assert.Equal(new Vector3(30_720, 10_240, -79_360), pose.Position);
        Assert.Equal(-Vector3.UnitZ, pose.Forward);
        Assert.Equal(Vector3.UnitY, pose.Up);

        Assert.Equal(BattlespireWorldStartKind.Restart, two.Start.Kind);
        Assert.Equal(1, two.Start.FlatOrdinal);
        Assert.Equal(new Vector3(7_680, 1_536, -10_240), two.Document.StartPose?.Position);

        Assert.Equal(BattlespireWorldStartKind.Bstart, other.Start.Kind);
        Assert.Equal(0, other.Start.FlatOrdinal);
        Assert.Equal(new Vector3(1_280, 1_536, -1_792), other.Document.StartPose?.Position);

        Assert.Equal(BattlespireWorldStartKind.Overview, loose.Start.Kind);
        Assert.Null(loose.Document.StartPose);
        Assert.Equal("an overview of the whole level (it has no start, restart, rstart or bstart marker)",
            loose.Start.Describe());
    }

    /// <summary>
    ///     A Battlespire scene has no document collision (the presenter walks on the shown geometry) and no motion options,
    ///     so the shared defaults apply at the reader's units: 2^-14 m a native unit, so the World tab's 112-unit eye
    ///     (1.6 m) is about 26,218 native units, 102.4 world units. Its bounds are every position widened by 512 world units
    ///     (131,072 native): ONE's positions span document (12,800, 0, -230,400) to (230,400, 12,800, -12,800).
    /// </summary>
    [Fact]
    public async Task Scene_WalksTheShownGeometry_AtTheReadersUnits()
    {
        using var install = BattlespireWorldTestData.CreateInstall();
        await using var source = BattlespireWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);

        var one = await LoadAsync(source, catalog, "battlespire/level/ONE");

        var document = one.Document;
        Assert.Null(document.Collision);
        Assert.Null(document.MotionOptions);
        Assert.Same(Bs6SceneUnits.Units, document.Units);
        Assert.Equal(Math.Pow(2, -14), document.Units.MetersPerUnit, 12);
        Assert.InRange(WorldSceneCameraPlan.CreateMotionOptions(document, document.WorldUp).EyeHeight, 26_200f,
            26_240f);
        Assert.Equal(new Vector3(-118_272, -131_072, -361_472), document.Bounds.Minimum);
        Assert.Equal(new Vector3(361_472, 143_872, 118_272), document.Bounds.Maximum);
    }

    /// <summary>
    ///     The scene's one element describes the level: its source, how many placements index the mesh list, its drawn flats
    ///     and markers, its lights and where the scene opened; any other identity has no description.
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
        Assert.Contains(Property("Opens at",
                "FLAD 1, the first start marker (GAME.EXE's loader keeps the first at [0x3C338C])"),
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

    private static KeyValuePair<string, string> Property(string name, string value)
    {
        return new KeyValuePair<string, string>(name, value);
    }
}
