using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Travels;
using BethesdaMultitool.Core.Formats.Travels.Generation;
using BethesdaMultitool.Core.Formats.Travels.View;
using Slfx77.Multitool.Core.Documents;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Scene.Travels;

/// <summary>Everything one map model is built from; it holds no install, mount or source type.</summary>
/// <param name="Game">The game's view descriptor.</param>
/// <param name="MapId">The 1-based map id.</param>
/// <param name="Label">The map's display label.</param>
/// <param name="Grid">The map's cells.</param>
/// <param name="Provenance">How the cells were built.</param>
/// <param name="Row">The map's <c>geomin.dat</c> row.</param>
/// <param name="Outside">The cell the game reads at a point past the map's edge, in the map's own coordinates.</param>
/// <param name="Art">The art cut from the install's pictures for this map.</param>
internal sealed record TravelsSceneInputs(
    TravelsViewGame Game,
    int MapId,
    string Label,
    TravelsInteriorGrid Grid,
    TravelsInteriorProvenance Provenance,
    TravelsDungeonLink Row,
    Func<int, int, TravelsCellBits> Outside,
    TravelsSceneArt Art)
{
    /// <summary>
    ///     The map's objects as upright cards (<see cref="TravelsSceneCards" />), or null: without a set the document
    ///     is the map alone, element for element.
    /// </summary>
    public TravelsSceneCardSet? Cards { get; init; }
}

/// <summary>
///     Builds the model of one Stormhold or Dawnstar map as a Shared <see cref="ModelDocument" />: the walls with the
///     game's own tile, the gates and the closing faces at the map's edges, and the floor and ceiling in derived colors.
/// </summary>
/// <remarks>
///     <para>
///         <b>Not the game's geometry.</b> Both games draw their view from pre-drawn wall pictures in ten 18-pixel
///         screen columns and hold no 3D data (S6 5.1); the mesh is a presentation of the cells, stated so in the
///         document's geometry diagnostic. Decoded: the cells and, cut from the install's own pictures, the wall tile
///         and the gate. Derived: the cell size, the wall and eye heights, the floor and ceiling colors. Approximate: the
///         tile repeat across a face, the closing faces, the gate's place on the edge.
///     </para>
///     <para>
///         <b>Shape.</b> Node 0 is the map (children 1 to 3, no mesh); node 1 holds the walls mesh (its primitives, each
///         only when it holds a quad: the walls, the closing faces, the gates), node 2 the floor and node 3 the ceiling.
///         Images and materials 0 to 3 are fixed (wall tile, closing face, floor color, ceiling color); the gate is
///         image and material 4, present only when a gate quad is. Every material is unlit, double-sided and
///         point-sampled (the games copy their pictures unscaled and unblended); a cut with a transparent pixel is
///         masked. The six conventional layer sets are declared with the floor in <c>scene.terrain</c> and the
///         ceiling in <c>scene.ceilings</c>, both relabeled to say the color is derived.
///     </para>
///     <para>
///         <b>The cells.</b> The dungeons' cells come from the port of the games' wall generator, the hub's from its
///         fixed pattern; no file of either game holds a cell. The walls of all 72 dungeons equal the games' own
///         generators (docs/formats/reference/travels-mobile.md, "Stormhold and Dawnstar: generated interiors").
///     </para>
///     <para>
///         <b>Cards.</b> The shape above is the map alone. With a card set (<see cref="TravelsSceneInputs.Cards" />)
///         that holds a card, each object stands as a camera-facing card (<see cref="TravelsSceneCards" />): one image
///         and material per picture after the fixed ones and the gate's, one mesh per picture after the ceiling's, one
///         node per card after node 3 as a child of node 0, the card nodes in <c>scene.markers</c> under its own label,
///         and the cards' sampler as sampler 1. Any set, even one without a card, adds the payload's <c>objects</c>, its
///         shorter <c>notGenerated</c> and the cards diagnostic, and a dungeon's generated text names the kinds that
///         stand as cards ("no object" without a card); the hub's text and the geometry text change only with a card.
///         Without a set none of these is added.
///     </para>
/// </remarks>
internal static class TravelsSceneDocuments
{
    /// <summary>The document's format id.</summary>
    public const string FormatId = "bmt.travels.generated";

    /// <summary>The kind of the document's native row.</summary>
    public const string RowKind = "bmt.travels.generated.map";

    /// <summary>The code of the diagnostic that says how the cells were made.</summary>
    public const string GeneratedDiagnostic = "bmt.travels.generated-map";

    /// <summary>The code of the diagnostic that says what the geometry is and is not.</summary>
    public const string GeometryDiagnostic = "bmt.travels.geometry-assumed";

    /// <summary>The code of the diagnostic that says the floor and ceiling colors are derived.</summary>
    public const string ColorsDiagnostic = "bmt.travels.derived-colors";

    /// <summary>The label of the terrain layer set, which holds the floor.</summary>
    public const string FloorLayerLabel = "terrain: the floor, a derived color";

    /// <summary>The label of the ceilings layer set.</summary>
    public const string CeilingLayerLabel = "ceilings: a derived color";

    /// <summary>The name of the closing faces' primitive.</summary>
    public const string ClosingPrimitiveName = "closing faces (not the game's)";

    /// <summary>The map's node.</summary>
    public const int RootNode = 0;

    /// <summary>The walls node.</summary>
    public const int WallsNode = 1;

    /// <summary>The floor node.</summary>
    public const int FloorNode = 2;

    /// <summary>The ceiling node.</summary>
    public const int CeilingNode = 3;

    /// <summary>The wall tile's image and material.</summary>
    public const int WallImage = 0;

    /// <summary>The closing face's image and material.</summary>
    public const int ClosingImage = 1;

    /// <summary>The floor color's image and material.</summary>
    public const int FloorImage = 2;

    /// <summary>The ceiling color's image and material.</summary>
    public const int CeilingImage = 3;

    /// <summary>The gate's image and material, present only with a gate quad.</summary>
    public const int GateImage = 4;

    private const int WallsMesh = 0;
    private const int FloorMesh = 1;
    private const int CeilingMesh = 2;

    private static readonly int[] RootNodes = [RootNode];
    private static readonly int[] RootChildren = [WallsNode, FloorNode, CeilingNode];
    private static readonly int[] FloorMembers = [FloorNode];
    private static readonly int[] CeilingMembers = [CeilingNode];

    private static readonly string[] NotGenerated =
    [
        "monsters",
        "chests",
        "bags and items",
        "the people as figures (their cells are floor)",
        "neighbor maps past an edge"
    ];

    /// <summary>The one sampler: repeat across a face, clamp vertically, nearest texel both ways.</summary>
    public static SceneSampler Sampler { get; } = new(SceneTextureWrap.Repeat, SceneTextureWrap.ClampToEdge,
        SceneTextureFilter.Nearest, SceneTextureFilter.Nearest);

    /// <summary>Builds the model of one map (see the type remarks).</summary>
    /// <param name="inputs">The inputs.</param>
    /// <param name="cancellationToken">Cancels before the geometry and before the document is assembled.</param>
    /// <returns>The document.</returns>
    /// <exception cref="ArgumentNullException">The inputs or one of their members is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The map id is below 1.</exception>
    /// <exception cref="InvalidDataException">No open cell, or a gate where the game has none.</exception>
    /// <exception cref="OperationCanceledException">The token is canceled.</exception>
    public static ModelDocument Build(TravelsSceneInputs inputs, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(inputs.Game);
        ArgumentNullException.ThrowIfNull(inputs.Label);
        ArgumentNullException.ThrowIfNull(inputs.Grid);
        ArgumentNullException.ThrowIfNull(inputs.Provenance);
        ArgumentNullException.ThrowIfNull(inputs.Row);
        ArgumentNullException.ThrowIfNull(inputs.Outside);
        ArgumentNullException.ThrowIfNull(inputs.Art);
        ArgumentOutOfRangeException.ThrowIfLessThan(inputs.MapId, 1);
        cancellationToken.ThrowIfCancellationRequested();
        var art = inputs.Art;
        var faces = TravelsSceneGeometry.Build(inputs.Grid, inputs.Outside, art.Metrics);
        cancellationToken.ThrowIfCancellationRequested();
        TravelsSceneCut? gate = null;
        if (faces.Gates.Count > 0)
        {
            gate = art.Gate;
        }

        var images = new List<SceneImage>
        {
            TravelsSceneImages.Cut(CutName("wall tile", art.Wall), art.Wall,
                "the game draws these columns of the sheet as the front face two cells ahead"),
            TravelsSceneImages.Cut(CutName("closing face", art.Closing), art.Closing,
                "the game's background in the rows the face two cells ahead covers"),
            TravelsSceneImages.Color("floor (derived color)", art.Floor, art.FloorPicture, art.FloorFirstRow,
                art.FloorLastRow, MeanReason(art.FloorPicture, art.FloorFirstRow, art.FloorLastRow)),
            TravelsSceneImages.Color("ceiling (derived color)", art.Ceiling, art.FloorPicture, 0, art.Wall.Y - 1,
                MeanReason(art.FloorPicture, 0, art.Wall.Y - 1))
        };
        if (gate is not null)
        {
            images.Add(TravelsSceneImages.Cut(CutName("gate", gate), gate,
                "the game draws these columns of the gate picture as a gate two cells ahead"));
        }

        var materials = new List<SceneMaterial>
        {
            Material(images[WallImage].Name, WallImage, art.Wall.HasTransparency),
            Material(images[ClosingImage].Name, ClosingImage, art.Closing.HasTransparency),
            Material(images[FloorImage].Name, FloorImage, false),
            Material(images[CeilingImage].Name, CeilingImage, false)
        };
        if (gate is not null)
        {
            materials.Add(Material(images[GateImage].Name, GateImage, gate.HasTransparency));
        }

        // The cards (TravelsSceneCards): one image, material and mesh per picture in first-use order, after the fixed
        // ones; a map without a card gets none of them.
        var cards = inputs.Cards;
        var carded = cards is { Cards.Length: > 0 };
        var cardMeshes = new List<SceneMesh>();
        if (cards is not null)
        {
            foreach (var picture in cards.Pictures)
            {
                var (image, material, mesh) = TravelsSceneCards.Elements(picture, images.Count);
                images.Add(image);
                materials.Add(material);
                cardMeshes.Add(mesh);
            }
        }

        var wallPrimitives = new List<ScenePrimitive>();
        if (faces.Walls.Count > 0)
        {
            wallPrimitives.Add(Primitive("walls", faces.Walls, WallImage));
        }

        if (faces.Closings.Count > 0)
        {
            wallPrimitives.Add(Primitive(ClosingPrimitiveName, faces.Closings, ClosingImage));
        }

        if (faces.Gates.Count > 0)
        {
            wallPrimitives.Add(Primitive("gates", faces.Gates, GateImage));
        }

        var meshes = new List<SceneMesh>
        {
            new("walls", wallPrimitives),
            new("floor", [Primitive("floor", faces.Floors, FloorImage)]),
            new("ceiling", [Primitive("ceiling", faces.Ceilings, CeilingImage)])
        };
        meshes.AddRange(cardMeshes);
        var label = inputs.Label;
        IEnumerable<int> children = RootChildren;
        var cardNodes = Array.Empty<int>();
        if (cards is not null && carded)
        {
            cardNodes = [.. Enumerable.Range(CeilingNode + 1, cards.Cards.Length)];
            children = [.. RootChildren, .. cardNodes];
        }

        var nodes = new List<SceneNode>
        {
            new(label, Matrix4x4.Identity, children) { Role = SceneNodeRole.Transform },
            new(label + " walls", Matrix4x4.Identity, meshIndex: WallsMesh) { Role = SceneNodeRole.Transform },
            new(label + " floor (derived color)", Matrix4x4.Identity, meshIndex: FloorMesh)
            {
                Role = SceneNodeRole.Transform
            },
            new(label + " ceiling (derived color)", Matrix4x4.Identity, meshIndex: CeilingMesh)
            {
                Role = SceneNodeRole.Transform
            }
        };
        var samplers = new List<SceneSampler> { Sampler };
        if (cards is not null && carded)
        {
            foreach (var card in cards.Cards)
            {
                nodes.Add(TravelsSceneCards.Node(card, CeilingMesh + 1 + card.Picture));
            }

            samplers.Add(TravelsSceneCards.Sampler);
        }

        var scenes = new List<SceneDefinition> { new(label, RootNodes) };
        var sets = new List<SceneLayerSet>();
        foreach (var set in SceneLayerKinds.CreateLayerSets(kind => LayerMembers(kind, cardNodes)))
        {
            sets.Add(Relabel(set, carded));
        }

        var row = new SceneNativeState(new SceneElementRef(SceneElementKind.Document), RowKind, 1,
            Payload(inputs, faces, gate, cards).ToJsonString());
        var diagnostics = new List<SceneDiagnostic>
        {
            new(GeneratedDiagnostic, DocumentText.Raw(GeneratedText(inputs, cards))),
            new(GeometryDiagnostic, DocumentText.Raw(GeometryText(inputs, faces, gate, carded))),
            new(ColorsDiagnostic, DocumentText.Raw(ColorsText(art)))
        };
        if (cards is not null)
        {
            diagnostics.Add(new SceneDiagnostic(TravelsSceneCards.Diagnostic,
                DocumentText.Raw(TravelsSceneCards.DiagnosticText(cards))));
        }

        cancellationToken.ThrowIfCancellationRequested();
        return new ModelDocument(FormatId, label, scenes, nodes, meshes, materials: materials, images: images,
            samplers: samplers, sourceIdentity: SourceIdentity(inputs), diagnostics: diagnostics,
            units: TravelsSceneUnits.Units, sourceBasis: TravelsSceneUnits.Basis, nativeStates: [row],
            layerSets: sets)
        {
            SourceProvenance = new SceneSourceProvenance(RelativePath(inputs), inputs.Grid.Sha256)
        };
    }

    /// <summary>The document's source identity: <c>travels/&lt;game&gt;/map/&lt;id&gt;</c>.</summary>
    /// <param name="inputs">The inputs.</param>
    /// <returns>The identity, such as <c>travels/dawnstar/map/2</c>.</returns>
    public static string SourceIdentity(TravelsSceneInputs inputs)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        return "travels/" + inputs.Game.Title.ToLowerInvariant() + "/map/" +
               inputs.MapId.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>The synthetic relative path of the document's source provenance (no file is read).</summary>
    /// <param name="inputs">The inputs.</param>
    /// <returns>The path, such as <c>generated/travels-dawnstar-map-02</c>.</returns>
    public static string RelativePath(TravelsSceneInputs inputs)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        return "generated/travels-" + inputs.Game.Title.ToLowerInvariant() + "-map-" +
               inputs.MapId.ToString("D2", CultureInfo.InvariantCulture);
    }

    /// <summary>
    ///     A conventional layer set's members: the floor in terrain, the ceiling in ceilings, the card nodes in markers.
    /// </summary>
    /// <param name="kind">The layer kind.</param>
    /// <param name="cards">The card nodes, none without a card.</param>
    /// <returns>The node indices.</returns>
    private static IEnumerable<int> LayerMembers(string kind, int[] cards)
    {
        if (cards.Length > 0 && string.Equals(kind, SceneLayerKinds.Markers, StringComparison.Ordinal))
        {
            return cards;
        }

        if (string.Equals(kind, SceneLayerKinds.Terrain, StringComparison.Ordinal))
        {
            return FloorMembers;
        }

        if (string.Equals(kind, SceneLayerKinds.Ceilings, StringComparison.Ordinal))
        {
            return CeilingMembers;
        }

        return Array.Empty<int>();
    }

    /// <summary>
    ///     A conventional layer set with its display label replaced for the terrain and ceilings sets, and for the
    ///     markers set when it holds cards; the identity, the order, the default and the source kind stay the
    ///     convention's.
    /// </summary>
    /// <param name="set">The conventional set.</param>
    /// <param name="carded">Whether a card stands in the map.</param>
    /// <returns>The set to declare.</returns>
    private static SceneLayerSet Relabel(SceneLayerSet set, bool carded)
    {
        if (carded &&
            string.Equals(set.Id, SceneLayerKinds.LayerId(SceneLayerKinds.Markers), StringComparison.Ordinal))
        {
            return new SceneLayerSet(set.Id, TravelsSceneCards.MarkersLayerLabel, set.Members, set.DefaultOn,
                set.SourceKind);
        }

        if (string.Equals(set.Id, SceneLayerKinds.LayerId(SceneLayerKinds.Terrain), StringComparison.Ordinal))
        {
            return new SceneLayerSet(set.Id, FloorLayerLabel, set.Members, set.DefaultOn, set.SourceKind);
        }

        if (string.Equals(set.Id, SceneLayerKinds.LayerId(SceneLayerKinds.Ceilings), StringComparison.Ordinal))
        {
            return new SceneLayerSet(set.Id, CeilingLayerLabel, set.Members, set.DefaultOn, set.SourceKind);
        }

        return set;
    }

    /// <summary>The name of a cut image and its material.</summary>
    /// <param name="what">What the cut is.</param>
    /// <param name="cut">The cut.</param>
    /// <returns>The name, such as <c>wall tile (wallsi.png x 0-35, y 8-145)</c>.</returns>
    private static string CutName(string what, TravelsSceneCut cut)
    {
        return string.Create(CultureInfo.InvariantCulture,
            $"{what} ({cut.Picture} x {cut.X}-{cut.LastColumn}, y {cut.Y}-{cut.LastRow})");
    }

    /// <summary>The reason of a derived color.</summary>
    /// <param name="picture">The picture.</param>
    /// <param name="first">The first row.</param>
    /// <param name="last">The last row.</param>
    /// <returns>The reason.</returns>
    private static string MeanReason(string picture, int first, int last)
    {
        return string.Create(CultureInfo.InvariantCulture, $"the mean color of {picture} rows {first} to {last}");
    }

    /// <summary>An unlit, double-sided material bound to one image and the one sampler.</summary>
    /// <param name="name">The name.</param>
    /// <param name="image">The image index.</param>
    /// <param name="transparent">Whether the image has a transparent pixel (masked) or not (opaque).</param>
    /// <returns>The material.</returns>
    private static SceneMaterial Material(string name, int image, bool transparent)
    {
        var mode = SceneAlphaMode.Opaque;
        if (transparent)
        {
            mode = SceneAlphaMode.Mask;
        }

        return new SceneMaterial(name, Vector4.One, new SceneTextureBinding(image, 0), alphaMode: mode,
            alphaCutoff: 0.5f, doubleSided: true, unlit: true);
    }

    /// <summary>A primitive of quads: four vertices a quad in a, b, c, d order, triangles a b c and a c d.</summary>
    /// <param name="name">The name.</param>
    /// <param name="quads">The quads.</param>
    /// <param name="material">The material index.</param>
    /// <returns>The primitive, with flat normals.</returns>
    private static ScenePrimitive Primitive(string name, IReadOnlyList<TravelsSceneQuad> quads, int material)
    {
        var vertices = new SceneVertex[4 * quads.Count];
        var indices = new int[6 * quads.Count];
        for (var k = 0; k < quads.Count; k++)
        {
            var quad = quads[k];
            vertices[4 * k] = new SceneVertex(quad.A, quad.Normal, Vector4.One, quad.UvA);
            vertices[4 * k + 1] = new SceneVertex(quad.B, quad.Normal, Vector4.One, quad.UvB);
            vertices[4 * k + 2] = new SceneVertex(quad.C, quad.Normal, Vector4.One, quad.UvC);
            vertices[4 * k + 3] = new SceneVertex(quad.D, quad.Normal, Vector4.One, quad.UvD);
            indices[6 * k] = 4 * k;
            indices[6 * k + 1] = 4 * k + 1;
            indices[6 * k + 2] = 4 * k + 2;
            indices[6 * k + 3] = 4 * k;
            indices[6 * k + 4] = 4 * k + 2;
            indices[6 * k + 5] = 4 * k + 3;
        }

        return new ScenePrimitive(name, vertices, indices, materialIndex: material, normalMode: SceneNormalMode.Flat)
        {
            NormalProvenance = new SceneNormalProvenance(SceneNormalProvenanceKind.Flat)
        };
    }

    /// <summary>The native row's payload: the map, how its cells were made, every cut and derived number.</summary>
    /// <param name="inputs">The inputs.</param>
    /// <param name="faces">The quads.</param>
    /// <param name="gate">The gate cut the document holds, or null.</param>
    /// <param name="cards">The card set, or null.</param>
    /// <returns>The payload.</returns>
    private static JsonObject Payload(TravelsSceneInputs inputs, TravelsSceneFaces faces, TravelsSceneCut? gate,
        TravelsSceneCardSet? cards)
    {
        var art = inputs.Art;
        var row = inputs.Row;
        JsonObject? gateNode = null;
        if (gate is not null)
        {
            gateNode = CutNode(gate);
            gateNode["bottom"] = art.GateBottom;
            gateNode["top"] = art.GateTop;
        }

        var payload = new JsonObject
        {
            ["document"] = "travels/dungeon/" + inputs.MapId.ToString(CultureInfo.InvariantCulture),
            ["game"] = inputs.Game.Title,
            ["map"] = inputs.MapId,
            ["label"] = inputs.Label,
            ["size"] = inputs.Grid.Size,
            ["provenance"] = nameof(SceneValueProvenance.ReverseEngineered),
            ["rule"] = inputs.Provenance.RuleId,
            ["seed"] = inputs.Provenance.Seed,
            ["drawCount"] = inputs.Provenance.DrawCount,
            ["attempts"] = inputs.Provenance.Attempts,
            ["gridSha256"] = inputs.Grid.Sha256,
            ["geomin"] = new JsonArray(row.North, row.East, row.South, row.West, row.ExitDirection,
                row.ReturnDirection),
            ["frame"] = TravelsSceneUnits.FrameRuleId,
            ["cellUnits"] = new JsonObject
            {
                ["value"] = TravelsSceneUnits.CellUnits,
                ["provenance"] = "derived",
                ["rule"] = "eight 18-pixel columns: the front face two cells ahead"
            },
            ["metersPerCell"] = new JsonObject
            {
                ["value"] = TravelsSceneUnits.MetersPerCell,
                ["provenance"] = "assumed"
            },
            ["wallHeight"] = new JsonObject
            {
                ["value"] = art.WallHeight,
                ["provenance"] = "derived",
                ["rule"] = TravelsSceneArt.WallHeightRule
            },
            ["eyeHeight"] = new JsonObject
            {
                ["value"] = art.EyeHeight,
                ["provenance"] = "derived",
                ["rule"] = TravelsSceneArt.EyeHeightRule,
                ["farRows"] = new JsonArray(art.FarFirstRow, art.FarLastRow)
            },
            ["wall"] = CutNode(art.Wall),
            ["closing"] = CutNode(art.Closing),
            ["gate"] = gateNode,
            ["ceiling"] = ColorNode(art.FloorPicture, 0, art.Wall.Y - 1, art.Ceiling),
            ["floor"] = ColorNode(art.FloorPicture, art.FloorFirstRow, art.FloorLastRow, art.Floor),
            ["faces"] = new JsonObject
            {
                ["walls"] = faces.Walls.Count,
                ["gates"] = faces.Gates.Count,
                ["closings"] = faces.Closings.Count,
                ["floors"] = faces.Floors.Count,
                ["ceilings"] = faces.Ceilings.Count
            },
            ["notGenerated"] = new JsonArray(NotGenerated.Select(static item => (JsonNode?)item).ToArray())
        };
        if (cards is not null)
        {
            payload["notGenerated"] = new JsonArray(TravelsSceneCards.NotGenerated(cards)
                .Select(static item => (JsonNode?)item).ToArray());
            payload["objects"] = TravelsSceneCards.PayloadNode(cards);
        }

        return payload;
    }

    /// <summary>A cut as a payload object.</summary>
    /// <param name="cut">The cut.</param>
    /// <returns>The object.</returns>
    private static JsonObject CutNode(TravelsSceneCut cut)
    {
        return new JsonObject
        {
            ["picture"] = cut.Picture,
            ["x"] = cut.X,
            ["y"] = cut.Y,
            ["width"] = cut.Width,
            ["height"] = cut.Height,
            ["pictureRgbaSha256"] = cut.PictureSha256,
            ["transparent"] = cut.HasTransparency
        };
    }

    /// <summary>A derived color as a payload object.</summary>
    /// <param name="picture">The picture the color is the mean of.</param>
    /// <param name="first">The first row.</param>
    /// <param name="last">The last row.</param>
    /// <param name="color">The color.</param>
    /// <returns>The object.</returns>
    private static JsonObject ColorNode(string picture, int first, int last, TravelsSceneColor color)
    {
        return new JsonObject
        {
            ["recipe"] = TravelsSceneArt.ColorRecipe,
            ["picture"] = picture,
            ["rows"] = new JsonArray(first, last),
            ["rgb"] = new JsonArray(color.R, color.G, color.B)
        };
    }

    /// <summary>The text of the diagnostic that says how the cells were made.</summary>
    /// <param name="inputs">The inputs.</param>
    /// <param name="cards">The card set, or null.</param>
    /// <returns>The text.</returns>
    private static string GeneratedText(TravelsSceneInputs inputs, TravelsSceneCardSet? cards)
    {
        var title = inputs.Game.Title;
        var size = inputs.Grid.Size;
        var provenance = inputs.Provenance;
        if (inputs.MapId == TravelsDungeonLayout.HubId)
        {
            // S4 1.1 and 2.1: the hub is never generated; the game builds a fixed pattern.
            var hubTail = "Not drawn: the people (their cells are floor here) and anything the game writes while " +
                          "it runs.";
            if (cards is { Cards.Length: > 0 })
            {
                hubTail = TravelsSceneCards.HubTail;
            }

            return string.Create(CultureInfo.InvariantCulture,
                $"{title} map 1 ({inputs.Label}), {size} x {size} cells: the hub's fixed pattern as the game " +
                $"builds it for a new session (rule {provenance.RuleId}); grid SHA-256 {inputs.Grid.Sha256} " +
                $"(x outer, y inner). No file of the game holds a cell. {hubTail}");
        }

        // S2 3.3: after the walls only the walls and the special cell are written.
        var tail = "Not generated: monsters, chests, bags and items; the people's cells are drawn as floor.";
        if (cards is not null)
        {
            tail = TravelsSceneCards.GeneratedTail(cards);
        }

        return string.Create(CultureInfo.InvariantCulture,
            $"{title} map {inputs.MapId} ({inputs.Label}), {size} x {size} cells, generated as the game " +
            $"generates it: a port of its wall generator (java.util.Random seeded with {provenance.Seed}, rule " +
            $"{provenance.RuleId}, {provenance.DrawCount} draws); grid SHA-256 {inputs.Grid.Sha256} (x outer, " +
            $"y inner). No file of the game holds a cell. {tail}");
    }

    /// <summary>The text of the diagnostic that says what the geometry is and is not.</summary>
    /// <param name="inputs">The inputs.</param>
    /// <param name="faces">The quads.</param>
    /// <param name="gate">The gate cut the document holds, or null.</param>
    /// <param name="carded">Whether a card stands in the map.</param>
    /// <returns>The text.</returns>
    private static string GeometryText(TravelsSceneInputs inputs, TravelsSceneFaces faces, TravelsSceneCut? gate,
        bool carded)
    {
        var art = inputs.Art;
        var wall = art.Wall;
        var title = inputs.Game.Title;
        var repeat = (float)TravelsSceneUnits.CellUnits / wall.Width;

        // S6 5.1: the view is ten 18-pixel columns of pre-drawn pictures.
        var text = string.Create(CultureInfo.InvariantCulture,
            $"This mesh is not evidence that the game's art was polygonal: {title} draws its view from " +
            $"pre-drawn wall pictures in ten 18-pixel screen columns and holds no 3D data. ");

        // S2 3.3; S6 6.2, 8.
        text += string.Create(CultureInfo.InvariantCulture,
            $"Decoded: the cells (a cell with the rock bit is solid, every other cell is floor) and, cut from " +
            $"the install's own pictures, the wall tile ({wall.Picture} columns {wall.X} to {wall.LastColumn}, " +
            $"rows {wall.Y} to {wall.LastRow})");
        if (gate is not null)
        {
            text += string.Create(CultureInfo.InvariantCulture,
                $" and the gate ({gate.Picture} columns {gate.X} to {gate.LastColumn}, rows {gate.Y} to " +
                $"{gate.LastRow}, drawn {TravelsViewTable.GateTop} rows down)");
        }

        text += ". ";
        text += string.Create(CultureInfo.InvariantCulture,
            $"Derived: {TravelsSceneUnits.CellUnits} units a cell (the front face two cells ahead spans eight " +
            $"18-pixel columns); the wall {art.WallHeight} units high (that tile's opaque rows); the eye " +
            $"{art.EyeHeight:0.###} units above the floor (where the top and bottom edges of the faces two and " +
            $"three cells ahead, rows {wall.Y} to {wall.LastRow} and {art.FarFirstRow} to {art.FarLastRow}, would " +
            $"meet); the floor and ceiling colors ({TravelsSceneArt.ColorRecipe}). ");
        text += "Assumed: 2 m a cell. ";

        // S5 1.4; S6 5.2, 5.5, 8 items 4 and 5: the repeats and the gate's place are approximations.
        text += string.Create(CultureInfo.InvariantCulture,
            $"Approximate: the tile repeats {repeat:0.##} times across a cell face, but the game repeats its " +
            $"front tiles a different number of times at each distance; {faces.Closings.Count} closing faces " +
            $"stand where a passage leaves the map and show the background picture's rows {wall.Y} to " +
            $"{wall.LastRow} ({art.FloorPicture}), not the next map");
        if (faces.Gates.Count > 0)
        {
            text += string.Create(CultureInfo.InvariantCulture,
                $"; {faces.Gates.Count} gates stand at the map edge, one cell nearer than the game draws them " +
                $"(the game draws the near face of the second cell past the edge, in the map beyond), and look " +
                $"the same from the side, where the game draws none");
        }

        text += ". ";
        text += "Unresolved: the game's camera (its screen shrinks walls linearly with distance, so no " +
                "perspective camera reproduces it). ";

        // S6 9.1; S6 [J] 6.
        var notModeled = "objects, monsters and people";
        if (carded)
        {
            notModeled = TravelsSceneCards.NotModeled;
        }

        text += string.Create(CultureInfo.InvariantCulture,
            $"Not modeled: {notModeled}, the neighbor maps past an edge, and the player states " +
            $"that change the background (Blind, {inputs.Game.StatusFourName}). Declared unlit and point-sampled, " +
            $"as the game copies its pictures unscaled and unblended.");
        return text;
    }

    /// <summary>The text of the diagnostic that says the floor and ceiling colors are derived.</summary>
    /// <param name="art">The art.</param>
    /// <returns>The text.</returns>
    private static string ColorsText(TravelsSceneArt art)
    {
        var ceiling = art.Ceiling;
        var floor = art.Floor;

        // S6 3 item 3 (the background is five copies of the floor picture); S6 1.2 (view rows 0 to 155).
        return string.Create(CultureInfo.InvariantCulture,
            $"Floor and ceiling are DERIVED flat colors, not the game's art: the game has no floor or ceiling " +
            $"picture and draws one background picture behind its walls. Recipe {TravelsSceneArt.ColorRecipe}: the " +
            $"ceiling is the mean color of {art.FloorPicture} rows 0 to {art.Wall.Y - 1}, the rows above the front " +
            $"face two cells ahead, ({ceiling.R}, {ceiling.G}, {ceiling.B}); the floor is the mean of rows " +
            $"{art.FloorFirstRow} to {art.FloorLastRow}, the rows below that face down to the view's last row, " +
            $"({floor.R}, {floor.G}, {floor.B}); each channel is the mean over every pixel of those rows, rounded " +
            $"half up. A presentation choice.");
    }
}
