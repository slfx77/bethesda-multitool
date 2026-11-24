using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Modeling.Scene.Travels;
using BethesdaMultitool.Core.Worlds;
using BethesdaMultitool.Core.Worlds.Travels;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Travels;

/// <summary>
///     The Stormhold and Dawnstar world source over synthetic installs that hold the view pictures
///     (<see cref="TravelsSceneTestInstalls" />): every map entry offers its 3D scene, a scene stands where its rules
///     put it, its model is built once and closes the map's passages by the edge rule, and disposal refuses later
///     loads.
/// </summary>
/// <remarks>
///     <para>
///         <b>Map 2 of the two-arm graph</b> (<see cref="TravelsWorldTestData.TwoArmRows" />): north to map 3, south to
///         the hub, exit code 1 and return code 3, so its passages leave the north and the south edge at cell 17
///         (S2 4.2). Only those passages reach the map's border (Inferred: the generator's rooms lie within cells 3 to
///         31, S2 4.2). Past the south edge the hub's cells are read: Dawnstar continues into the town, (17, 35) is the
///         town's (9, 0) and (17, 36) its (9, 1), both open, and an open cell two past a town edge reads as a gate
///         (S5 1.2, 1.4; S4 1.4 rows 0 and 1); Stormhold clamps to the town's border row and has no gate (S5 3.1, 3.2).
///         Past the north edge map 3's open return passage is read in both games: a closing face.
///     </para>
/// </remarks>
public sealed class TravelsWorldSceneSourceTests
{
    private const string Layout = "travels/dungeons";

    // The start's slope below level, (78 - 36.028) / 267.3103, of the synthetic Stormhold art (top 9, wall 139, a 7,
    // b 29), over the camera's fitted lens (TRAVELS-3D D9).
    private const double StormholdSlope = 0.1570169;

    private const string CameraText =
        "32.5 degrees from top to bottom, a lens of 267.3 pixels a cell fitted from the eye 25 units inside the " +
        "start cell's back edge; the start turned 0.43 degrees left, so the game's faces center on x = 90 of its " +
        "176 view columns, and looking 8.9 degrees down, so the horizon falls on row 36.028 of the game's 156 view " +
        "rows (derived, bmt.travels.matched-camera/2)";

    /// <summary>
    ///     A pictured install, for either game as a JAR and as its unpacked directory: the layout entry stays 2D, every
    ///     map entry is 2D and 3D, the details carry no reason against 3D (map 2's is the plain detail, exactly), and the
    ///     registry's source offers scenes.
    /// </summary>
    /// <param name="dawnstar">Dawnstar, else Stormhold.</param>
    /// <param name="jar">The JAR, else the unpacked directory.</param>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task PicturedInstall_OffersAScenePerMap(bool dawnstar, bool jar)
    {
        using var install = Install(dawnstar, jar);
        var game = dawnstar ? BethesdaGame.Dawnstar : BethesdaGame.Stormhold;
        await using var source = ClassicWorldAdapters.TryOpen(GameProfiles.For(game), install.Root, 1);
        Assert.NotNull(source);
        var catalog = await source.LoadCatalogAsync(TestContext.Current.CancellationToken);

        Assert.True(source.OffersScenes);
        Assert.Equal(WorldCapabilities.Map2D, Entry(catalog, Layout).Capabilities);
        var maps = catalog.GetChildren(Layout);
        Assert.Equal(37, maps.Count);
        Assert.All(maps, static entry =>
            Assert.Equal(WorldCapabilities.Map2D | WorldCapabilities.Scene3D, entry.Capabilities));
        var record = dawnstar ? "DGEO 0x44080001" : "SGEO 0x40080001";
        Assert.Equal("map 2, 35 x 35 cells, slot (0, -1), onward north to 3, return south to 1, 1 step from the hub, " +
                     record, Entry(catalog, MapId(2)).Detail);
    }

    /// <summary>
    ///     Map 2's scene: three instances, map 2 first (its marker identity, key <c>travels/dungeon/2/open/5/0</c>,
    ///     at (0, 0, -5040)), then the maps beyond its two passages where the game's step enters them, map 3 north
    ///     (key <c>travels/dungeon/3/open/4/4</c>) at (0, 0, -10080) and the camp south
    ///     (<c>travels/dungeon/1/open/1/1</c>) at (1152, 0, 0), 8 cells north of the camp's layout place; map 3 is
    ///     now described, map 4 is not; the
    ///     start at the return doorway's cell (17, 34) facing north, world (0 + 144 x 17 + 72, 111.972,
    ///     -5040 + 144 x 34 + 72 + 47) = (2520, 111.972, -25), 25 units inside its south edge, looking north turned
    ///     0.43 degrees left and down by the slope 0.1570169; the Inspection panel names the start's rule, gives the
    ///     floor and ceiling as derived tiles of bmt.travels.background-unprojected/1, evened by /2, and the camera in
    ///     words (32.5
    ///     degrees, the 267.3-pixel lens, the turn, 8.9 degrees down, the horizon on row 36.028 of the synthetic art:
    ///     top 9, wall 139, a 7, b 29). The camp's scene starts
    ///     at the new game's cell (9, 10), world (1152 + 144 x 9 + 72, 111.972, 1152 + 144 x 10 + 72 + 47) =
    ///     (2520, 111.972, 2711). The layout entry has no scene. Controls that must fail: the committed middle-of-cell
    ///     places (Z -72 and 2664), a level forward and the committed "derived colors" row.
    /// </summary>
    [Fact]
    public async Task Scene_OfMap2_StandsAtItsReturnDoorway()
    {
        using var install = TravelsSceneTestInstalls.StormholdJar();
        await using var source = TravelsWorldDocumentSource.OpenStormhold(install.Root, 1);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);

        var scene = await source.LoadSceneAsync(Entry(catalog, MapId(2)), token);
        Assert.NotNull(scene);
        Assert.Equal(3, scene.Document.Instances.Count);
        var instance = scene.Document.Instances[0];
        Assert.Equal((1UL << 56) | 2, instance.Id);
        Assert.Equal("travels/dungeon/2/open/5/0", instance.ModelKey);
        Assert.Equal(Matrix4x4.CreateTranslation(0, 0, -5040), instance.Transform);
        var mapThree = scene.Document.Instances[1];
        Assert.Equal((1UL << 56) | 3, mapThree.Id);
        Assert.Equal("travels/dungeon/3/open/4/4", mapThree.ModelKey);
        Assert.Equal(Matrix4x4.CreateTranslation(0, 0, -10080), mapThree.Transform);
        var campInstance = scene.Document.Instances[2];
        Assert.Equal((1UL << 56) | 1, campInstance.Id);
        Assert.Equal("travels/dungeon/1/open/1/1", campInstance.ModelKey);
        Assert.Equal(Matrix4x4.CreateTranslation(1152, 0, 0), campInstance.Transform);
        AssertPose(scene.Document, 2520, -25);
        Assert.NotNull(scene.DescribeElement);
        var details = scene.DescribeElement(instance.Id);
        Assert.NotNull(details);
        Assert.Contains(new KeyValuePair<string, string>("Start",
            "cell (17, 34) facing north: the return doorway's cell on the south edge, facing north: where the game's " +
            "step across that edge puts a player arriving from the hub's side"), details.Properties);
        Assert.Contains(new KeyValuePair<string, string>("Floor and ceiling",
            "derived tiles (bmt.travels.background-unprojected/1, evened: " +
            "bmt.travels.background-unprojected-evened/2)"), details.Properties);
        Assert.Contains(new KeyValuePair<string, string>("Camera", CameraText), details.Properties);
        Assert.Null(scene.DescribeElement((1UL << 56) | 4));

        var camp = await source.LoadSceneAsync(Entry(catalog, MapId(1)), token);
        Assert.NotNull(camp);
        AssertPose(camp.Document, 2520, 2711);
        Assert.Null(await source.LoadSceneAsync(Entry(catalog, Layout), token));
    }

    /// <summary>
    ///     A scene's model key builds the map's model once (the same document again) in the Travels format; a key the
    ///     catalog holds as no 3D map gives none. Stormhold's map 2 closes its two passages with closing faces (the north
    ///     side of (17, 0), the south side of (17, 34)) and has no gate; Dawnstar's closes the north passage and has
    ///     exactly one gate, on the south side of (17, 34): corners (2592, 3, 5040), (2448, 3, 5040), (2448, 131, 5040),
    ///     (2592, 131, 5040), facing (0, 0, -1) into the cell, from the synthetic gate's Y 3 to 131 (see the type
    ///     remarks for why). Control that must fail: a Stormhold model with a gate, which the game cannot draw.
    /// </summary>
    [Fact]
    public async Task Model_IsBuiltOnceAndClosesItsPassages()
    {
        var token = TestContext.Current.CancellationToken;
        using var stormholdInstall = TravelsSceneTestInstalls.StormholdDirectory();
        await using var stormhold = TravelsWorldDocumentSource.OpenStormhold(stormholdInstall.Root, 1);
        var stormholdCatalog = await stormhold.LoadCatalogAsync(token);
        var stormholdScene = await stormhold.LoadSceneAsync(Entry(stormholdCatalog, MapId(2)), token);
        Assert.NotNull(stormholdScene);
        var content = stormholdScene.Document.Content;
        Assert.NotNull(content);

        var model = await content.LoadModelAsync("travels/dungeon/2", token);
        Assert.NotNull(model);
        Assert.Equal(TravelsSceneDocuments.FormatId, model.SourceFormat);
        Assert.Same(model, await content.LoadModelAsync("travels/dungeon/2", token));
        Assert.Null(await content.LoadModelAsync(Layout, token));
        Assert.Null(await content.LoadModelAsync("travels/dungeon/38", token));
        var stormholdWalls = model.Meshes[0].Primitives;
        Assert.DoesNotContain(stormholdWalls, static primitive => primitive.Name == "gates");
        var closings = Quads(Primitive(model, TravelsSceneDocuments.ClosingPrimitiveName));
        Assert.Equal(2, closings.Count);
        Assert.Equal(new Vector3(2448, 0, 0), closings[0].A);
        Assert.Equal(new Vector3(2592, 0, 0), closings[0].B);
        Assert.Equal(new Vector3(2592, 0, 5040), closings[1].A);
        Assert.Equal(new Vector3(2448, 0, 5040), closings[1].B);

        using var dawnstarInstall = TravelsSceneTestInstalls.DawnstarJar();
        await using var dawnstar = TravelsWorldDocumentSource.OpenDawnstar(dawnstarInstall.Root, 1);
        var dawnstarCatalog = await dawnstar.LoadCatalogAsync(token);
        var dawnstarScene = await dawnstar.LoadSceneAsync(Entry(dawnstarCatalog, MapId(2)), token);
        Assert.NotNull(dawnstarScene);
        var dawnstarContent = dawnstarScene.Document.Content;
        Assert.NotNull(dawnstarContent);
        var dawnstarModel = await dawnstarContent.LoadModelAsync("travels/dungeon/2", token);
        Assert.NotNull(dawnstarModel);

        var dawnstarClosing = Assert.Single(Quads(Primitive(dawnstarModel,
            TravelsSceneDocuments.ClosingPrimitiveName)));
        Assert.Equal(new Vector3(2448, 0, 0), dawnstarClosing.A);
        var gate = Assert.Single(Quads(Primitive(dawnstarModel, "gates")));
        Assert.Equal(new Vector3(2592, 3, 5040), gate.A);
        Assert.Equal(new Vector3(2448, 3, 5040), gate.B);
        Assert.Equal(new Vector3(2448, 131, 5040), gate.C);
        Assert.Equal(new Vector3(2592, 131, 5040), gate.D);
        Assert.Equal(-Vector3.UnitZ, gate.Normal);
    }

    /// <summary>
    ///     After disposal a scene load and a model load are refused (the catalog had offered both), the model load also
    ///     for map 3, whose model was built before; control: map 3's model loads before disposal.
    /// </summary>
    [Fact]
    public async Task Disposal_RefusesLaterSceneAndModelLoads()
    {
        var token = TestContext.Current.CancellationToken;
        using var install = TravelsSceneTestInstalls.StormholdJar();
        await using var source = TravelsWorldSource.Open(TravelsWorldGame.Stormhold, install.Root);
        var catalog = await source.LoadCatalogAsync(token);
        Assert.NotNull(await source.LoadModelAsync(MapId(3), token));

        await source.DisposeAsync();

        await Assert.ThrowsAsync<ObjectDisposedException>(async () =>
            await source.LoadSceneResultAsync(Entry(catalog, MapId(2)), token));
        await Assert.ThrowsAsync<ObjectDisposedException>(async () =>
            await source.LoadModelAsync(MapId(2), token));
        await Assert.ThrowsAsync<ObjectDisposedException>(async () =>
            await source.LoadModelAsync(MapId(3), token));
    }

    /// <summary>A pictured install of a game in one form.</summary>
    private static TravelsWorldTestData.Install Install(bool dawnstar, bool jar)
    {
        if (dawnstar)
        {
            return jar ? TravelsSceneTestInstalls.DawnstarJar() : TravelsSceneTestInstalls.DawnstarDirectory();
        }

        return jar ? TravelsSceneTestInstalls.StormholdJar() : TravelsSceneTestInstalls.StormholdDirectory();
    }

    private static string MapId(int id)
    {
        return "travels/dungeon/" + id.ToString(CultureInfo.InvariantCulture);
    }

    private static WorldEntry Entry(WorldCatalog catalog, string id)
    {
        Assert.True(catalog.TryGetEntry(id, out var entry), "the catalog lists " + id);
        return entry;
    }

    /// <summary>
    ///     The start pose's position (the eye 111.972 within 1e-3) and its forward direction: north turned 0.43
    ///     degrees left, its level part (-0.0074817, -0.9999720), sloping down by 0.1570169 (1e-6 each; literals
    ///     worked by hand, never the production turn).
    /// </summary>
    private static void AssertPose(WorldSceneDocument document, float x, float z)
    {
        var pose = document.StartPose;
        Assert.NotNull(pose);
        Assert.Equal(x, pose.Position.X);
        Assert.Equal(111.972, pose.Position.Y, 1e-3);
        Assert.Equal(z, pose.Position.Z);
        var forward = pose.Forward;
        var flat = MathF.Sqrt(forward.X * forward.X + forward.Z * forward.Z);
        Assert.Equal(-0.0074817, forward.X / flat, 1e-6);
        Assert.Equal(-0.9999720, forward.Z / flat, 1e-6);
        Assert.Equal(StormholdSlope, -forward.Y / flat, 1e-6);
    }

    /// <summary>The walls mesh's primitive of a name.</summary>
    private static ScenePrimitive Primitive(ModelDocument model, string name)
    {
        return Assert.Single(model.Meshes[0].Primitives, primitive => primitive.Name == name);
    }

    /// <summary>A primitive's quads: four vertices each, in a, b, c, d order, with the first vertex's normal.</summary>
    private static List<(Vector3 A, Vector3 B, Vector3 C, Vector3 D, Vector3 Normal)> Quads(ScenePrimitive primitive)
    {
        var vertices = primitive.Vertices;
        Assert.Equal(0, vertices.Count % 4);
        var quads = new List<(Vector3 A, Vector3 B, Vector3 C, Vector3 D, Vector3 Normal)>(vertices.Count / 4);
        for (var at = 0; at < vertices.Count; at += 4)
        {
            quads.Add((vertices[at].Position, vertices[at + 1].Position, vertices[at + 2].Position,
                vertices[at + 3].Position, vertices[at].Normal));
        }

        return quads;
    }
}
