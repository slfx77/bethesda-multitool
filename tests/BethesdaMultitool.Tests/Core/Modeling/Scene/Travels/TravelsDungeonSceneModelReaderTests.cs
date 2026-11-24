using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Modeling.Scene;
using BethesdaMultitool.Core.Modeling.Scene.Travels;
using BethesdaMultitool.Tests.Core.Worlds.Travels;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Export;
using Slfx77.Multitool.Core.Models.Inspection;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Travels;

/// <summary>
///     The Stormhold and Dawnstar map scene reader, <c>bmt.travels.generated</c> (travels-export), through the scene
///     workflow over the synthetic pictured installs (<see cref="TravelsSceneTestInstalls" />): <c>scene info</c>,
///     <c>scene convert</c> of one map and of all, the selection refusals, the game option, a record read outside its
///     install, and the reader's own refusals of bytes that are not its map.
/// </summary>
/// <remarks>
///     <para>
///         <b>Consistency checks.</b> The vertex and face counts against the native row's face counts, the JAR against
///         the folder, and the walls' triangles against the row are consistency checks only (the counts come from the
///         generated grid, which nobody worked out by hand); the exact geometry is pinned on fixture G by
///         <see cref="TravelsDungeonSceneGlbTests" />.
///     </para>
/// </remarks>
public sealed class TravelsDungeonSceneModelReaderTests : IDisposable
{
    private const string Map2 = "travels/dungeon/2";

    private const string LooseRefusal =
        "A Stormhold or Dawnstar map is generated from its whole install (geomin.dat for its cells, the view " +
        "pictures for its walls), so it is read only from a Stormhold or Dawnstar MIDlet JAR or the folder it was " +
        "unpacked into, never as an entry on its own.";

    private const string WrongSpelling =
        "Stormhold maps are named travels/dungeon/1 to travels/dungeon/37 in the scene commands, as in classic map " +
        "export and render classic-world; 'dungeon/2' is not such a name (use -e travels/dungeon/2).";

    private static readonly string[] LayerIds =
        ["scene.lights", "scene.markers", "scene.collision", "scene.editor", "scene.terrain", "scene.ceilings"];

    private static readonly string[] LayerLabels =
    [
        "lights",
        "markers",
        "collision",
        "editor",
        "terrain: the floor, a derived tile",
        "ceilings: a derived tile"
    ];

    private static readonly bool[] LayerDefaults = [false, false, false, false, false, true];

    private static readonly int[] LayerMemberCounts = [0, 0, 0, 0, 1, 1];

    private static readonly string[] StormholdTextures =
    [
        "wall tile (newwallsnok.png x 18-35, y 9-147)",
        "closing face (floor3.png x 0-35, y 9-147)",
        "floor tile (floor3.png y 110-147, unprojected)",
        "ceiling tile (floor3.png y 9-17, unprojected)"
    ];

    private static readonly (int Width, int Height)[] StormholdTextureSizes =
        [(18, 139), (36, 139), (36, 108), (36, 108)];

    private static readonly string[] DiagnosticCodes =
        ["bmt.travels.generated-map", "bmt.travels.geometry-assumed", "bmt.travels.derived-floor-ceiling"];

    private static readonly string[] Terrain = ["terrain"];

    private static readonly string[] DefaultChildren = ["Hall 2 walls", "Hall 2 ceiling (derived tile)"];

    private static readonly string[] TerrainChildren =
        ["Hall 2 walls", "Hall 2 floor (derived tile)", "Hall 2 ceiling (derived tile)"];

    private static readonly string[] WallsOnly = ["Hall 2 walls"];

    private static readonly string[] AcceptedGames = ["Stormhold", "stormhold", "auto"];

    private readonly string _directory = Directory.CreateTempSubdirectory("bmt-travels-scene-").FullName;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <inheritdoc />
    public void Dispose()
    {
        try
        {
            Directory.Delete(_directory, true);
        }
        catch (IOException)
        {
            // Temp cleanup only.
        }
    }

    /// <summary>
    ///     <c>scene info</c> of Stormhold map 2, from the JAR and from the folder: completed; file, format, evidence and
    ///     dimension; the four textures of the worked example (names and sizes); one native row; the six layer sets with
    ///     their labels, defaults and members; the census of the line and 1,225 cells, all Typed. Vertices are four and
    ///     faces two a quad, Q quads being the native row's five face counts (consistency); the JAR and the folder give
    ///     the same counts (consistency).
    /// </summary>
    [Fact]
    public async Task Info_DescribesStormholdMap2_AsJarAndFolder()
    {
        using var jar = TravelsSceneTestInstalls.StormholdJar();
        using var folder = TravelsSceneTestInstalls.StormholdDirectory();
        var vertices = new List<long>();
        foreach (var root in new[] { jar.Root, folder.Root })
        {
            var info = await BethesdaSceneWorkflow.InfoAsync(root, Map2, null, null, AmpleMemory(), Token);
            Assert.True(info.Status == ModelInfoStatus.Completed,
                $"Expected Completed for {root}; got {info.Status}: {info.Reason}");
            var document = info.Document;
            Assert.NotNull(document);
            Assert.Equal(Map2, info.File);
            Assert.Equal("bmt.travels.generated", document.Format);
            Assert.NotNull(info.FormatEvidence);
            Assert.EndsWith("; stormhold map 2, 35 x 35 cells", info.FormatEvidence, StringComparison.Ordinal);
            Assert.Equal(SceneDimension.ThreeDWithTwoD, BethesdaSceneWorkflow.DescribeDimension(info));
            Assert.Equal(StormholdTextures, document.Textures.Select(static texture => texture.Name));
            Assert.Equal(StormholdTextureSizes,
                document.Textures.Select(static texture => (texture.Width ?? -1, texture.Height ?? -1)));
            Assert.Equal(1, document.NativeStateCount);
            Assert.Equal(LayerIds, document.Layers.Select(static layer => layer.Id));
            Assert.Equal(LayerLabels, document.Layers.Select(static layer => layer.Label));
            Assert.Equal(LayerDefaults, document.Layers.Select(static layer => layer.DefaultOn));
            Assert.Equal(LayerMemberCounts, document.Layers.Select(static layer => layer.Members.Count));
            Assert.NotNull(info.Coverage);
            Assert.Equal(1226, info.Coverage.TotalCount);
            Assert.Equal(1226, info.Coverage.TypedCount);
            Assert.Equal(0, info.Coverage.NativeOnlyCount);
            Assert.Equal(0, info.Coverage.DroppedCount);

            await using var maps = TravelsDungeonSourceTests.Open(root);
            var quads = QuadCount(await maps.BuildModelAsync(Map2, Token));
            Assert.Equal(4 * quads, document.Vertices);
            Assert.Equal(2 * quads, document.Faces);
            vertices.Add(document.Vertices);
        }

        Assert.Equal(vertices[0], vertices[1]);
    }

    /// <summary>
    ///     Dawnstar map 2 has a fifth texture, its one gate (gate.png x 0-35, y 2-129, 36 x 128; the gate of D3's source
    ///     tests); the town's wall tile is cut from wallsr.png and its census is the line and 19 x 19 cells.
    /// </summary>
    [Fact]
    public async Task Info_DawnstarMap2_HasItsGate()
    {
        using var install = TravelsSceneTestInstalls.DawnstarJar();

        var map2 = await BethesdaSceneWorkflow.InfoAsync(install.Root, Map2, null, null, AmpleMemory(), Token);
        Assert.Equal(ModelInfoStatus.Completed, map2.Status);
        Assert.NotNull(map2.Document);
        Assert.Equal(5, map2.Document.Textures.Count);
        var gate = map2.Document.Textures[4];
        Assert.Equal("gate (gate.png x 0-35, y 2-129)", gate.Name);
        Assert.Equal(36, gate.Width);
        Assert.Equal(128, gate.Height);

        var town = await BethesdaSceneWorkflow.InfoAsync(install.Root, "travels/dungeon/1", null, null, AmpleMemory(),
            Token);
        Assert.Equal(ModelInfoStatus.Completed, town.Status);
        Assert.NotNull(town.Document);
        Assert.Equal("wall tile (wallsr.png x 72-89, y 31-94)", town.Document.Textures[0].Name);
        Assert.NotNull(town.Coverage);
        Assert.Equal(362, town.Coverage.TotalCount);
    }

    /// <summary>
    ///     The documents carry the generator's seed and rule and the three diagnostics: Stormhold map 2 seed 10000 and
    ///     rule <c>stormhold.walls.1</c>, Dawnstar map 2 seed 16000 and <c>dawnstar.walls.1</c> (a pass-through of D1's
    ///     constants, 5,000 and 8,000 times the id), the hub's seed null, the document name <c>travels/dungeon/2</c>; the
    ///     diagnostics in the order generated, geometry, tiles. For every map of both installs every diagnostic is
    ///     within the bounds Shared's convert summary keeps (at most 2,048 characters and 64 text nodes, a code of at most
    ///     256 characters), so none is omitted.
    /// </summary>
    [Fact]
    public async Task Document_CarriesSeedRuleAndDiagnostics()
    {
        using var stormhold = TravelsSceneTestInstalls.StormholdJar();
        using var dawnstar = TravelsSceneTestInstalls.DawnstarJar();
        var installs = new[]
        {
            (stormhold.Root, "stormhold.walls.1", 10000L),
            (dawnstar.Root, "dawnstar.walls.1", 16000L)
        };
        foreach (var (root, rule, seed) in installs)
        {
            await using var maps = TravelsDungeonSourceTests.Open(root);
            var map2 = Row(await maps.BuildModelAsync(Map2, Token));
            Assert.Equal(seed, map2["seed"]!.GetValue<long>());
            Assert.Equal(rule, map2["rule"]!.GetValue<string>());
            Assert.Equal(Map2, map2["document"]!.GetValue<string>());
            Assert.Null(Row(await maps.BuildModelAsync("travels/dungeon/1", Token))["seed"]);
            for (var id = 1; id <= 37; id++)
            {
                var document = await maps.BuildModelAsync(TravelsDungeonSourceTests.MapId(id), Token);
                Assert.Equal(DiagnosticCodes, document.Diagnostics.Select(static diagnostic => diagnostic.Code));
                foreach (var diagnostic in document.Diagnostics)
                {
                    Assert.True(diagnostic.Message.RetainedCharacterCount <= 2048,
                        $"{root} map {id} {diagnostic.Code}: {diagnostic.Message.RetainedCharacterCount} characters");
                    Assert.True(diagnostic.Message.TextNodeCount <= 64,
                        $"{root} map {id} {diagnostic.Code}: {diagnostic.Message.TextNodeCount} text nodes");
                    Assert.True(diagnostic.Code.Length <= 256, diagnostic.Code);
                }
            }
        }
    }

    /// <summary>
    ///     <c>scene convert</c> of Stormhold map 2 from the JAR: one item converted, exit 0, the one GLB at
    ///     <c>&lt;out&gt;/&lt;JAR stem&gt;/travels/dungeon/2.glb</c>. Its one scene's one root, the coordinate parent, holds
    ///     "Hall 2", whose children are exactly the walls and the ceiling: the default leaves the derived floor out
    ///     (terrain is default-off) and keeps the derived ceiling (default-on). The ceiling stands at Y 139 (the synthetic
    ///     wall height); every wall corner lies on the cell lines (X and Z multiples of 144 in 0 to 5040) between Y 0 and
    ///     139; Stormhold has no gate material; the walls draw two triangles per wall and closing face of the native row
    ///     (consistency). <c>--include terrain</c> adds the floor at Y 0; <c>--layers scene.markers</c> keeps the walls
    ///     alone. Control: the 3D view's default (floor drawn) is not the export's, as no reachable node is the floor.
    ///     The default file keeps the floor as a node without a mesh and without a parent, referenced by no scene
    ///     (Shared's layer plan keeps every node index; its draw selection gives an unreachable node no mesh).
    /// </summary>
    [Fact]
    public async Task Convert_Default_WritesWallsAndCeiling_NotTheFloor()
    {
        using var install = TravelsSceneTestInstalls.StormholdJar();
        var output = Path.Combine(_directory, "default");

        var result = await BethesdaSceneWorkflow.ConvertAsync(install.Root, Map2, false, output,
            new ModelConvertOptions("glb"), null, memory: AmpleMemory(), cancellationToken: Token);

        Assert.Equal(ModelItemOutcome.Converted, Assert.Single(result.Items).Outcome);
        Assert.Equal(0, result.ExitCode);
        var expected = Path.Combine(output, Path.GetFileNameWithoutExtension(install.Root), "travels", "dungeon",
            "2.glb");
        Assert.Equal(expected, Assert.Single(Directory.EnumerateFiles(output, "*.glb", SearchOption.AllDirectories)));
        var map = await TravelsDungeonSceneGlbTests.MapNodeAsync(expected);
        Assert.Equal("Hall 2", map.Name);
        Assert.Equal(DefaultChildren, map.VisualChildren.Select(static node => node.Name));
        var floor = Assert.Single(map.LogicalParent.LogicalNodes,
            static node => node.Name == "Hall 2 floor (derived tile)");
        Assert.Null(floor.Mesh);
        Assert.Null(floor.VisualParent);
        var walls = map.VisualChildren.First();
        var ceiling = map.VisualChildren.Last();
        Assert.All(TravelsDungeonSceneGlbTests.Positions(ceiling), static position => Assert.Equal(139f, position.Y));
        Assert.All(TravelsDungeonSceneGlbTests.Positions(walls), static position =>
        {
            Assert.InRange(position.Y, 0f, 139f);
            Assert.InRange(position.X, 0f, 5040f);
            Assert.InRange(position.Z, 0f, 5040f);
            Assert.Equal(0f, position.X % 144f);
            Assert.Equal(0f, position.Z % 144f);
        });
        Assert.DoesNotContain(walls.Mesh!.Primitives,
            static primitive => primitive.Material?.Name?.StartsWith("gate (", StringComparison.Ordinal) == true);
        await using (var maps = TravelsDungeonSourceTests.Open(install.Root))
        {
            var faces = Row(await maps.BuildModelAsync(Map2, Token))["faces"]!;
            var expectedTriangles = 2 * (faces["walls"]!.GetValue<int>() + faces["closings"]!.GetValue<int>());
            Assert.Equal(expectedTriangles, TravelsDungeonSceneGlbTests.TriangleCount(walls));
        }

        var terrain = await ConvertedMapAsync(install.Root, "terrain", SceneLayerOptions.Create(null, Terrain));
        Assert.Equal(TerrainChildren, terrain.VisualChildren.Select(static node => node.Name));
        Assert.All(TravelsDungeonSceneGlbTests.Positions(terrain.VisualChildren.ElementAt(1)),
            static position => Assert.Equal(0f, position.Y));
        var markers = await ConvertedMapAsync(install.Root, "markers", SceneLayerOptions.Create("scene.markers", null));
        Assert.Equal(WallsOnly, markers.VisualChildren.Select(static node => node.Name));
    }

    /// <summary>
    ///     <c>scene convert --all</c> of the Stormhold folder converts exactly the 37 maps to exactly 37 files under the
    ///     folder's stem (the synthetic install generates every map; a refusal fails this test).
    /// </summary>
    [Fact]
    public async Task Convert_All_WritesEveryMap()
    {
        using var install = TravelsSceneTestInstalls.StormholdDirectory();
        var output = Path.Combine(_directory, "all");

        var result = await BethesdaSceneWorkflow.ConvertAsync(install.Root, null, true, output,
            new ModelConvertOptions("glb"), null, memory: AmpleMemory(), cancellationToken: Token);

        Assert.Equal(37, result.Items.Count);
        Assert.All(result.Items, static item => Assert.Equal(ModelItemOutcome.Converted, item.Outcome));
        var stem = Path.Combine(output, Path.GetFileNameWithoutExtension(install.Root), "travels", "dungeon");
        var expected = Enumerable.Range(1, 37)
            .Select(id => Path.Combine(stem, id.ToString(CultureInfo.InvariantCulture) + ".glb"))
            .Order(StringComparer.Ordinal);
        Assert.Equal(expected, Directory.EnumerateFiles(output, "*.glb", SearchOption.AllDirectories)
            .Order(StringComparer.Ordinal));
    }

    /// <summary>
    ///     The selection refusals: a JAR without an entry (info) or a selection (convert); the wrong spelling
    ///     <c>dungeon/2</c> on both commands, naming the right entry; a map past the last on a folder; a plain folder with
    ///     an entry (info: not an input; convert: not a container); a PKZIP without the install markers with an entry.
    /// </summary>
    [Fact]
    public async Task Selection_IsRefusedAsDesigned()
    {
        using var jar = TravelsSceneTestInstalls.StormholdJar();
        using var folder = TravelsSceneTestInstalls.StormholdDirectory();

        var needsEntry = await Assert.ThrowsAsync<SceneUsageException>(() =>
            BethesdaSceneWorkflow.InfoAsync(jar.Root, null, null, null, AmpleMemory(), Token));
        Assert.Equal(BethesdaSceneWorkflow.ContainerNeedsEntry, needsEntry.Message);
        var needsSelection = await Assert.ThrowsAsync<SceneUsageException>(() =>
            ConvertInto(jar.Root, null, "none"));
        Assert.Equal(BethesdaSceneWorkflow.ContainerNeedsSelection, needsSelection.Message);
        var infoSpelling = await Assert.ThrowsAsync<SceneUsageException>(() =>
            BethesdaSceneWorkflow.InfoAsync(jar.Root, "dungeon/2", null, null, AmpleMemory(), Token));
        Assert.Equal(WrongSpelling, infoSpelling.Message);
        var convertSpelling = await Assert.ThrowsAsync<SceneUsageException>(() =>
            ConvertInto(jar.Root, "dungeon/2", "spelling"));
        Assert.Equal(WrongSpelling, convertSpelling.Message);
        var past = await Assert.ThrowsAsync<FileNotFoundException>(() =>
            ConvertInto(folder.Root, "travels/dungeon/38", "past"));
        Assert.Equal("The Stormhold install has no map 'travels/dungeon/38': its maps are travels/dungeon/1 to " +
                     "travels/dungeon/37.", past.Message);

        var plain = Directory.CreateDirectory(Path.Combine(_directory, "plain")).FullName;
        var notInput = await Assert.ThrowsAsync<FileNotFoundException>(() =>
            BethesdaSceneWorkflow.InfoAsync(plain, "x", null, null, AmpleMemory(), Token));
        Assert.Equal("The scene input must be an existing file, or an Oblivion PSP build folder or a Stormhold or " +
                     "Dawnstar folder with --entry.", notInput.Message);
        var notContainer = await Assert.ThrowsAsync<SceneUsageException>(() => ConvertInto(plain, "x", "plain-out"));
        Assert.Equal(BethesdaSceneWorkflow.SelectionNeedsContainer, notContainer.Message);

        using var markerless = TravelsWorldTestData.WriteJar(new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["geomin.dat"] = TravelsWorldTestData.Geomin(TravelsWorldTestData.TwoArmRows())
        });
        var notInstall = await Assert.ThrowsAsync<SceneUsageException>(() =>
            ConvertInto(markerless.Root, Map2, "markerless"));
        Assert.Equal(BethesdaSceneWorkflow.SelectionNeedsContainer, notInstall.Message);
    }

    /// <summary>
    ///     The game option: <c>dawnstar</c> on a Stormhold map fails the read with the reader's text (its parameter
    ///     appended by .NET); <c>Stormhold</c>, <c>stormhold</c> and <c>auto</c> complete. A loose file holding map 2's
    ///     record is refused: (a) read directly as a loose entry, with exactly the reader's text; (b) converted, the item
    ///     Unsupported with that text, exit 1 and no file written; (c) near miss: inspected, Shared refuses it first
    ///     (the reader declares no pixel-free inspection). Control: the same bytes through the source complete (the info
    ///     test above).
    /// </summary>
    [Fact]
    public async Task Read_RefusesGameOptionAndOrphanRecords()
    {
        using var install = TravelsSceneTestInstalls.StormholdJar();

        var wrong = await BethesdaSceneWorkflow.InfoAsync(install.Root, Map2, "dawnstar", null, AmpleMemory(), Token);
        Assert.Equal(ModelInfoStatus.Failed, wrong.Status);
        Assert.NotNull(wrong.Reason);
        Assert.StartsWith("The bmt.game option 'dawnstar' names a game other than Stormhold, but a Stormhold map " +
                          "belongs only to Stormhold (use stormhold or auto).", wrong.Reason, StringComparison.Ordinal);
        Assert.EndsWith(" (Parameter 'appOptions')", wrong.Reason, StringComparison.Ordinal);
        foreach (var game in AcceptedGames)
        {
            var accepted = await BethesdaSceneWorkflow.InfoAsync(install.Root, Map2, game, null, AmpleMemory(), Token);
            Assert.True(accepted.Status == ModelInfoStatus.Completed,
                $"--game {game}: {accepted.Status}: {accepted.Reason}");
        }

        var loose = Directory.CreateDirectory(Path.Combine(_directory, "loose")).FullName;
        var file = Path.Combine(loose, "map.bin");
        await using (var maps = TravelsDungeonSourceTests.Open(install.Root))
        {
            await File.WriteAllBytesAsync(file, await TravelsDungeonSourceTests.BytesAsync(maps, Map2), Token);
        }

        await using (var source = new FolderAssetSource(loose))
        {
            AssetEntry? entry = null;
            await foreach (var candidate in source.EnumerateAsync(cancellationToken: Token))
            {
                entry = candidate;
            }

            Assert.NotNull(entry);
            var item = new ModelSourceItem(source, entry);
            await using var input = await item.OpenReadAsync(Token);
            await using var cache = BethesdaSceneRegistration.CreateCache();
            var context = new ModelReadContext(item, input, cache);
            var refused = Assert.Throws<NotSupportedException>(() =>
                new TravelsDungeonSceneModelReader().Read(item, context, Token));
            Assert.Equal(LooseRefusal, refused.Message);
        }

        var outputs = Directory.CreateDirectory(Path.Combine(_directory, "loose-out")).FullName;
        var glb = Path.Combine(outputs, "map.glb");
        var converted = await BethesdaSceneWorkflow.ConvertAsync(file, null, false, glb,
            new ModelConvertOptions("glb"), null, memory: AmpleMemory(), cancellationToken: Token);
        var only = Assert.Single(converted.Items);
        Assert.Equal(ModelItemOutcome.Unsupported, only.Outcome);
        Assert.Equal(LooseRefusal, only.Reason);
        Assert.Equal(1, converted.ExitCode);
        Assert.False(File.Exists(glb));

        var inspected = await BethesdaSceneWorkflow.InfoAsync(file, null, null, null, AmpleMemory(), Token);
        Assert.Equal(ModelInfoStatus.Unsupported, inspected.Status);
        Assert.Equal("This reader has not declared support for inspection without pixel decoding.", inspected.Reason);
    }

    /// <summary>
    ///     A second identical conversion skips the existing output (reason <c>exists</c>, exit 0); with overwrite it
    ///     converts again.
    /// </summary>
    [Fact]
    public async Task Convert_ExistingOutput_IsSkipped()
    {
        using var install = TravelsSceneTestInstalls.StormholdJar();
        var output = Path.Combine(_directory, "twice");
        var first = await ConvertInto(install.Root, Map2, "twice");
        Assert.Equal(ModelItemOutcome.Converted, Assert.Single(first.Items).Outcome);

        var again = await ConvertInto(install.Root, Map2, "twice");
        var skipped = Assert.Single(again.Items);
        Assert.Equal(ModelItemOutcome.Skipped, skipped.Outcome);
        Assert.Equal("exists", skipped.Reason);
        Assert.Equal(0, again.ExitCode);

        var replaced = await BethesdaSceneWorkflow.ConvertAsync(install.Root, Map2, false, output,
            new ModelConvertOptions("glb", overwrite: true), null, memory: AmpleMemory(), cancellationToken: Token);
        Assert.Equal(ModelItemOutcome.Converted, Assert.Single(replaced.Items).Outcome);
    }

    /// <summary>
    ///     The reader's own refusals, called directly on the Stormhold JAR's source with a context over the same item:
    ///     (a) a declared length of 4,097 bytes; (b) Dawnstar's map 2 record, valid but of the other game; (c) Stormhold's
    ///     map 2 record with its first cell flipped between open and rock, valid but not the cells the model was built
    ///     from, the message giving both digests. Control: the unchanged record reads, and its document's digest is the
    ///     record's cell digest.
    /// </summary>
    [Fact]
    public async Task Read_RefusesBytesThatAreNotItsMap()
    {
        using var stormhold = TravelsSceneTestInstalls.StormholdJar();
        using var dawnstar = TravelsSceneTestInstalls.DawnstarJar();
        await using var maps = TravelsDungeonSourceTests.Open(stormhold.Root);
        await using var dawnstarMaps = TravelsDungeonSourceTests.Open(dawnstar.Root);
        var record = await TravelsDungeonSourceTests.BytesAsync(maps, Map2);
        var other = await TravelsDungeonSourceTests.BytesAsync(dawnstarMaps, Map2);
        var flipped = record.ToArray();
        flipped[35] = (byte)(flipped[35] == 0 ? 1 : 0);
        var reader = new TravelsDungeonSceneModelReader();

        var bound = Assert.Throws<NotSupportedException>(() => Read(reader, maps, record, 4097));
        Assert.Equal("The map entry declares 4097 bytes, more than the reader's 4096-byte bound.", bound.Message);
        var foreign = Assert.Throws<InvalidDataException>(() => Read(reader, maps, other, other.Length));
        Assert.Equal("The entry travels/dungeon/2 is not the bmt.travels.cells/1 record of a Stormhold map of that " +
                     "name.", foreign.Message);
        var changed = Assert.Throws<InvalidDataException>(() => Read(reader, maps, flipped, flipped.Length));
        Assert.StartsWith("The map's cells as served (SHA-256 ", changed.Message, StringComparison.Ordinal);
        var served = Convert.ToHexStringLower(SHA256.HashData(flipped.AsSpan(35)));
        var built = Convert.ToHexStringLower(SHA256.HashData(record.AsSpan(35)));
        Assert.NotEqual(served, built);
        Assert.Equal("The map's cells as served (SHA-256 " + served + ") are not the cells its model was built from (" +
                     built + ").", changed.Message);

        var read = Read(reader, maps, record, record.Length);
        Assert.NotNull(read.Document.SourceProvenance);
        Assert.Equal(built, read.Document.SourceProvenance.Sha256);
    }

    /// <summary>
    ///     The census of a hand-written Stormhold map 2 record (the 35-byte line, then 35 x 35 cells, all open except
    ///     cell (0, 0) rock, cell (1, 2) 8 and cell (2, 1) 32): 1,226 elements, all Typed, the line first and then the
    ///     cells x outer, y inner, so element 1 + 35 * 1 + 2 = 38 is <c>cell:1,2</c> (a y-outer walk puts
    ///     <c>cell:2,1</c> there), of kind <c>special</c>, and element 1 + 35 * 2 + 1 = 72 is <c>cell:2,1</c>, of kind
    ///     <c>person</c>, each with its reason; no other row carries a reason.
    /// </summary>
    [Fact]
    public void Coverage_ClassifiesEachCellInTheEngineOrder()
    {
        var line = "bmt.travels.cells/1 stormhold 2 35\n"u8;
        var record = new byte[line.Length + 35 * 35];
        line.CopyTo(record);
        record[line.Length] = 1;
        record[line.Length + 37] = 8;
        record[line.Length + 71] = 32;
        Assert.True(TravelsDungeonSceneFormat.TryParse(record, out var cells));

        var coverage = TravelsDungeonSceneCoverage.Build(new AssetReference("test", Map2), cells, Token);

        Assert.Equal(1226, coverage.TotalCount);
        Assert.Equal(1226, coverage.TypedCount);
        Assert.Equal("line", coverage.Elements[0].Identity);
        Assert.Equal("bmt.travels.cells/1", coverage.Elements[0].Kind);
        Assert.Equal("cell:0,0", coverage.Elements[1].Identity);
        Assert.Equal("rock", coverage.Elements[1].Kind);
        Assert.Equal("cell:0,1", coverage.Elements[2].Identity);
        Assert.Equal("open", coverage.Elements[2].Kind);
        Assert.Equal("cell:1,2", coverage.Elements[38].Identity);
        Assert.Equal("special", coverage.Elements[38].Kind);
        Assert.Equal("cell:2,1", coverage.Elements[72].Identity);
        Assert.Equal("person", coverage.Elements[72].Kind);
        Assert.Equal("cell:1,2", coverage.Classifications[38].ElementIdentity);
        Assert.Equal("drawn as floor, as every cell without the rock bit; what the game does on its special " +
                     "cell (a warp: in Dawnstar to the town, in Stormhold to the camp) is not modeled",
            coverage.Classifications[38].Reason);
        Assert.Equal("cell:2,1", coverage.Classifications[72].ElementIdentity);
        Assert.Equal("drawn as floor, as every cell without the rock bit; the person who stands there is not " +
                     "part of the cell (a card shows the person where the install holds a card picture for them)",
            coverage.Classifications[72].Reason);
        Assert.Equal(2, coverage.Classifications.Count(static row => row.Reason is not null));
    }

    /// <summary>A gate whose every sample reports 64 GiB available, so admission never waits on the host.</summary>
    internal static ModelMemoryGate AmpleMemory()
    {
        return new ModelMemoryGate(() => new ModelMemorySample(64L * 1024 * 1024 * 1024));
    }

    /// <summary>The quads of a map document: the native row's five face counts summed.</summary>
    private static int QuadCount(ModelDocument document)
    {
        var faces = Row(document)["faces"]!;
        return faces["walls"]!.GetValue<int>() + faces["closings"]!.GetValue<int>() + faces["gates"]!.GetValue<int>() +
               faces["floors"]!.GetValue<int>() + faces["ceilings"]!.GetValue<int>();
    }

    /// <summary>A map document's one native row's payload.</summary>
    private static JsonNode Row(ModelDocument document)
    {
        var row = JsonNode.Parse(Assert.Single(document.NativeStates).PayloadJson);
        Assert.NotNull(row);
        return row;
    }

    /// <summary>
    ///     One direct read of a record as an entry of the map source with a declared length, its context over the same
    ///     item.
    /// </summary>
    private static ModelReadResult Read(TravelsDungeonSceneModelReader reader, TravelsDungeonSource maps,
        byte[] bytes, long length)
    {
        var item = new ModelSourceItem(maps, new AssetEntry(new AssetReference(maps.Id, Map2), length));
        using var input = new MemoryStream(bytes, writable: false);
        var cache = BethesdaSceneRegistration.CreateCache();
        try
        {
            return reader.Read(item, new ModelReadContext(item, input, cache), Token);
        }
        finally
        {
            cache.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }

    /// <summary>Converts one entry (or, with a null entry, the input as given) into a folder of this test.</summary>
    private Task<ModelConvertResult> ConvertInto(string input, string? entry, string folder)
    {
        return BethesdaSceneWorkflow.ConvertAsync(input, entry, false, Path.Combine(_directory, folder),
            new ModelConvertOptions("glb"), null, memory: AmpleMemory(), cancellationToken: Token);
    }

    /// <summary>Converts Stormhold map 2 under a layer selection and returns the GLB's map node.</summary>
    private async Task<SharpGLTF.Schema2.Node> ConvertedMapAsync(string root, string folder,
        ModelLayerSelection layers)
    {
        var output = Path.Combine(_directory, folder);
        var result = await BethesdaSceneWorkflow.ConvertAsync(root, Map2, false, output,
            new ModelConvertOptions("glb", layers: layers), null, memory: AmpleMemory(), cancellationToken: Token);
        Assert.Equal(ModelItemOutcome.Converted, Assert.Single(result.Items).Outcome);
        return await TravelsDungeonSceneGlbTests.MapNodeAsync(
            Assert.Single(Directory.EnumerateFiles(output, "*.glb", SearchOption.AllDirectories)));
    }
}
