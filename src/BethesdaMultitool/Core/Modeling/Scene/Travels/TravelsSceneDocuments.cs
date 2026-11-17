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
}

/// <summary>
///     Builds the model of one Stormhold or Dawnstar map as a Shared <see cref="ModelDocument" />: the walls with the
///     game's own tile, the gates and the closing faces at the map's edges, and the floor and ceiling as derived tiles.
/// </summary>
/// <remarks>
///     <para>
///         <b>Not the game's geometry.</b> Both games draw their view from pre-drawn wall pictures in ten 18-pixel
///         screen columns and hold no 3D data (S6 5.1); the mesh is a presentation of the cells, stated so in the
///         document's geometry diagnostic. Decoded: the cells and, cut from the install's own pictures, the wall tile
///         (the far wall in Dawnstar, the face two cells ahead in Stormhold) and the gate. Derived: the cell size,
///         the wall and eye heights, the horizon, the floor and ceiling tiles.
///         Approximate: the wall tile's repeat across a face (<see cref="TravelsSceneLook.WallTileRepeat" />, the
///         game's count four cells ahead), the closing faces, the gate's place on the edge.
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
///         <c>openings</c>, the openings diagnostic (<see cref="TravelsSceneOpenings.Diagnostic" />) is added last,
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
        cancellationToken.ThrowIfCancellationRequested();
        TravelsSceneCut? gate = null;
        if (faces.Gates.Count > 0)
        {
            gate = art.Gate;
        }

        var images = new List<SceneImage>
        {
            TravelsSceneImages.Cut(CutName("wall tile", art.WallFace), art.WallFace, WallReason(art.WallFacePiece)),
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
            sets.Add(Relabel(set, carded));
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
            diagnostics.Add(new SceneDiagnostic(TravelsSceneFog.Diagnostic, DocumentText.Raw(FogText(drawnFade))));
        }
        else if (inputs.FadeRefusal is { } refusal)
        {
            diagnostics.Add(new SceneDiagnostic(TravelsSceneFog.Diagnostic,
                DocumentText.Raw(RefusedFogText(refusal))));
        }

        // D6: a diagnostic of its own, the last. Joined to the geometry text it passed the 2,048 characters above
        // which Shared's export omits a diagnostic.
        if (inputs.Openings is { IsNone: false } opened)
        {
            diagnostics.Add(new SceneDiagnostic(TravelsSceneOpenings.Diagnostic,
                DocumentText.Raw(TravelsSceneOpenings.Sentence(opened, inputs.Game.Game, faces.Gates.Count))));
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

    /// <summary>The payload's <c>fog</c>: rule, environment, sheet, stops, levels, P and rows.</summary>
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
    /// <returns>The text; the unfaded pictures are named while they fit, then counted.</returns>
    private static string FogText(TravelsSceneFadeSheet fade)
    {
        var shade = fade.Shade;
        var culture = CultureInfo.InvariantCulture;
        var text = string.Create(culture,
            $"Fog, DERIVED ({TravelsSceneShade.Rule}), not the game's: the games have no fog or light; they draw " +
            $"darker pictures for far walls and nothing past four cells. Every picture is drawn twice, as it is " +
            $"(layer set {TravelsSceneFog.PlainSet}) and faded by its depth along the camera's forward axis (layer " +
            $"set {TravelsSceneFog.FadedSet}), one of the two shown. The fade is {shade.Sheet}'s own darkening by " +
            $"distance: full brightness to {TravelsSceneShade.NearStop} units, {shade.MiddleLevel:0.###} at " +
            $"{TravelsSceneShade.MiddleStop}, {shade.FarLevel:0.###} at {TravelsSceneShade.FarStop}, black from " +
            $"{TravelsSceneShade.EndStop}, linear between, in steps of {TravelsSceneFadeTable.DepthStep} units");
        if (Math.Abs(shade.WallFacePicture - 1) > PictureTolerance)
        {
            text += string.Create(culture,
                $"; the wall picture is drawn at {1 / shade.WallFacePicture:0.###} times its colors to " +
                $"{TravelsSceneShade.NearStop} units, so that it shows its own colors at " +
                $"{TravelsSceneShade.FarStop} units of depth");
        }

        text += ". With the camera tilted a face's top is a little brighter than its bottom, and the fade moves " +
                "when the view pitches (the depth runs along the tilted forward axis). Faded colors keep 5 bits a " +
                "channel. Not drawn: ";
        if (string.Equals(shade.Sheet, IceSheet, StringComparison.OrdinalIgnoreCase))
        {
            text += "the ice's far blue (the fade goes to black) and ";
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
                ["value"] = TravelsSceneLook.WallTileRepeat,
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

    /// <summary>The wall face as a payload object: its cut, the piece it was cut from and its rule.</summary>
    /// <param name="art">The art.</param>
    /// <returns>The object.</returns>
    private static JsonObject WallFaceNode(TravelsSceneArt art)
    {
        var node = CutNode(art.WallFace);
        node["piece"] = art.WallFacePiece;
        node["rule"] = TravelsSceneArt.WallFaceRule;
        return node;
    }

    /// <summary>Why the wall image holds its columns: the front face two or four cells ahead.</summary>
    /// <param name="piece">The piece the wall face was cut from.</param>
    /// <returns>The phrase.</returns>
    private static string WallReason(int piece)
    {
        if (piece == TravelsSceneArt.FarWallPiece)
        {
            return "the game draws these columns of the sheet as the front face four cells ahead, its far wall";
        }

        return "the game draws these columns of the sheet as the front face two cells ahead";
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
        var title = inputs.Game.Title;

        // S6 5.1: the view is ten 18-pixel columns of pre-drawn pictures.
        var text = string.Create(CultureInfo.InvariantCulture,
            $"This mesh is not evidence that the game's art was polygonal: {title} draws its view from " +
            $"pre-drawn wall pictures in ten 18-pixel screen columns and holds no 3D data. ");

        // S2 3.3; S6 6.2, 8.
        text += string.Create(CultureInfo.InvariantCulture,
            $"Decoded: the cells (a cell with the rock bit is solid, every other cell is floor) and, cut from " +
            $"the install's own pictures, the wall tile ({face.Picture} columns {face.X} to {face.LastColumn}, " +
            $"rows {face.Y} to {face.LastRow}, the front face {art.WallFacePiece + 1} cells ahead)");
        if (gate is not null)
        {
            text += string.Create(CultureInfo.InvariantCulture,
                $" and the gate ({gate.Picture} columns {gate.X} to {gate.LastColumn}, rows {gate.Y} to " +
                $"{gate.LastRow}, drawn {TravelsViewTable.GateTop} rows down)");
        }

        text += ". ";
        text += string.Create(CultureInfo.InvariantCulture,
            $"Derived: {TravelsSceneUnits.CellUnits} units a cell (the front face two cells ahead spans eight " +
            $"18-pixel columns); the wall {art.WallHeight} units high (the face two cells ahead's opaque rows); " +
            $"the eye {art.EyeHeight:0.###} units above the floor (where the top and bottom edges of the faces two " +
            $"and three cells ahead, rows {wall.Y} to {wall.LastRow} and {art.FarFirstRow} to {art.FarLastRow}, " +
            $"would meet); the floor and ceiling tiles ({TravelsSceneLook.TileRecipe}). ");
        text += "Assumed: 2 m a cell. ";

        // S5 1.4; S6 5.2, 5.5, 6.2, 6.3, 8 items 4 and 5: the repeat and the gate's place are approximations.
        text += string.Create(CultureInfo.InvariantCulture,
            $"Approximate: the wall tile repeats {TravelsSceneLook.WallTileRepeat} times across a cell face " +
            $"(DERIVED, {TravelsSceneLook.WallRepeatRule}), the number of 18-pixel columns the game's front face " +
            $"fills four cells ahead (one to four cells ahead it fills 10, 8, 6 and 4); " +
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
            $"The tiles are not evened out: whatever shading the picture's rows carry for its fixed view repeats " +
            $"cell by cell, and the ceiling tile spans only {ceilingRows} picture rows. A presentation choice, " +
            $"not compared with the game.");
    }
}
