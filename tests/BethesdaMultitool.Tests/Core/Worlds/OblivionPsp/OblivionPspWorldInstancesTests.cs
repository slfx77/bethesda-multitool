using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Modeling.Scene;
using BethesdaMultitool.Core.Worlds;
using BethesdaMultitool.Core.Worlds.OblivionPsp;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Worlds;
using Xunit;
using static BethesdaMultitool.Tests.Core.Worlds.OblivionPsp.OblivionPspPlacedObjectsTestData;

namespace BethesdaMultitool.Tests.Core.Worlds.OblivionPsp;

/// <summary>
///     The split scene (psp-map-and-picking design R1 to R4; docs/formats/oblivion-psp-zone-instances-20261028.md) over the
///     synthetic zones of <see cref="OblivionPspPlacedObjectsTestData" /> (Props: entities 2 to 7 placed at placement
///     indices 0 to 5; Lamp) and <see cref="OblivionPspWorldInstancesTestData" /> (Twins, Dome, Shelf): instance 0 and one
///     instance per drawn placement with its marker's identity, the shared and own model keys, the parts' layer sets, the
///     equivalence with the whole-zone document, the routing of keys, the placement Inspection, the marker headings, the
///     ceilings membership, the framing scene and the new failure mode of a scene load.
/// </summary>
public sealed class OblivionPspWorldInstancesTests
{
    private static readonly string EditorSet = SceneLayerKinds.LayerId(SceneLayerKinds.Editor);
    private static readonly string CeilingsSet = SceneLayerKinds.LayerId(SceneLayerKinds.Ceilings);
    private static readonly int[] PropsOrdinals = [2, 3, 4, 5, 6, 7];
    private static readonly string[] TwinsKeys = ["oblivion-psp/zone/twins/entity/4", "oblivion-psp/zone/twins/entity/5"];
    private static readonly bool[] DomeCeilings = [true, false, false];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>
    ///     Props places 7 instances: instance 0 the world part (GeometryElement, key <c>.../props/world</c>, the identity),
    ///     then entities 2 to 7 in entity order, each carrying its entity marker's identity and its placement E (the chest's
    ///     <see cref="OblivionPspPlacedObjectsTestData.ChestPlacement" />). Near miss: identities from the placement index
    ///     (Element(0) to Element(5)) name entity 0 (the CZone) and 1 (the spawner) for the first two, which carry no
    ///     placement, so they meet the wrong markers.
    /// </summary>
    [Fact]
    public async Task Props_PlacesOneInstancePerDrawnPlacement()
    {
        using var install = CreateInstall();
        await using var source = OblivionPspWorldSource.Open(install.Root);
        var entry = await Entry(source, "props");

        var scene = await source.LoadSceneAsync(entry, Token);

        Assert.NotNull(scene);
        var instances = scene.Document.Instances;
        Assert.Equal(7, instances.Count);
        Assert.Equal((OblivionPspWorldLegend.GeometryElement, "oblivion-psp/zone/props/world", Matrix4x4.Identity),
            (instances[0].Id, instances[0].ModelKey, instances[0].Transform));
        Assert.Equal(PropsOrdinals.Select(OblivionPspWorldLegend.Element), instances.Skip(1).Select(static i => i.Id));
        Assert.Equal(ChestPlacement, instances[1].Transform);
        Assert.All(instances, static instance => Assert.Equal(WorldElementStates.None, instance.Flags));
        var markers = OblivionPspWorldMarkers.Build(scene.Zone);
        var markerIds = markers.Entities.Concat(markers.Links).Select(static marker => marker.Id).ToHashSet();
        Assert.All(instances.Skip(1), instance => Assert.Contains(instance.Id, markerIds));

        // Near miss: index-keyed identities.
        var byIndex = scene.Instances.Select(static instance => OblivionPspWorldLegend.Element(instance.PlacementIndex))
            .ToArray();
        Assert.NotEqual(instances.Skip(1).Select(static i => i.Id), byIndex);
        Assert.Equal(OblivionPspWorldLegend.Element(0), byIndex[0]);
    }

    /// <summary>
    ///     The unlit placements share a document by resource and hidden state: chest (2), door (4, whose command 4 its
    ///     reader ignores) and both (7, its first CLUMP the crate) the crate's, stash (3) the crate's hidden one, torch (5)
    ///     the effect's, dark (6) the effect's hidden one: 5 distinct keys with the world. Near miss: a key per GUID alone
    ///     merges stash with chest, so the stash would be drawn by a document whose editor set is empty.
    /// </summary>
    [Fact]
    public async Task Props_SharesUnlitModelsByResourceAndHiddenState()
    {
        using var install = CreateInstall();
        await using var source = OblivionPspWorldSource.Open(install.Root);
        var entry = await Entry(source, "props");
        var scene = await source.LoadSceneAsync(entry, Token);
        Assert.NotNull(scene);

        var keys = scene.Document.Instances.Skip(1).Select(static instance => instance.ModelKey).ToArray();

        var crate = "oblivion-psp/zone/props/model/" + CrateGuid.ToString("N", CultureInfo.InvariantCulture);
        var fx = "oblivion-psp/zone/props/model/" + FxGuid.ToString("N", CultureInfo.InvariantCulture);
        Assert.Equal(new[] { crate, crate + "/hidden", crate, fx, fx + "/hidden", crate }, keys);
        Assert.Equal(5, scene.Document.Instances.Select(static instance => instance.ModelKey).Distinct().Count());
        Assert.All(keys, static key => Assert.True(OblivionPspWorldIds.TryParsePart(key, out var zone) && zone == "props"));

        // Near miss: one key per GUID.
        var perGuid = scene.Instances.Select(static instance => instance.ModelKey.Replace("/hidden", string.Empty,
            StringComparison.Ordinal)).Distinct().Count();
        Assert.Equal(2, perGuid);
        var parts = await source.LoadPartsAsync(entry, Token);
        Assert.NotNull(parts);
        Assert.Equal(4, parts.PlacementDocumentCount);
    }

    /// <summary>
    ///     A hidden placement's part puts every node in the default-off <c>scene.editor</c> set (the stash's root and its
    ///     atomic); the chest's part puts none; no instance is flagged Disabled (owner call 7.3: hidden placements stay
    ///     toggle-able in Layers, which Disabled would prevent by dropping them from the plan).
    /// </summary>
    [Fact]
    public async Task Props_HiddenPartPutsEveryNodeInEditor()
    {
        using var install = CreateInstall();
        await using var source = OblivionPspWorldSource.Open(install.Root);
        var entry = await Entry(source, "props");
        var parts = await source.LoadPartsAsync(entry, Token);
        Assert.NotNull(parts);

        Assert.True(parts.TryGetModel(parts.Instances[1].ModelKey, out var stash));
        Assert.True(parts.TryGetModel(parts.Instances[0].ModelKey, out var chest));

        Assert.Equal(Enumerable.Range(0, stash.Nodes.Count), Members(stash, EditorSet));
        Assert.Equal(2, stash.Nodes.Count);
        Assert.Empty(Members(chest, EditorSet));
        Assert.True(parts.Instances[1].Hidden);
        Assert.Contains("system command 4", Property(parts.Instances[1].Properties, "Hidden at load"),
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     A lit placement owns its document (<c>.../entity/ORDINAL</c>), an unlit one shares: Lamp's lamp (4) and plain (5).
    ///     Control (design review S-3): Twins places the lit lamp twice, at <see cref="LampPlacement" /> (normals turned to
    ///     world -Z, toward the light) and a quarter turn from it (normals +Y, at right angles to the light); the two
    ///     parts' vertex colors DIFFER although their resource is one, so sharing a lit model would draw one of them wrong.
    ///     The colors come from the atomic's world as read, never from the part's root, which is the identity in both.
    /// </summary>
    [Fact]
    public async Task Lit_PlacementOwnsItsModel()
    {
        using var install = CreateInstall();
        await using var source = OblivionPspWorldSource.Open(install.Root);
        var lamp = await source.LoadSceneAsync(await Entry(source, "lamp"), Token);
        Assert.NotNull(lamp);
        Assert.Equal("oblivion-psp/zone/lamp/entity/4", lamp.Document.Instances[1].ModelKey);
        Assert.StartsWith("oblivion-psp/zone/lamp/model/", lamp.Document.Instances[2].ModelKey, StringComparison.Ordinal);

        using var twinsInstall = OblivionPspWorldInstancesTestData.CreateInstall();
        await using var twinsSource = OblivionPspWorldSource.Open(twinsInstall.Root);
        var parts = await twinsSource.LoadPartsAsync(await Entry(twinsSource, "twins"), Token);
        Assert.NotNull(parts);
        Assert.Equal(TwinsKeys, parts.Instances.Select(static instance => instance.ModelKey));
        Assert.True(parts.TryGetModel(parts.Instances[0].ModelKey, out var lit));
        Assert.True(parts.TryGetModel(parts.Instances[1].ModelKey, out var turned));
        Assert.Equal(Matrix4x4.Identity, lit.Nodes[0].LocalTransform);
        Assert.Equal(Matrix4x4.Identity, turned.Nodes[0].LocalTransform);
        var litColor = lit.Meshes[0].Primitives[0].Vertices[0].Color;
        var turnedColor = turned.Meshes[0].Primitives[0].Vertices[0].Color;
        Assert.NotEqual(litColor, turnedColor);
        Assert.True(litColor.X > turnedColor.X, "the lamp facing the light is brighter");
    }

    /// <summary>
    ///     The equivalence control: for every meshed node of the whole-zone document, the split (part root at the
    ///     identity, instance E) composes the same world matrix (1e-6) and the same vertex stream (positions, colors, texture
    ///     coordinates exact) with an equal material. Near miss computed here: a part whose root kept E would apply E twice,
    ///     moving the chest's vertex 0 off (3, 0, 0).
    /// </summary>
    [Fact]
    public async Task Props_SplitComposesToTheWholeDocument()
    {
        using var install = CreateInstall();
        await using var source = OblivionPspWorldSource.Open(install.Root);
        var entry = await Entry(source, "props");
        var whole = await source.LoadModelAsync("oblivion-psp/zone/props", Token);
        var parts = await source.LoadPartsAsync(entry, Token);
        Assert.NotNull(whole);
        Assert.NotNull(parts);

        var secondPasses = new List<string>();
        var compared = AssertSplitEqualsWhole(whole, parts, secondPasses);

        Assert.Equal(6, compared);
        Assert.Empty(secondPasses);
        var chest = parts.Instances[0];
        Assert.True(parts.TryGetModel(chest.ModelKey, out var part));
        var atomic = part.Nodes[part.Nodes[0].Children[0]];
        var vertex = part.Meshes[atomic.MeshIndex!.Value].Primitives[0].Vertices[0].Position;
        var placed = Vector3.Transform(vertex, atomic.LocalTransform * chest.Transform);
        Assert.Equal(new Vector3(3, 0, 0), placed);
        var twice = Vector3.Transform(vertex, atomic.LocalTransform * chest.Transform * chest.Transform);
        Assert.NotEqual(new Vector3(3, 0, 0), twice);
    }

    /// <summary>
    ///     The world part holds node 0 (the world) and the sky dome root, sky-presented with its one child; its diagnostics
    ///     are the whole-zone document's, codes and texts in order; its native rows are the world's plus the placed
    ///     objects' node-free summary (design review S-2), never the placement or atomic pages. Near miss: a world part with
    ///     only the world's own diagnostics loses the hidden-at-load information line.
    /// </summary>
    [Fact]
    public async Task Props_WorldPartHoldsWorldAndSky()
    {
        using var install = CreateInstall();
        await using var source = OblivionPspWorldSource.Open(install.Root);
        var entry = await Entry(source, "props");
        var whole = await source.LoadModelAsync("oblivion-psp/zone/props", Token);
        var world = await source.LoadModelAsync("oblivion-psp/zone/props/world", Token);
        Assert.NotNull(whole);
        Assert.NotNull(world);

        var roots = world.Scenes[world.DefaultSceneIndex].RootNodeIndices;
        Assert.Equal(2, roots.Count);
        Assert.Equal(OblivionPspWorldModelBuilder.WorldNode, roots[0]);
        var dome = world.Nodes[roots[1]];
        Assert.True(dome.Presentation?.IsSky);
        Assert.Single(dome.Children);
        Assert.Equal(Texts(whole.Diagnostics), Texts(world.Diagnostics));
        Assert.Contains(world.Diagnostics, static d => d.Code == OblivionPspPlacedObjectModel.HiddenCode);
        var worldOnly = OblivionPspWorldModelParts.WorldDiagnostics(world);
        Assert.NotEqual(Texts(world.Diagnostics), Texts(worldOnly));
        Assert.DoesNotContain(worldOnly, static d => d.Code == OblivionPspPlacedObjectModel.HiddenCode);
        Assert.Contains(world.NativeStates, static row => row.Kind == OblivionPspPlacedObjectNativeState.ObjectsKind);
        Assert.DoesNotContain(world.NativeStates,
            static row => row.Kind == OblivionPspPlacedObjectNativeState.PlacementsKind);
        Assert.Contains(whole.NativeStates, static row => row.Kind == OblivionPspPlacedObjectNativeState.PlacementsKind);
        Assert.Equal(whole.SourceIdentity, world.SourceIdentity);
    }

    /// <summary>
    ///     Keys route: the bare zone key is the whole-zone document (Props' roots unchanged); the part keys answer from the
    ///     parts; an ordinal that places nothing, another resource's model key and a key with a trailing segment answer
    ///     null; <see cref="OblivionPspWorldIds.TryParseZone" /> still refuses every part key and
    ///     <see cref="OblivionPspWorldIds.TryParsePart" /> the bare key.
    /// </summary>
    [Fact]
    public async Task LoadModelAsync_RoutesKeys()
    {
        using var install = CreateInstall();
        await using var source = OblivionPspWorldSource.Open(install.Root);
        await Entry(source, "props");
        var lampKey = OblivionPspWorldIds.Model("Props", LampGuid, false, false);

        var whole = await source.LoadModelAsync("oblivion-psp/zone/props", Token);

        Assert.NotNull(whole);
        Assert.Equal(8, whole.Scenes[whole.DefaultSceneIndex].RootNodeIndices.Count);
        Assert.Null(await source.LoadModelAsync("oblivion-psp/zone/props/entity/99", Token));
        Assert.Null(await source.LoadModelAsync(lampKey, Token));
        Assert.Null(await source.LoadModelAsync("oblivion-psp/zone/props/world/x", Token));
        Assert.NotNull(await source.LoadModelAsync("oblivion-psp/zone/props/world", Token));
        foreach (var part in new[]
                 {
                     "oblivion-psp/zone/props/world", "oblivion-psp/zone/props/entity/4", lampKey,
                     lampKey + "/hidden/ceiling"
                 })
        {
            Assert.False(OblivionPspWorldIds.TryParseZone(part, out _));
            Assert.True(OblivionPspWorldIds.TryParsePart(part, out var zone));
            Assert.Equal("props", zone);
        }

        Assert.False(OblivionPspWorldIds.TryParsePart("oblivion-psp/zone/props", out _));
        Assert.False(OblivionPspWorldIds.TryParsePart("oblivion-psp/zone/props/entity/04", out _));
        Assert.False(OblivionPspWorldIds.TryParsePart(lampKey + "/ceiling/hidden", out _));
        Assert.False(OblivionPspWorldIds.TryParsePart(lampKey.ToUpperInvariant(), out _));
    }

    /// <summary>
    ///     The 3D element of a placement describes it: Element(2) is the chest (its label, class, model, "Hidden at load: no",
    ///     its atomics, its model key); Element(3) names the stash's command 4; Element(8), the AreaTriggerBox (data only),
    ///     and Element(0), the CZone, place no instance and answer null; the world element is unchanged. A marker of a
    ///     placement shows the same block. Near miss: a description keyed by placement index would title Element(0) with
    ///     the chest.
    /// </summary>
    [Fact]
    public async Task DescribeSceneElement_DescribesAPlacement()
    {
        using var install = CreateInstall();
        await using var documents = OblivionPspWorldDocumentSource.Open(install.Root, 0);
        var catalog = await documents.LoadCatalogAsync(Token);
        Assert.True(catalog.TryGetEntry("oblivion-psp/zone/props", out var entry));
        var scene = await documents.LoadSceneAsync(entry, Token);
        var map = await documents.LoadMapAsync(entry, Token);
        Assert.NotNull(scene);
        Assert.NotNull(map);

        var chest = scene.DescribeElement!(OblivionPspWorldLegend.Element(2));
        var stash = scene.DescribeElement!(OblivionPspWorldLegend.Element(3));

        Assert.NotNull(chest);
        Assert.Equal("CContainerBehaviour 'chest' 2", chest.DisplayName);
        Assert.Equal("CContainerBehaviour", Property(chest.Properties, "Class"));
        Assert.StartsWith("rwID_CLUMP", Property(chest.Properties, "Model"), StringComparison.Ordinal);
        Assert.Equal("no", Property(chest.Properties, "Hidden at load"));
        Assert.StartsWith("1 drawn", Property(chest.Properties, "Atomics"), StringComparison.Ordinal);
        Assert.Contains("/model/", Property(chest.Properties, "Model key"), StringComparison.Ordinal);
        Assert.Equal("0 degrees from map +X toward +Y (the matrix's at row, the model's +Z; that it is the front is " +
                     "Assumed)", Property(chest.Properties, "Heading"));
        Assert.NotNull(stash);
        Assert.Contains("system command 4", Property(stash.Properties, "Hidden at load"), StringComparison.Ordinal);
        Assert.Null(scene.DescribeElement!(OblivionPspWorldLegend.Element(8)));
        Assert.Null(scene.DescribeElement!(OblivionPspWorldLegend.Element(0)));
        Assert.Equal("Props", scene.DescribeElement!(OblivionPspWorldLegend.GeometryElement)?.DisplayName);

        var marker = map.Document.Layers.SelectMany(static layer => layer.Markers)
            .Single(static candidate => candidate.Id == OblivionPspWorldLegend.Element(2));
        var described = OblivionPspWorldInspection.DescribeMarker(documents.Source.CatalogResult!.Zones["props"],
            documents.Source.CatalogResult, map.Document, marker,
            (await documents.Source.LoadMapAsync(entry, Token))!.Placements);
        Assert.Equal(Property(chest.Properties, "Model key"), Property(described.Properties, "Model key"));
    }

    /// <summary>
    ///     A marker's heading is atan2(at.Z, at.X): the chest's at (1, 0, 0) gives 0, (0, 0, 1) +pi/2, (0, 0, -1) -pi/2, a
    ///     vertical (0, 1, 0) and a nonfinite row none. Near miss: atan2(at.X, at.Z) gives the chest pi/2.
    /// </summary>
    [Fact]
    public async Task Markers_CarryTheAtRowHeading()
    {
        Assert.Equal(0.0, OblivionPspWorldMarkers.Heading(Vector3.UnitX));
        Assert.Equal(Math.PI / 2, OblivionPspWorldMarkers.Heading(Vector3.UnitZ));
        Assert.Equal(-Math.PI / 2, OblivionPspWorldMarkers.Heading(-Vector3.UnitZ));
        Assert.Null(OblivionPspWorldMarkers.Heading(Vector3.UnitY));
        Assert.Null(OblivionPspWorldMarkers.Heading(new Vector3(float.NaN, 0, 1)));
        Assert.NotEqual(Math.Atan2(1, 0), OblivionPspWorldMarkers.Heading(Vector3.UnitX));

        using var install = CreateInstall();
        await using var source = OblivionPspWorldSource.Open(install.Root);
        var map = await source.LoadMapAsync(await Entry(source, "props"), Token);
        Assert.NotNull(map);
        var chest = map.Document.Layers.SelectMany(static layer => layer.Markers)
            .Single(static marker => marker.Id == OblivionPspWorldLegend.Element(2));
        Assert.Equal(0.0, chest.Heading);
    }

    /// <summary>
    ///     Ceilings (owner call 7.2, the census's fallback (c)): Dome's clouds, whose material names a texture containing
    ///     "sky", join <c>scene.ceilings</c> (every node of their part; key suffix <c>/ceiling</c>); the huge crate and the
    ///     small one do not. Near misses, the enclosure rule the census rejected: it misses the clouds (high above the world,
    ///     as RhaltaOb_6, 7 and 8's cloud layers are) and selects the huge crate (its sphere holds the whole box).
    /// </summary>
    [Fact]
    public async Task Ceilings_SkyTexturedPlacementJoinsCeilings()
    {
        using var install = OblivionPspWorldInstancesTestData.CreateInstall();
        await using var source = OblivionPspWorldSource.Open(install.Root);
        var entry = await Entry(source, "dome");
        var geometry = await source.LoadGeometryAsync(entry, Token);
        var parts = await source.LoadPartsAsync(entry, Token);
        Assert.NotNull(geometry);
        Assert.NotNull(parts);
        var placements = geometry.Objects.Placements;

        Assert.Equal(DomeCeilings, parts.Instances.Select(static instance => instance.Ceiling));
        Assert.EndsWith("/ceiling", parts.Instances[0].ModelKey, StringComparison.Ordinal);
        Assert.True(parts.TryGetModel(parts.Instances[0].ModelKey, out var clouds));
        Assert.Equal(Enumerable.Range(0, clouds.Nodes.Count), Members(clouds, CeilingsSet));
        Assert.True(parts.TryGetModel(parts.Instances[1].ModelKey, out var huge));
        Assert.Empty(Members(huge, CeilingsSet));
        Assert.Empty(Members(parts.World, CeilingsSet));

        var world = geometry.Zone.World;
        Assert.False(OblivionPspZoneModelParts.Encloses(placements[0], world));
        Assert.True(OblivionPspZoneModelParts.Encloses(placements[1], world));
        Assert.False(OblivionPspZoneModelParts.Encloses(placements[2], world));
        Assert.True(OblivionPspZoneModelParts.IsCeiling(placements[0]));
        Assert.False(OblivionPspZoneModelParts.IsCeiling(placements[1]));
    }

    /// <summary>
    ///     The framing scene a catalog thumbnail names its capture by (design review M-1) reads no geometry and builds no
    ///     part, holds instance 0 alone, and carries the full scene's camera inputs (frame, up, units, bounds, start pose,
    ///     motion, background); the full scene loads the geometry once. Through the classic world source the framing scene
    ///     forwards to the adapter's.
    /// </summary>
    [Fact]
    public async Task FramingScene_ReadsNoGeometry()
    {
        using var install = CreateInstall();
        await using var source = OblivionPspWorldSource.Open(install.Root);
        var entry = await Entry(source, "props");

        var framing = await source.LoadSceneFramingAsync(entry, Token);

        Assert.NotNull(framing);
        Assert.Equal(0, source.GeometryLoadCount);
        Assert.Equal(0, source.PartBuildCount);
        Assert.Single(framing.Document.Instances);
        Assert.Empty(framing.Instances);
        var full = await source.LoadSceneAsync(entry, Token);
        Assert.NotNull(full);
        Assert.Equal(1, source.GeometryLoadCount);
        Assert.Equal(7, full.Document.Instances.Count);
        var a = framing.Document;
        var b = full.Document;
        Assert.True(a.Coordinates.HasSameFrame(b.Coordinates));
        Assert.Equal((a.WorldUp, a.Units.MetersPerUnit), (b.WorldUp, b.Units.MetersPerUnit));
        Assert.Equal((a.Bounds.Minimum, a.Bounds.Maximum), (b.Bounds.Minimum, b.Bounds.Maximum));
        Assert.NotNull(a.StartPose);
        Assert.NotNull(b.StartPose);
        Assert.Equal((a.StartPose.Position, a.StartPose.Forward, a.StartPose.Up),
            (b.StartPose.Position, b.StartPose.Forward, b.StartPose.Up));
        Assert.Equal(a.MotionOptions?.EyeHeight, b.MotionOptions?.EyeHeight);
        Assert.Equal(a.ScreenBackground is null, b.ScreenBackground is null);
        Assert.Equal(a.Instances[0], b.Instances[0]);

        var profile = GameProfiles.For(BethesdaGame.OblivionPsp);
        var adapter = Assert.IsType<ClassicWorldAdapter>(ClassicWorldAdapters.Find(profile));
        await using var classic = new ClassicWorldSource(profile, adapter, install.Root, 3);
        var catalog = await classic.LoadCatalogAsync(Token);
        Assert.True(catalog.TryGetEntry("oblivion-psp/zone/props", out var classicEntry));
        var forwarded = await classic.LoadSceneFramingAsync(classicEntry, Token);
        Assert.NotNull(forwarded);
        Assert.Single(forwarded.Document.Instances);
    }

    /// <summary>
    ///     ⚠ A scene load now reads the geometry (design review S-9): once the zone's entry changes after the catalog read
    ///     it, the scene load itself fails with <see cref="InvalidDataException" /> naming the reload, where before only its
    ///     model failed; the framing scene, which reads no geometry, still loads.
    /// </summary>
    [Fact]
    public async Task SceneLoad_FailsWhenTheEntryNoLongerReads()
    {
        using var install = OblivionPspWorldInstancesTestData.CreateInstall();
        await using var source = OblivionPspWorldSource.Open(install.Root);
        var entry = await Entry(source, "shelf");
        OblivionPspWorldInstancesTestData.WritePack(install, shelfDictionaryColor: 0xFF102030u);

        var error = await Assert.ThrowsAsync<InvalidDataException>(async () =>
            await source.LoadSceneAsync(entry, Token));

        Assert.Contains("reload", error.Message, StringComparison.Ordinal);
        Assert.NotNull(await source.LoadSceneFramingAsync(entry, Token));
    }

    /// <summary>
    ///     Compares every meshed node of a whole-zone document with its split counterpart (see
    ///     <see cref="Props_SplitComposesToTheWholeDocument" />) and returns how many atomic nodes were compared. The parts
    ///     hold one thing the whole document leaves out by design: Maps plays the MatFX second pass of an effect 6 material,
    ///     an additive primitive right after its primary one over the same triangles, while the whole-zone export keeps the
    ///     primary alone. Every other difference fails.
    /// </summary>
    /// <param name="whole">The whole-zone document.</param>
    /// <param name="parts">The zone's parts.</param>
    /// <param name="secondPasses">Filled with the name of every second pass the parts hold.</param>
    /// <returns>The meshed atomic nodes compared.</returns>
    internal static int AssertSplitEqualsWhole(ModelDocument whole, OblivionPspZoneModelParts parts,
        List<string> secondPasses)
    {
        var roots = whole.Scenes[whole.DefaultSceneIndex].RootNodeIndices;
        var compared = 0;
        for (var index = 0; index < parts.Instances.Count; index++)
        {
            var instance = parts.Instances[index];
            var wholeRoot = whole.Nodes[roots[index + 1]];
            Assert.True(parts.TryGetModel(instance.ModelKey, out var part));
            var partRoot = part.Nodes[part.Scenes[part.DefaultSceneIndex].RootNodeIndices.Single()];
            Assert.Equal(Matrix4x4.Identity, partRoot.LocalTransform);
            Assert.Equal(wholeRoot.Children.Count, partRoot.Children.Count);
            for (var child = 0; child < wholeRoot.Children.Count; child++)
            {
                var wholeNode = whole.Nodes[wholeRoot.Children[child]];
                var partNode = part.Nodes[partRoot.Children[child]];
                AssertMatrix(wholeNode.LocalTransform * wholeRoot.LocalTransform,
                    partNode.LocalTransform * partRoot.LocalTransform * instance.Transform);
                Assert.Equal(wholeNode.MeshIndex is null, partNode.MeshIndex is null);
                if (wholeNode.MeshIndex is not { } wholeMesh || partNode.MeshIndex is not { } partMesh)
                {
                    continue;
                }

                var a = whole.Meshes[wholeMesh].Primitives;
                var b = part.Meshes[partMesh].Primitives;
                Assert.DoesNotContain(a, IsSecondPass);
                var primaries = new List<ScenePrimitive>();
                foreach (var primitive in b)
                {
                    if (!IsSecondPass(primitive))
                    {
                        primaries.Add(primitive);
                        continue;
                    }

                    Assert.NotEmpty(primaries);
                    AssertSecondPassOf(primaries[^1], primitive, part);
                    secondPasses.Add(primitive.Name);
                }

                Assert.Equal(a.Count, primaries.Count);
                for (var primitive = 0; primitive < a.Count; primitive++)
                {
                    Assert.Equal(a[primitive].Vertices, primaries[primitive].Vertices);
                    Assert.Equal(a[primitive].Indices, primaries[primitive].Indices);
                    AssertSameMaterial(whole, a[primitive].MaterialIndex, part, primaries[primitive].MaterialIndex);
                }

                compared++;
            }
        }

        return compared;
    }

    private static bool IsSecondPass(ScenePrimitive primitive)
    {
        return primitive.Name.EndsWith(" (MatFX second pass)", StringComparison.Ordinal);
    }

    /// <summary>A second pass draws its primary's triangles again, additively; its texture coordinates are its own.</summary>
    private static void AssertSecondPassOf(ScenePrimitive primary, ScenePrimitive second, ModelDocument part)
    {
        Assert.Equal(primary.Indices, second.Indices);
        Assert.Equal(primary.Vertices.Select(static vertex => (vertex.Position, vertex.Color)),
            second.Vertices.Select(static vertex => (vertex.Position, vertex.Color)));
        Assert.Equal(SceneAlphaMode.Additive, part.Materials[Assert.NotNull(second.MaterialIndex)].AlphaMode);
    }

    private static void AssertSameMaterial(ModelDocument whole, int? wholeIndex, ModelDocument part, int? partIndex)
    {
        Assert.Equal(wholeIndex is null, partIndex is null);
        if (wholeIndex is not { } a || partIndex is not { } b)
        {
            return;
        }

        var left = whole.Materials[a];
        var right = part.Materials[b];
        Assert.Equal((left.Name, left.BaseColor, left.AlphaMode, left.AlphaCutoff, left.DoubleSided, left.Unlit),
            (right.Name, right.BaseColor, right.AlphaMode, right.AlphaCutoff, right.DoubleSided, right.Unlit));
        Assert.Equal(left.Texture is null, right.Texture is null);
        if (left.Texture is { } l && right.Texture is { } r)
        {
            Assert.Equal(whole.Images[l.ImageIndex].Name, part.Images[r.ImageIndex].Name);
            Assert.Equal(whole.Samplers[l.SamplerIndex], part.Samplers[r.SamplerIndex]);
        }
    }

    private static void AssertMatrix(Matrix4x4 expected, Matrix4x4 actual)
    {
        for (var row = 0; row < 4; row++)
        {
            for (var column = 0; column < 4; column++)
            {
                Assert.Equal(expected[row, column], actual[row, column], 1e-6f);
            }
        }
    }

    private static IReadOnlyList<int> Members(ModelDocument model, string set)
    {
        return model.LayerSets.Single(layer => layer.Id == set).Members;
    }

    private static string Property(IReadOnlyList<KeyValuePair<string, string>> properties, string name)
    {
        return Assert.Single(properties, property => property.Key == name).Value;
    }

    private static (string Code, string Text)[] Texts(IReadOnlyList<SceneDiagnostic> diagnostics)
    {
        var strings = SharedStrings.Create(CultureInfo.InvariantCulture);
        return diagnostics.Select(diagnostic => (diagnostic.Code, diagnostic.Message.Resolve(strings))).ToArray();
    }

    private static async Task<WorldEntry> Entry(OblivionPspWorldSource source, string key)
    {
        var catalog = await source.LoadCatalogAsync(Token);
        Assert.True(catalog.TryGetEntry(OblivionPspWorldIds.ZonePrefix + key, out var entry), key);
        return entry;
    }
}
