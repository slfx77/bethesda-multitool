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

    /// <summary>
    ///     The edges whose closing faces or gates the model leaves out because the 3D view shows the map beyond there
    ///     (<see cref="TravelsSceneOpenings" />), or null: without them the document is the map alone, as a model
    ///     export holds it.
    /// </summary>
    public TravelsSceneOpenings? Openings { get; init; }

    /// <summary>
    ///     The fade of the model's wall sheet (<see cref="TravelsSceneFade" />), or null: with it every picture is
    ///     drawn twice, as it is and faded (D9), each copy under its own layer set; without it the document is
    ///     today's, element for element.
    /// </summary>
    public TravelsSceneFadeSheet? Fade { get; init; }

    /// <summary>
    ///     Why a source attached to a palette light registry draws no fade (its tables exceed the environment's
    ///     bounds), or null; without a <see cref="Fade" /> the fog diagnostic then states it.
    /// </summary>
    public string? FadeRefusal { get; init; }

    /// <summary>
    ///     Whether every quad is cut into slices a sixth of a cell long (<see cref="TravelsSceneSlices" />) for the game's
    ///     depth scale; false, the default, keeps one quad a face.
    /// </summary>
    public bool Sliced { get; init; }

    /// <summary>
    ///     Whether the floor and ceiling start switched off because the scene shows the game's own background behind the
    ///     walls instead (the game's depth scale, Core/Worlds/Travels/TravelsGameBackground); false, the default, shows them.
    /// </summary>
    public bool GameBackground { get; init; }
}

/// <summary>
///     Builds the model of one Stormhold or Dawnstar map as a Shared <see cref="ModelDocument" />: the walls with the
///     game's own tile, the gates and the closing faces at the map's edges, and the floor and ceiling as derived tiles.
/// </summary>
/// <remarks>
///     <para>
///         <b>Not the game's geometry.</b> Both games draw their view from pre-drawn wall pictures in ten 18-pixel
///         screen columns and hold no 3D data (S6 5.1); the mesh is a presentation of the cells, stated so in the
///         document's geometry diagnostic. Decoded: the cells and, cut from the install's own pictures, the gate and
///         the wall tile of a cut face (Stormhold's face two cells ahead; on a Dawnstar sheet whose flattening is
///         refused, its far wall). Derived: the cell size, the wall and eye heights, the horizon, the floor and
///         ceiling tiles, and on a sheet whose wall is flattened the wall tile, the game's side wall flattened by this
///         app (<see cref="TravelsSceneWallFace" />). Approximate: the wall tile's repeat across a face
///         (<see cref="TravelsSceneMetrics.WallRepeat" />: the game's count four cells ahead for a cut face, a
///         presentation choice for a flattened one), the closing faces, the gate's place on the edge.
///     </para>
///     <para>
///         <b>Shape.</b> Node 0 is the map (children 1 to 3, no mesh); node 1 holds the walls mesh (its primitives, each
///         only when it holds a quad: the walls, the closing faces, the gates), node 2 the floor and node 3 the ceiling.
///         Images and materials 0 to 3 are fixed (wall tile, closing face, floor tile, ceiling tile); the gate is
///         image and material 4, present only when a gate quad is. Every material is unlit, double-sided and
///         point-sampled (the games copy their pictures unscaled and unblended); a cut with a transparent pixel is
///         masked. The six conventional layer sets are declared with the floor in <c>scene.terrain</c> and the
///         ceiling in <c>scene.ceilings</c>, both relabeled to say the tile is derived.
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
///     <para>
///         <b>Openings.</b> With openings (<see cref="TravelsSceneInputs.Openings" />, the 3D view's model of a map
///         beside its neighbors) the geometry leaves out the opened edges' closing faces or gates, the payload gains
///         <c>openings</c>, the openings diagnostic (<see cref="TravelsSceneOpenings.Diagnostic" />) is added after
///         every other but the flattened wall's,
///         and the geometry text no longer lists the neighbor maps as not modeled; without openings, or with
///         openings that open nothing, none of these changes, so a model export is the map alone. The sentence
///         is a diagnostic of its own because, joined to the geometry text, it passed the 2,048 characters above
///         which Shared's export omits a diagnostic (measured: 2,150 with the carded phrase).
///     </para>
///     <para>
///         <b>Fog</b> (D9). With a fade (<see cref="TravelsSceneInputs.Fade" />, given by a source attached to a
///         palette light registry) every picture is drawn twice. Everything above is the plain copy, unchanged; the
///         faded copy is appended after it: per plain image a palettized copy and a material carrying a Shared palette
///         light program (<see cref="TravelsSceneFade" />), or the plain material itself for a picture of more colors
///         than a palette holds; the walls, floor and ceiling meshes and one mesh per card picture again, bound to the
///         faded materials; a plain group node holding nodes 1 to 3 and the card nodes and a faded group node holding
///         their faded twins, which become node 0's two children. The plain group is the one member of
///         <c>travels.fog.plain</c>, the faded group of <c>travels.fog.faded</c> (<see cref="TravelsSceneFog" />),
///         and the floor, ceiling and markers sets name both copies' leaves. The payload's <c>fog</c> and the fog
///         diagnostic say what is drawn; without a fade, a refusal is stated in that diagnostic instead.
///     </para>
///     <para>
///         <b>The flattened wall</b> (<see cref="TravelsSceneWallFace" />, a sheet whose table entry flattens it). Image
///         0 is the side wall flattened, the brick tile evened (recipe <see cref="TravelsSceneSideWall.Recipe" />) or
///         the ice tile followed by its mirror image (recipe <see cref="TravelsSceneIceWall.Recipe" />), opaque, so
///         material 0 is opaque; the payload's <c>wallFace</c> holds its numbers, the geometry text names it among the
///         derived parts and gives the repeat as a presentation choice, the fog diagnostic states its own P (for the
///         ice, which is its own brightness reference, P is stated and not applied), and a diagnostic of its own
///         (<see cref="FlattenedWallDiagnostic" />) says how it was made. That diagnostic is the last, so no committed
///         index moves, and the geometry text stays about as long (it loses the wall tile's decoded clause and the
///         count's reason). A cut face of a sheet whose flattening was refused keeps the cut's image, texts and
///         diagnostics; the refusal's words go into its image's reason and the payload's <c>wallFace.flattening</c>.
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

    /// <summary>The code of the diagnostic that says the floor and ceiling tiles are derived.</summary>
    public const string FloorCeilingDiagnostic = "bmt.travels.derived-floor-ceiling";

    /// <summary>The code of the diagnostic that says how a flattened wall tile was made.</summary>
    public const string FlattenedWallDiagnostic = "bmt.travels.flattened-wall";

    /// <summary>The label of the terrain layer set, which holds the floor.</summary>
    public const string FloorLayerLabel = "terrain: the floor, a derived tile";

    /// <summary>The label of the ceilings layer set.</summary>
    public const string CeilingLayerLabel = "ceilings: a derived tile";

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

    /// <summary>The floor tile's image and material.</summary>
    public const int FloorImage = 2;

    /// <summary>The ceiling tile's image and material.</summary>
    public const int CeilingImage = 3;

    /// <summary>The gate's image and material, present only with a gate quad.</summary>
    public const int GateImage = 4;

    private const int WallsMesh = 0;
    private const int FloorMesh = 1;
    private const int CeilingMesh = 2;

    // D9: the faded group's children follow it: its walls, floor and ceiling nodes, then one node per card.
    private const int FadedWallsOffset = 1;
    private const int FadedFloorOffset = 2;
    private const int FadedCeilingOffset = 3;
    private const int FadedCardsOffset = 4;

    // D9: the faded walls, floor and ceiling meshes precede the faded card meshes.
    private const int FadedSceneryMeshes = 3;

    // D9 ruling 3: the ice sheet, whose far colors move toward blue, which the fade (to black) does not draw.
    private const string IceSheet = "wallsi.png";

    // Within this a picture's brightness counts as the reference tile's own (P = 1).
    private const double PictureTolerance = 1e-9;

    private const string NotFadedOpening = " Not faded (more colors than a palette holds): ";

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
        var faces = TravelsSceneGeometry.Build(inputs.Grid, inputs.Outside, art.Metrics, inputs.Openings);
        if (inputs.Sliced)
        {
            faces = TravelsSceneSlices.Slice(faces);
        }

        cancellationToken.ThrowIfCancellationRequested();
        TravelsSceneCut? gate = null;
        if (faces.Gates.Count > 0)
        {
            gate = art.Gate;
        }

        var images = new List<SceneImage>
        {
            WallTileImage(art),
            TravelsSceneImages.Cut(CutName("closing face", art.Closing), art.Closing,
                "the game's background in the rows the face two cells ahead covers"),
            TravelsSceneImages.Tile(TileName("floor", art.FloorTile), art.FloorTile,
                "the background picture's rows two to three cells ahead below the horizon, unprojected"),
            TravelsSceneImages.Tile(TileName("ceiling", art.CeilingTile), art.CeilingTile,
                "the background picture's rows two to three cells ahead above the horizon, unprojected")
        };
        if (gate is not null)
        {
            images.Add(TravelsSceneImages.Cut(CutName("gate", gate), gate,
                "the game draws these columns of the gate picture as a gate two cells ahead"));
        }

        var materials = new List<SceneMaterial>
        {
            Material(images[WallImage].Name, WallImage, art.WallFace.HasTransparency),
            Material(images[ClosingImage].Name, ClosingImage, art.Closing.HasTransparency),
            Material(images[FloorImage].Name, FloorImage, art.FloorTile.HasTransparency),
            Material(images[CeilingImage].Name, CeilingImage, art.CeilingTile.HasTransparency)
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

        // D9: with a fade every picture is drawn twice; the faded copy is appended after everything the map alone
        // holds, so the plain copy keeps today's indices.
        int? fadedMesh = null;
        if (inputs.Fade is { } fadeSheet)
        {
            fadedMesh = Fog(fadeSheet, faces, gate, cards, images, materials, meshes);
        }

        var label = inputs.Label;
        IEnumerable<int> children = RootChildren;
        var cardNodes = Array.Empty<int>();
        if (cards is not null && carded)
        {
            cardNodes = [.. Enumerable.Range(CeilingNode + 1, cards.Cards.Length)];
            children = [.. RootChildren, .. cardNodes];
        }

        // D9: the plain group node follows the card nodes and the faded group node follows it; node 0 holds the two.
        var plainChildren = children;
        int? fadedGroup = null;
        if (fadedMesh is not null)
        {
            var plainGroup = CeilingNode + 1 + cardNodes.Length;
            fadedGroup = plainGroup + 1;
            children = [plainGroup, plainGroup + 1];
        }

        var nodes = new List<SceneNode>
        {
            new(label, Matrix4x4.Identity, children) { Role = SceneNodeRole.Transform },
            new(label + " walls", Matrix4x4.Identity, meshIndex: WallsMesh) { Role = SceneNodeRole.Transform },
            new(label + " floor (derived tile)", Matrix4x4.Identity, meshIndex: FloorMesh)
            {
                Role = SceneNodeRole.Transform
            },
            new(label + " ceiling (derived tile)", Matrix4x4.Identity, meshIndex: CeilingMesh)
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

        if (fadedGroup is { } fadedNode && fadedMesh is { } firstFadedMesh)
        {
            nodes.Add(new SceneNode(label + " as drawn", Matrix4x4.Identity, plainChildren)
            {
                Role = SceneNodeRole.Transform
            });
            nodes.Add(new SceneNode(label + " fogged", Matrix4x4.Identity,
                Enumerable.Range(fadedNode + FadedWallsOffset, FadedCardsOffset - FadedWallsOffset + cardNodes.Length))
            {
                Role = SceneNodeRole.Transform
            });
            nodes.Add(new SceneNode(label + " walls (fog)", Matrix4x4.Identity, meshIndex: firstFadedMesh)
            {
                Role = SceneNodeRole.Transform
            });
            nodes.Add(new SceneNode(label + " floor (derived tile, fog)", Matrix4x4.Identity,
                meshIndex: firstFadedMesh + 1)
            {
                Role = SceneNodeRole.Transform
            });
            nodes.Add(new SceneNode(label + " ceiling (derived tile, fog)", Matrix4x4.Identity,
                meshIndex: firstFadedMesh + 2)
            {
                Role = SceneNodeRole.Transform
            });
            if (cards is not null && carded)
            {
                foreach (var card in cards.Cards)
                {
                    nodes.Add(TravelsSceneCards.Node(card, firstFadedMesh + FadedSceneryMeshes + card.Picture));
                }
            }
        }

        var scenes = new List<SceneDefinition> { new(label, RootNodes) };
        var sets = new List<SceneLayerSet>();
        foreach (var set in SceneLayerKinds.CreateLayerSets(kind => LayerMembers(kind, cardNodes, fadedGroup)))
        {
            sets.Add(Relabel(set, carded, inputs.GameBackground));
        }

        if (fadedGroup is { } fogGroup)
        {
            sets.Add(TravelsSceneFog.PlainLayer(fogGroup - 1));
            sets.Add(TravelsSceneFog.FadedLayer(fogGroup));
        }

        var row = new SceneNativeState(new SceneElementRef(SceneElementKind.Document), RowKind, 1,
            Payload(inputs, faces, gate, cards).ToJsonString());
        var diagnostics = new List<SceneDiagnostic>
        {
            new(GeneratedDiagnostic, DocumentText.Raw(GeneratedText(inputs, cards))),
            new(GeometryDiagnostic, DocumentText.Raw(GeometryText(inputs, faces, gate, carded))),
            new(FloorCeilingDiagnostic, DocumentText.Raw(TilesText(art)))
        };
        if (cards is not null)
        {
            diagnostics.Add(new SceneDiagnostic(TravelsSceneCards.Diagnostic,
                DocumentText.Raw(TravelsSceneCards.DiagnosticText(cards))));
        }

        // D9: what the fog is, or why an attached source draws none.
        if (inputs.Fade is { } drawnFade)
        {
            diagnostics.Add(new SceneDiagnostic(TravelsSceneFog.Diagnostic,
                DocumentText.Raw(FogText(drawnFade, art.WallFace))));
        }
        else if (inputs.FadeRefusal is { } refusal)
        {
            diagnostics.Add(new SceneDiagnostic(TravelsSceneFog.Diagnostic,
                DocumentText.Raw(RefusedFogText(refusal))));
        }

        // D6: a diagnostic of its own, the last but the flattened wall's. Joined to the geometry text it passed the
        // 2,048 characters above which Shared's export omits a diagnostic.
        if (inputs.Openings is { IsNone: false } opened)
        {
            diagnostics.Add(new SceneDiagnostic(TravelsSceneOpenings.Diagnostic,
                DocumentText.Raw(TravelsSceneOpenings.Sentence(opened, inputs.Game.Game, faces.Gates.Count))));
        }

        // How a flattened wall was made: a diagnostic of its own and the last, so no committed index moves and the
        // geometry text keeps within Shared's 2,048 characters.
        if (art.WallFace.Kind != TravelsSceneWallFaceKind.Cut)
        {
            diagnostics.Add(new SceneDiagnostic(FlattenedWallDiagnostic,
                DocumentText.Raw(FlattenedWallText(art.WallFace, inputs.Fade?.ReadsSideArt == true))));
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
    /// <param name="fadedGroup">
    ///     The faded group node (D9), whose faded floor, ceiling and card nodes the sets name too, or null without a
    ///     fade.
    /// </param>
    /// <returns>The node indices.</returns>
    private static int[] LayerMembers(string kind, int[] cards, int? fadedGroup)
    {
        if (cards.Length > 0 && string.Equals(kind, SceneLayerKinds.Markers, StringComparison.Ordinal))
        {
            if (fadedGroup is { } markersGroup)
            {
                return [.. cards, .. Enumerable.Range(markersGroup + FadedCardsOffset, cards.Length)];
            }

            return cards;
        }

        if (string.Equals(kind, SceneLayerKinds.Terrain, StringComparison.Ordinal))
        {
            if (fadedGroup is { } terrainGroup)
            {
                return [FloorNode, terrainGroup + FadedFloorOffset];
            }

            return FloorMembers;
        }

        if (string.Equals(kind, SceneLayerKinds.Ceilings, StringComparison.Ordinal))
        {
            if (fadedGroup is { } ceilingsGroup)
            {
                return [CeilingNode, ceilingsGroup + FadedCeilingOffset];
            }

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
    /// <param name="gameBackground">Whether the floor and ceiling start off (the game's own background shows instead).</param>
    /// <returns>The set to declare.</returns>
    private static SceneLayerSet Relabel(SceneLayerSet set, bool carded, bool gameBackground)
    {
        if (carded &&
            string.Equals(set.Id, SceneLayerKinds.LayerId(SceneLayerKinds.Markers), StringComparison.Ordinal))
        {
            return new SceneLayerSet(set.Id, TravelsSceneCards.MarkersLayerLabel, set.Members, set.DefaultOn,
                set.SourceKind);
        }

        if (string.Equals(set.Id, SceneLayerKinds.LayerId(SceneLayerKinds.Terrain), StringComparison.Ordinal))
        {
            return new SceneLayerSet(set.Id, FloorLayerLabel, set.Members, set.DefaultOn && !gameBackground,
                set.SourceKind);
        }

        if (string.Equals(set.Id, SceneLayerKinds.LayerId(SceneLayerKinds.Ceilings), StringComparison.Ordinal))
        {
            return new SceneLayerSet(set.Id, CeilingLayerLabel, set.Members, set.DefaultOn && !gameBackground,
                set.SourceKind);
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

    /// <summary>The name of a tile image and its material, its smaller picture row first.</summary>
    /// <param name="what">"floor" or "ceiling".</param>
    /// <param name="tile">The tile.</param>
    /// <returns>The name, such as <c>floor tile (floorIce.png y 110-145, unprojected)</c>.</returns>
    private static string TileName(string what, TravelsSceneTile tile)
    {
        var first = Math.Min(tile.FarRow, tile.NearRow);
        var last = Math.Max(tile.FarRow, tile.NearRow);
        return string.Create(CultureInfo.InvariantCulture,
            $"{what} tile ({tile.Picture} y {first}-{last}, unprojected)");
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

    /// <summary>
    ///     Appends the faded copy (D9, see the type remarks): for each plain image k a legacy palettized image and a
    ///     programmed material when its picture faded, else nothing (the faded copy then draws the plain material k);
    ///     then the faded walls, floor and ceiling meshes and one mesh per card picture, bound to those materials.
    /// </summary>
    /// <param name="fade">The fade of the model's wall sheet.</param>
    /// <param name="faces">The quads.</param>
    /// <param name="gate">The gate cut the document holds, or null.</param>
    /// <param name="cards">The card set, or null.</param>
    /// <param name="images">The plain images, to which the faded ones are appended.</param>
    /// <param name="materials">The plain materials, to which the faded ones are appended.</param>
    /// <param name="meshes">The plain meshes, to which the faded ones are appended.</param>
    /// <returns>The index of the first faded mesh, the walls'.</returns>
    private static int Fog(TravelsSceneFadeSheet fade, TravelsSceneFaces faces, TravelsSceneCut? gate,
        TravelsSceneCardSet? cards, List<SceneImage> images, List<SceneMaterial> materials, List<SceneMesh> meshes)
    {
        var sources = new List<TravelsSceneFadeMaterial?> { fade.WallFace, fade.Closing, fade.Floor, fade.Ceiling };
        if (gate is not null)
        {
            sources.Add(fade.Gate);
        }

        var firstCard = sources.Count;
        if (cards is not null)
        {
            foreach (var picture in cards.Pictures)
            {
                sources.Add(fade.Card(picture.Name));
            }
        }

        var faded = new int[sources.Count];
        for (var plain = 0; plain < sources.Count; plain++)
        {
            if (sources[plain] is not { } material)
            {
                faded[plain] = plain;
                continue;
            }

            var name = images[plain].Name + " (fog)";
            var sampler = 0;
            if (plain >= firstCard)
            {
                sampler = TravelsSceneCards.SamplerIndex;
            }

            images.Add(new SceneImage(name, material.Image.Png));
            faded[plain] = materials.Count;
            materials.Add(ScenePaletteLightMaterials.Create(name, new SceneTextureBinding(images.Count - 1, sampler),
                material.Program, doubleSided: true));
        }

        var first = meshes.Count;
        var wallPrimitives = new List<ScenePrimitive>();
        if (faces.Walls.Count > 0)
        {
            wallPrimitives.Add(Primitive("walls", faces.Walls, faded[WallImage]));
        }

        if (faces.Closings.Count > 0)
        {
            wallPrimitives.Add(Primitive(ClosingPrimitiveName, faces.Closings, faded[ClosingImage]));
        }

        if (faces.Gates.Count > 0)
        {
            wallPrimitives.Add(Primitive("gates", faces.Gates, faded[GateImage]));
        }

        meshes.Add(new SceneMesh("walls (fog)", wallPrimitives));
        meshes.Add(new SceneMesh("floor (fog)", [Primitive("floor", faces.Floors, faded[FloorImage])]));
        meshes.Add(new SceneMesh("ceiling (fog)", [Primitive("ceiling", faces.Ceilings, faded[CeilingImage])]));
        if (cards is not null)
        {
            for (var index = 0; index < cards.Pictures.Length; index++)
            {
                meshes.Add(TravelsSceneCards.Mesh(cards.Pictures[index], faded[firstCard + index]));
            }
        }

        return first;
    }

    /// <summary>The payload's <c>fog</c>: rule, environment, sheet, stops, widths, levels, P and rows.</summary>
    /// <param name="fade">The fade of the model's wall sheet.</param>
    /// <returns>The object, every unfaded picture named.</returns>
    private static JsonObject FogNode(TravelsSceneFadeSheet fade)
    {
        var shade = fade.Shade;
        return new JsonObject
        {
            ["rule"] = TravelsSceneShade.Rule,
            ["environment"] = fade.EnvironmentId,
            ["sheet"] = shade.Sheet,
            ["stops"] = new JsonArray(TravelsSceneShade.NearStop, TravelsSceneShade.MiddleStop,
                TravelsSceneShade.FarStop, TravelsSceneShade.EndStop),
            ["widths"] = new JsonArray(TravelsSceneShade.NearWidth, TravelsSceneShade.MiddleWidth,
                TravelsSceneShade.FarWidth, TravelsSceneShade.EndWidth),
            ["levels"] = new JsonArray(1.0, shade.MiddleLevel, shade.FarLevel, 0.0),
            ["wallFacePicture"] = shade.WallFacePicture,
            ["depthStep"] = TravelsSceneFadeTable.DepthStep,
            ["rows"] = TravelsSceneFadeTable.Rows,
            ["codes"] = "x555",
            ["unfaded"] = new JsonArray(fade.Unfaded.Select(static name => (JsonNode?)name).ToArray())
        };
    }

    /// <summary>The text of the fog diagnostic (D9): what the fade is and is not, at most 2,048 characters.</summary>
    /// <param name="fade">The fade of the model's wall sheet.</param>
    /// <param name="face">The picture the model's wall faces draw, whose kind gives the clause on P.</param>
    /// <returns>The text; the unfaded pictures are named while they fit, then counted.</returns>
    private static string FogText(TravelsSceneFadeSheet fade, TravelsSceneWallFace face)
    {
        var shade = fade.Shade;
        var culture = CultureInfo.InvariantCulture;
        var text = string.Create(culture,
            $"Fog, DERIVED ({TravelsSceneShade.Rule}), not the game's: the games have no fog or light; they draw " +
            $"darker pictures for far walls and nothing past four cells. Every picture is drawn twice, as it is " +
            $"(layer set {TravelsSceneFog.PlainSet}) and faded by its depth along the camera's forward axis (layer " +
            $"set {TravelsSceneFog.FadedSet}), one of the two shown. The fade is {shade.Sheet}'s own darkening by " +
            $"distance, keyed to the size on screen: full brightness where the lens draws a face one cell wide " +
            $"{TravelsSceneShade.NearWidth} pixels wide or more, {shade.MiddleLevel:0.###} at " +
            $"{TravelsSceneShade.MiddleWidth}, {shade.FarLevel:0.###} at {TravelsSceneShade.FarWidth} and black at " +
            $"{TravelsSceneShade.EndWidth} or less, the widths the game gives that face two, three and four cells " +
            $"ahead and at the far edge of the fourth, linear in the width between; in depth from the eye full to " +
            $"{TravelsSceneShade.NearStop:0} units, {shade.MiddleLevel:0.###} at {TravelsSceneShade.MiddleStop:0}, " +
            $"{shade.FarLevel:0.###} at {TravelsSceneShade.FarStop:0} and black from {TravelsSceneShade.EndStop:0}, " +
            $"{TravelsSceneShade.EndStop / TravelsSceneUnits.CellUnits:0.#} cells, in steps of " +
            $"{TravelsSceneFadeTable.DepthStep} units, so walls show past the game's four cells, dark where the game " +
            $"shows darkness");
        if (shade.WallFaceIsOwnReference)
        {
            // A flattened ice wall is its own brightness reference: its factor is the level alone, and its ratio to
            // the face two cells ahead is stated, not applied (TravelsSceneShade.WallFaceDivisor).
            text += string.Create(culture,
                $"; the wall picture, the ice side wall flattened with the sheet's own colors, is drawn at its own " +
                $"colors to {TravelsSceneShade.NearStop:0} units (it is {shade.WallFacePicture:0.###} times as bright " +
                $"as the face two cells ahead; that ratio is stated, not applied)");
        }
        else if (Math.Abs(shade.WallFacePicture - 1) > PictureTolerance && face.Flat is not null)
        {
            // A flattened brick wall is evened toward B1: its P is near 1, and no stop of the curve shows its own
            // colors.
            text += string.Create(culture,
                $"; the wall picture, the side wall flattened and evened, is {shade.WallFacePicture:0.###} times as " +
                $"bright as the face two cells ahead, so it is drawn at {1 / shade.WallFacePicture:0.###} times its " +
                $"colors to {TravelsSceneShade.NearStop:0} units");
        }
        else if (Math.Abs(shade.WallFacePicture - 1) > PictureTolerance)
        {
            text += string.Create(culture,
                $"; the wall picture is drawn at {1 / shade.WallFacePicture:0.###} times its colors to " +
                $"{TravelsSceneShade.NearStop:0} units, so that it shows its own colors at " +
                $"{TravelsSceneShade.FarStop:0} units of depth");
        }

        if (fade.ReadsSideArt)
        {
            text += "; under the game lens a side wall within four cells reads the game's own screen pictures, which " +
                    "hold the game's own darkness and are drawn unfaded, black past the fourth cell";
        }

        text += ". With the camera tilted a face's top is a little brighter than its bottom, and the fade moves " +
                "when the view pitches (the depth runs along the tilted forward axis). Faded colors keep 5 bits a " +
                "channel. Not drawn: ";
        if (string.Equals(shade.Sheet, IceSheet, StringComparison.OrdinalIgnoreCase))
        {
            text += fade.ReadsSideArt
                ? "the ice's far blue on a front face (the fade goes to black; the side walls show it) and "
                : "the ice's far blue (the fade goes to black) and ";
        }

        text += "the background picture's painted floor gradient.";
        return text + NotFadedText(fade.Unfaded, TravelsSceneCards.MaximumTextCharacters - text.Length);
    }

    /// <summary>The fog diagnostic of an attached source whose fade was refused.</summary>
    /// <param name="refusal">The refusal's message.</param>
    /// <returns>The text.</returns>
    private static string RefusedFogText(string refusal)
    {
        return "Fog, DERIVED (" + TravelsSceneShade.Rule + "), not drawn: " + refusal;
    }

    /// <summary>
    ///     The unfaded pictures' sentence within a room of characters: every name when they fit, else the names that
    ///     fit and how many more (the payload's <c>fog.unfaded</c> holds every one); empty without one.
    /// </summary>
    /// <param name="names">The unfaded pictures.</param>
    /// <param name="room">The characters left under Shared's 2,048.</param>
    /// <returns>The sentence, with its leading space.</returns>
    private static string NotFadedText(IReadOnlyList<string> names, int room)
    {
        if (names.Count == 0)
        {
            return string.Empty;
        }

        var all = NotFadedOpening + string.Join(", ", names) + ".";
        if (all.Length <= room)
        {
            return all;
        }

        var listed = 0;
        var length = NotFadedOpening.Length;
        while (listed < names.Count)
        {
            var next = length + (listed > 0 ? 2 : 0) + names[listed].Length;
            if (next + 2 + MoreText(names.Count - listed - 1).Length > room)
            {
                break;
            }

            length = next;
            listed++;
        }

        var separator = string.Empty;
        if (listed > 0)
        {
            separator = ", ";
        }

        return NotFadedOpening + string.Join(", ", names.Take(listed)) + separator +
               MoreText(names.Count - listed);
    }

    /// <summary>The count of the unfaded pictures not named.</summary>
    /// <param name="more">The count.</param>
    /// <returns>The phrase, ending the sentence.</returns>
    private static string MoreText(int more)
    {
        return string.Create(CultureInfo.InvariantCulture,
            $"{more} more (the payload's fog.unfaded lists every one).");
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
            ["wallFace"] = WallFaceNode(art),
            ["closing"] = CutNode(art.Closing),
            ["gate"] = gateNode,
            ["horizon"] = new JsonObject
            {
                ["value"] = art.Horizon,
                ["provenance"] = "derived",
                ["rule"] = TravelsSceneLook.TileRecipe
            },
            ["wallRepeat"] = new JsonObject
            {
                ["value"] = art.Metrics.WallRepeat,
                ["provenance"] = "derived",
                ["rule"] = TravelsSceneLook.WallRepeatRule
            },
            ["ceiling"] = TileNode(art.CeilingTile),
            ["floor"] = TileNode(art.FloorTile),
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

        if (inputs.Openings is { IsNone: false } openings)
        {
            payload["openings"] = TravelsSceneOpenings.PayloadNode(openings);
        }

        if (inputs.Fade is { } fade)
        {
            payload["fog"] = FogNode(fade);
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

    /// <summary>Image 0: the picture every wall face draws, a cut or a flattened side wall.</summary>
    /// <param name="art">The art.</param>
    /// <returns>The image.</returns>
    private static SceneImage WallTileImage(TravelsSceneArt art)
    {
        var face = art.WallFace;
        if (face.Edges is { } edges)
        {
            return TravelsSceneImages.Flattened(string.Create(CultureInfo.InvariantCulture,
                    $"wall tile ({edges.Picture} x {edges.FreeFirst}-{edges.FreeLast}, flattened by its edges)"), face,
                WallReason(face));
        }

        if (face.Flat is { } tile)
        {
            return TravelsSceneImages.Flattened(string.Create(CultureInfo.InvariantCulture,
                $"wall tile ({tile.Picture} x {tile.CutFirst}-{tile.CutLast}, flattened)"), face, WallReason(face));
        }

        if (face.Ice is { } ice)
        {
            var mirror = string.Empty;
            if (ice.Mirrored)
            {
                mirror = ", with its mirror image";
            }

            return TravelsSceneImages.FlattenedIce(string.Create(CultureInfo.InvariantCulture,
                    $"wall tile ({ice.Picture} x {ice.CutFirst}-{ice.CutLast}, flattened{mirror})"), face,
                WallReason(face));
        }

        var cut = face.RequireCut();
        return TravelsSceneImages.Cut(CutName("wall tile", cut), cut, WallReason(face));
    }

    /// <summary>
    ///     The wall face as a payload object: its kind and rule; for a cut face the cut, the piece it was cut from and,
    ///     where its sheet's flattening was refused, the refusal (<c>flattening</c>); for a flattened brick face the side
    ///     wall's columns, the point, the period, the cut, the slopes, the fit and the recipe of its brick-lines tile, the
    ///     size of the picture it draws and the sheet's digest, which tile it draws (<c>draws</c>: <c>edges</c> or <c>brick-lines</c>) and the edge tile's
    ///     numbers (<c>edges</c>, null for the brick-lines tile: <see cref="EdgesNode" />); for
    ///     a flattened ice face the side wall's columns, the edges' point, the distances, the brick search's point and
    ///     share, the tile's share, the cut, the tile's width, the mirror, the size, the digest, its ratio to the face
    ///     two cells ahead (stated, not applied: it is its own brightness reference) and the recipe.
    /// </summary>
    /// <param name="art">The art.</param>
    /// <returns>The object.</returns>
    private static JsonObject WallFaceNode(TravelsSceneArt art)
    {
        var face = art.WallFace;
        if (face.Flat is { } tile)
        {
            return new JsonObject
            {
                ["kind"] = "flattened",
                ["picture"] = tile.Picture,
                ["columns"] = new JsonArray(tile.First, tile.Last),
                ["point"] = new JsonArray(tile.PointX, tile.PointY),
                ["periodLag"] = tile.PeriodLag,
                ["periodLog"] = tile.PeriodLog,
                ["cut"] = new JsonArray(tile.CutFirst, tile.CutLast),
                ["slopes"] = new JsonArray(tile.S0, tile.S1),
                ["fit"] = new JsonArray(tile.FitA, tile.FitB),
                ["gainLevels"] = tile.GainLevels,
                ["width"] = face.Width,
                ["height"] = face.Height,
                ["pictureRgbaSha256"] = face.PictureSha256,
                ["transparent"] = face.HasTransparency,
                ["recipe"] = TravelsSceneSideWall.Recipe,
                ["rule"] = TravelsSceneArt.WallFaceRule,
                ["draws"] = face.Edges is null ? "brick-lines" : "edges",
                ["edges"] = EdgesNode(face.Edges),
                ["lensArt"] = LensArtNode(face)
            };
        }

        if (face.Ice is { } ice)
        {
            return new JsonObject
            {
                ["kind"] = "flattened-ice",
                ["picture"] = ice.Picture,
                ["columns"] = new JsonArray(ice.First, ice.Last),
                ["edgePoint"] = new JsonArray(ice.EdgeColumn, ice.EdgeRow),
                ["distances"] = new JsonArray(ice.DNear, ice.DFar),
                ["brickPoint"] = new JsonArray(ice.BrickPointX, ice.BrickPointY),
                ["brickShare"] = ice.BrickShare,
                ["tileShare"] = ice.TileShare,
                ["cut"] = new JsonArray(ice.CutFirst, ice.CutLast),
                ["tileWidth"] = ice.TileWidth,
                ["mirrored"] = ice.Mirrored,
                ["width"] = face.Width,
                ["height"] = face.Height,
                ["pictureRgbaSha256"] = face.PictureSha256,
                ["transparent"] = face.HasTransparency,
                ["brightnessRatio"] = IceBrightnessRatio(art),
                ["brightnessReference"] = "own",
                ["recipe"] = TravelsSceneIceWall.Recipe,
                ["rule"] = TravelsSceneArt.WallFaceRule,
                ["lensArt"] = LensArtNode(face)
            };
        }

        var node = CutNode(face.RequireCut());
        node["kind"] = "cut";
        node["piece"] = face.CutPiece;
        node["rule"] = TravelsSceneArt.WallFaceRule;
        if (face.Refusal is { } refusal)
        {
            node["flattening"] = refusal;
        }

        return node;
    }

    /// <summary>
    ///     A flattened ice wall's ratio to the face two cells ahead, stated in the payload and not applied: the
    ///     brightness of the picture drawn over the reference tile's, as <see cref="TravelsSceneShade" /> measures P (the
    ///     reference tile's cut holds every opaque pixel of its columns, in the same order).
    /// </summary>
    /// <param name="art">The art.</param>
    /// <returns>The ratio.</returns>
    private static double IceBrightnessRatio(TravelsSceneArt art)
    {
        return TravelsSceneShade.Brightness(art.WallFace.Rgba, "the wall face") /
               TravelsSceneShade.Brightness(art.Wall.Rgba, "the wall tile");
    }

    /// <summary>
    ///     The edge-flattened tile a flattened brick face draws, as a payload object (<see cref="TravelsSceneEdgeWall" />):
    ///     the sheet, the side wall's columns, the free columns the picture does not clip, the joint the tile starts at,
    ///     its period and rows, the rows of its dark border at the top and at the bottom (<c>border</c>), the clamped
    ///     channel values, the gain levels and the recipe; null when the face draws the
    ///     brick-lines tile, whose numbers are the wall face's own (the game lens's faces draw that tile).
    /// </summary>
    /// <param name="edges">The tile, or null.</param>
    /// <returns>The object, or null.</returns>
    private static JsonObject? EdgesNode(TravelsSceneEdgeWallTile? edges)
    {
        if (edges is null)
        {
            return null;
        }

        return new JsonObject
        {
            ["picture"] = edges.Picture,
            ["columns"] = new JsonArray(edges.First, edges.Last),
            ["free"] = new JsonArray(edges.FreeFirst, edges.FreeLast),
            ["start"] = edges.Start,
            ["period"] = edges.Period,
            ["rows"] = edges.Rows,
            ["border"] = new JsonArray(edges.BorderTop, edges.BorderBottom),
            ["clamped"] = edges.Clamped,
            ["gainLevels"] = edges.GainLevels,
            ["recipe"] = TravelsSceneEdgeWall.Recipe
        };
    }

    /// <summary>
    ///     Why the wall image holds its columns: the walls beside the corridor (a flattened face), or the front face two
    ///     or four cells ahead (a cut face), with the flattening's refusal where one was tried.
    /// </summary>
    /// <param name="face">The wall face.</param>
    /// <returns>The phrase.</returns>
    private static string WallReason(TravelsSceneWallFace face)
    {
        if (face.Edges is { } edges && face.Flat is { } brick)
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"the game draws the sheet's side wall, columns {brick.First} to {brick.Last}, as the walls beside the " +
                $"corridor one to four cells away; the part of it the picture does not clip, columns {edges.FreeFirst} " +
                $"to {edges.FreeLast}, flattened by this app between its own top and bottom edges, one brick period " +
                $"of it");
        }

        if (face.Flat is { } tile)
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"the game draws the sheet's side wall, columns {tile.First} to {tile.Last}, as the walls beside the " +
                $"corridor one to four cells away; two brick periods of it, columns {tile.CutFirst} to {tile.CutLast}, " +
                $"flattened by this app");
        }

        if (face.Ice is { } ice)
        {
            var mirror = string.Empty;
            if (ice.Mirrored)
            {
                mirror = ", followed by its mirror image";
            }

            return string.Create(CultureInfo.InvariantCulture,
                $"the game draws the sheet's side wall, columns {ice.First} to {ice.Last}, as the walls beside the " +
                $"corridor one to four cells away; the ice draws no brick courses, so the near {ice.TileShare:0.##} " +
                $"of its length, columns {ice.CutFirst} to {ice.CutLast}, is flattened by this app between its own " +
                $"top and bottom edges{mirror}");
        }

        var reason = "the game draws these columns of the sheet as the front face two cells ahead";
        if (face.CutPiece == TravelsSceneArt.FarWallPiece)
        {
            reason = "the game draws these columns of the sheet as the front face four cells ahead, its far wall";
        }

        if (face.Refusal is { } refusal)
        {
            reason += "; not flattened: " + refusal;
        }

        return reason;
    }

    /// <summary>The text of the flattened wall's diagnostic: how the tile was made, and what of it is the game's.</summary>
    /// <param name="face">The wall face, flattened.</param>
    /// <param name="readsSideArt">Whether the fade's art map reads the face's side art.</param>
    /// <returns>The text: its literals and the tile's numbers, well within Shared's 2,048 characters.</returns>
    /// <exception cref="ArgumentException">The face is a cut.</exception>
    private static string FlattenedWallText(TravelsSceneWallFace face, bool readsSideArt)
    {
        if (face.Ice is { } ice)
        {
            return IceWallText(face, ice, readsSideArt);
        }

        var tile = face.Flat ?? throw new ArgumentException("A cut wall face has no flattened wall to describe.",
            nameof(face));
        if (face.Edges is { } edges)
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"Derived from the install's own art: the wall tile, the game's side wall ({edges.Picture} columns " +
                $"{edges.FreeFirst} to {edges.FreeLast}, the part of the pieces the game draws beside the corridor " +
                $"that the picture does not clip) flattened by this app between its own top and bottom edges, its " +
                $"three mortar lines leveled; one brick period ({edges.Period} columns from a joint); its darkening " +
                $"along the wall taken out by one fitted line per color channel, toward the nearest wall's color" +
                $"{BorderText(edges)}; drawn {RepeatText(face.Repeat)} a cell, " +
                $"near end at the left ({TravelsSceneArt.WallFaceRule}, {TravelsSceneEdgeWall.Recipe}). Every texel " +
                $"is a pixel of the sheet scaled per channel ({edges.Clamped} channel values clamped at 255); the " +
                $"columns nearest the viewer, which the picture clips, are not used, so the tile is coarser than the " +
                $"near wall the game shows. The game lens draws the brick-lines tile instead ({tile.PointX}, " +
                $"{tile.PointY}). The game draws no flat wall.");
        }

        return string.Create(CultureInfo.InvariantCulture,
            $"Derived from the install's own art: the wall tile, the game's side wall ({tile.Picture} columns " +
            $"{tile.First} to {tile.Last}, the pieces the game draws beside the corridor one to four cells away) " +
            $"flattened by this app: its brick lines meet at column {tile.PointX}, row {tile.PointY}; two brick " +
            $"periods, columns {tile.CutFirst} to {tile.CutLast}, cut from its near end; its darkening along the wall " +
            $"taken out by a fitted gain; drawn {RepeatText(face.Repeat)} a cell, near end at the left " +
            $"({TravelsSceneArt.WallFaceRule}, {TravelsSceneSideWall.Recipe}). Every texel is a pixel of the sheet " +
            $"scaled in brightness; with the fog off, and in a model export, the wall shows this evened tile, not the " +
            $"sheet's own pixels.{LensArtText(face, readsSideArt)} The game draws no flat wall.");
    }

    /// <summary>The side art of a face under the game lens as a payload object (<c>lensArt</c>), or null.</summary>
    private static JsonObject? LensArtNode(TravelsSceneWallFace face)
    {
        return face.LensArt is { } art ? TravelsSceneImages.LensArtNode(art) : null;
    }

    /// <summary>
    ///     Under the game lens at full strength: what the wall image holds beside the tile and who reads which half, as
    ///     a sentence that starts with a space; empty for a face without a side art.
    /// </summary>
    /// <param name="face">The wall face.</param>
    /// <param name="readsSideArt">Whether the fade's art map reads the side art (no fade: nothing reads it).</param>
    private static string LensArtText(TravelsSceneWallFace face, bool readsSideArt)
    {
        if (face.LensArt is not { } art)
        {
            return string.Empty;
        }

        var held = string.Create(CultureInfo.InvariantCulture,
            $" Under the game lens the image ({art.AtlasWidth} x {art.Height}) holds this tile in its left half and, " +
            $"in its right half, the side walls of a straight corridor as the game's own screen draws them, every " +
            $"color unchanged ({TravelsSceneLensArt.Recipe})");
        return readsSideArt
            ? held + ": a side wall within four cells reads that half through the lens's art map and does not fade, " +
              "since the game's pictures hold their own darkness; at the four facings every other face reads the tile."
            : held + ", but no art map reads it here (no fade, or the fade made none): every face reads the tile.";
    }

    /// <summary>
    ///     What was done to the dark outline the art draws along the wall's top and bottom, as a clause that starts with
    ///     "; "; empty when the tile shows none at either edge.
    /// </summary>
    private static string BorderText(TravelsSceneEdgeWallTile edges)
    {
        if (edges.BorderTop == 0 && edges.BorderBottom == 0)
        {
            return string.Empty;
        }

        return string.Create(CultureInfo.InvariantCulture,
            $"; the dark outline along its top and bottom, which the art draws thicker where the wall is smaller, " +
            $"made {edges.BorderTop} and {edges.BorderBottom} rows thick in every column");
    }

    /// <summary>"once" for a repeat of 1, else "n times".</summary>
    private static string RepeatText(int repeat)
    {
        return repeat == 1 ? "once" : string.Create(CultureInfo.InvariantCulture, $"{repeat} times");
    }

    /// <summary>The text of the flattened ice wall's diagnostic: how the tile was made, every color the sheet's.</summary>
    /// <param name="face">The wall face.</param>
    /// <param name="ice">Its flattened ice tile.</param>
    /// <param name="readsSideArt">Whether the fade's art map reads the face's side art.</param>
    /// <returns>The text: its literals and the tile's numbers, well within Shared's 2,048 characters.</returns>
    private static string IceWallText(TravelsSceneWallFace face, TravelsSceneIceWallTile ice, bool readsSideArt)
    {
        var repeat = string.Create(CultureInfo.InvariantCulture, $"{face.Repeat} times a cell");
        if (face.Repeat == 1)
        {
            repeat = "once a cell";
        }

        var mirror = string.Empty;
        if (ice.Mirrored)
        {
            mirror = ", followed by its mirror image";
        }

        return string.Create(CultureInfo.InvariantCulture,
            $"Derived from the install's own art: the wall tile, the game's side wall ({ice.Picture} columns " +
            $"{ice.First} to {ice.Last}, the pieces the game draws beside the corridor one to four cells away) " +
            $"flattened by this app: the ice draws no brick courses, so its fitted top and bottom edges straighten " +
            $"it; they meet at column {ice.EdgeColumn:0.###}, row {ice.EdgeRow:0.###}; each column's drawn rows are " +
            $"spread over the tile's height, and columns are spaced so that equal steps along the wall are equal " +
            $"ratios of the distance to that point; the near {ice.TileShare:0.##} of its length, columns " +
            $"{ice.CutFirst} to {ice.CutLast}{mirror}, drawn {repeat}, near end at the left " +
            $"({TravelsSceneArt.WallFaceRule}, {TravelsSceneIceWall.Recipe}). Every texel is a pixel of the sheet, " +
            $"its color unchanged.{LensArtText(face, readsSideArt)} The game draws no flat wall.");
    }

    /// <summary>A floor or ceiling tile as a payload object.</summary>
    /// <param name="tile">The tile.</param>
    /// <returns>The object.</returns>
    private static JsonObject TileNode(TravelsSceneTile tile)
    {
        return new JsonObject
        {
            ["recipe"] = TravelsSceneLook.TileRecipe,
            ["picture"] = tile.Picture,
            ["farRow"] = tile.FarRow,
            ["nearRow"] = tile.NearRow,
            ["width"] = tile.Width,
            ["height"] = tile.Height,
            ["copies"] = TravelsSceneLook.TileCopies,
            ["pictureRgbaSha256"] = tile.PictureSha256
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
        var face = art.WallFace;
        var flat = face.Flat;
        var ice = face.Ice;
        var title = inputs.Game.Title;

        // S6 5.1: the view is ten 18-pixel columns of pre-drawn pictures.
        var text = string.Create(CultureInfo.InvariantCulture,
            $"This mesh is not evidence that the game's art was polygonal: {title} draws its view from " +
            $"pre-drawn wall pictures in ten 18-pixel screen columns and holds no 3D data. ");

        // S2 3.3; S6 6.2, 8. A flattened wall tile is derived, so it is named under Derived below.
        var gateText = string.Empty;
        if (gate is not null)
        {
            gateText = string.Create(CultureInfo.InvariantCulture,
                $"the gate ({gate.Picture} columns {gate.X} to {gate.LastColumn}, rows {gate.Y} to " +
                $"{gate.LastRow}, drawn {TravelsViewTable.GateTop} rows down)");
        }

        text += "Decoded: the cells (a cell with the rock bit is solid, every other cell is floor)";
        if (face.Kind == TravelsSceneWallFaceKind.Cut)
        {
            var cut = face.RequireCut();
            text += string.Create(CultureInfo.InvariantCulture,
                $" and, cut from the install's own pictures, the wall tile ({cut.Picture} columns {cut.X} to " +
                $"{cut.LastColumn}, rows {cut.Y} to {cut.LastRow}, the front face {face.CutPiece + 1} cells ahead)");
            if (gateText.Length > 0)
            {
                text += " and " + gateText;
            }
        }
        else if (gateText.Length > 0)
        {
            text += " and, cut from the install's own pictures, " + gateText;
        }

        text += ". ";
        var derived = string.Create(CultureInfo.InvariantCulture,
            $"Derived: {TravelsSceneUnits.CellUnits} units a cell (the front face two cells ahead spans eight " +
            $"18-pixel columns); the wall {art.WallHeight} units high (the face two cells ahead's opaque rows); " +
            $"the eye {art.EyeHeight:0.###} units above the floor (where the top and bottom edges of the faces two " +
            $"and three cells ahead, rows {wall.Y} to {wall.LastRow} and {art.FarFirstRow} to {art.FarLastRow}, " +
            $"would meet); the floor and ceiling tiles ({TravelsSceneLook.TileRecipe})");
        if (face.Edges is { } edges)
        {
            derived += string.Create(CultureInfo.InvariantCulture,
                $"; the wall tile, one brick period of the game's side wall flattened by this app between its own " +
                $"top and bottom edges ({edges.Picture} columns {edges.FreeFirst} to {edges.FreeLast}; diagnostic " +
                $"{FlattenedWallDiagnostic})");
        }
        else if (flat is not null)
        {
            derived += string.Create(CultureInfo.InvariantCulture,
                $"; the wall tile, two brick periods of the game's side wall, flattened by this app ({flat.Picture} " +
                $"columns {flat.CutFirst} to {flat.CutLast}; diagnostic {FlattenedWallDiagnostic})");
        }
        else if (ice is not null)
        {
            derived += string.Create(CultureInfo.InvariantCulture,
                $"; the wall tile, the ice side wall flattened by this app ({ice.Picture} columns {ice.CutFirst} to " +
                $"{ice.CutLast}; diagnostic {FlattenedWallDiagnostic})");
        }

        text += derived + ". ";
        text += "Assumed: 2 m a cell. ";

        // S5 1.4; S6 5.2, 5.5, 6.2, 6.3, 8 items 4 and 5: the repeat and the gate's place are approximations.
        var repeat = art.Metrics.WallRepeat;
        var repeatText = string.Create(CultureInfo.InvariantCulture, $"{repeat} times");
        if (repeat == 1)
        {
            repeatText = "once";
        }

        var tileText = "the wall tile";
        if (ice is { Mirrored: true })
        {
            tileText = "the wall tile, followed by its mirror image,";
        }

        var repeatReason = "the number of 18-pixel columns the game's front face fills four cells ahead (one to " +
                           "four cells ahead it fills 10, 8, 6 and 4)";
        if (face.Kind != TravelsSceneWallFaceKind.Cut)
        {
            repeatReason = "a presentation choice: the art cannot tell the wall's length";
        }

        text += string.Create(CultureInfo.InvariantCulture,
            $"Approximate: {tileText} repeats {repeatText} across a cell face " +
            $"(DERIVED, {TravelsSceneLook.WallRepeatRule}), {repeatReason}; " +
            $"{faces.Closings.Count} closing faces stand where a passage leaves the map and show the background " +
            $"picture's rows {wall.Y} to {wall.LastRow} ({art.FloorPicture}), not the next map");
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

        var beyond = ", the neighbor maps past an edge";
        if (inputs.Openings is { IsNone: false })
        {
            beyond = string.Empty;
        }

        text += string.Create(CultureInfo.InvariantCulture,
            $"Not modeled: {notModeled}{beyond}, and the player states " +
            $"that change the background (Blind, {inputs.Game.StatusFourName}). Declared unlit and point-sampled, " +
            $"as the game copies its pictures unscaled and unblended.");
        return text;
    }

    /// <summary>The text of the diagnostic that says the floor and ceiling tiles are derived.</summary>
    /// <param name="art">The art.</param>
    /// <returns>The text: 990 characters and the art's numbers and picture name, at most 1,024.</returns>
    private static string TilesText(TravelsSceneArt art)
    {
        var floor = art.FloorTile;
        var ceiling = art.CeilingTile;
        var ceilingRows = Math.Abs(ceiling.FarRow - ceiling.NearRow) + 1;
        var faceWidth = TravelsSceneLook.FocalPixels / TravelsSceneLook.ReferenceDepth;

        // S6 3 (one background picture, the same in every frame); S6 5.5 (the face two cells ahead, 144 pixels).
        return string.Create(CultureInfo.InvariantCulture,
            $"Floor and ceiling are DERIVED tiles, not the game's art: the game has no floor or ceiling picture and " +
            $"draws one background picture behind its walls, the same in every step and turn. Recipe " +
            $"{TravelsSceneLook.TileRecipe}: the horizon is row {art.Horizon:0.###} of {floor.Picture} " +
            $"(the wall tile's first row plus the wall height less the eye height); with a lens of " +
            $"{TravelsSceneLook.FocalPixels} pixels a cell from the back edge of the player's cell (the face two " +
            $"cells ahead {faceWidth} pixels wide), each of the tile's {TravelsSceneLook.TileRows} rows takes the " +
            $"picture row that lies {TravelsSceneLook.TileNearDepth} to {TravelsSceneLook.TileFarDepth} cells ahead " +
            $"at its depth, row 0 the far edge, and the picture's {TravelsSceneLook.TileWidth} columns repeat " +
            $"{TravelsSceneLook.TileCopies} times across a cell: the floor from rows {floor.FarRow} to " +
            $"{floor.NearRow}, the ceiling from rows {ceiling.FarRow} to {ceiling.NearRow}. Row 0 lies on a cell's " +
            $"north edge, as for a viewer facing north; a viewer facing another way sees the tiles turned. " +
            $"The drawn tile is the near half of those rows followed by its mirror image, each row evened by one " +
            $"brightness gain that keeps its hue ({TravelsSceneLook.EvenedTileRecipe}), so the picture's darkening " +
            $"with distance does not repeat cell by cell and no seam jumps; the ceiling tile spans only " +
            $"{ceilingRows} picture rows. A presentation choice, not compared with the game.");
    }
}
