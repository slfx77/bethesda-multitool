using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Modeling.Scene;
using BethesdaMultitool.Core.Modeling.Scene.Arena;
using BethesdaMultitool.Core.Modeling.Xngine;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Arena;

/// <summary>
///     Slice B11 on a synthetic map whose flats cover every rule read from ACD.EXE: a plain flat, x4 (F bit 2), x2 on an
///     .IMG (F bit 6) and the same bit ignored on a .DFA, a Y lift, a Y drop (Y &gt; 0), an ITEM[32] creature (an entity), a
///     word carrying bit 0x0200 (an entity hook), a low byte 0xFF (an entity through an unset ITEM slot), a FLOR flat on a
///     raised platform, a FLOR flat off a block, a FLOR flat the level change deletes, a missing file and a leading '-'.
/// </summary>
/// <remarks>
///     <para>
///         The map is 5 x 3 (asymmetric, so a transposed or mirrored reading moves every anchor); column 0 is the east
///         edge, so a voxel (c, r) centre is X = 128 (5 - c) - 64, Z = 128 r + 64. The fixture .INF's @FLATS:
///         0 PLAIN.IMG (4 x 6), 1 TREE.IMG F:4 (2 x 3), 2 BIG.IMG F:64 (3 x 5), 3 ANIM.DFA F:64 (5 x 7, 3 frames),
///         4 HANG.IMG Y:-50 (4 x 6), 5 SUNK.IMG Y:20 (4 x 6), *ITEM 32 then 6 RAT.DFA (no file), 7 PUDDLE.IMG F:10 (4 x 2),
///         8 GONE.IMG (no file), 9 -DASHED.IMG (the file exists; the dash keeps the game from loading it).
///     </para>
///     <para>
///         The expected numbers are restated from the rules (TestOutput/arena-flats-re-20261009/REPORT.md section 8 and
///         the verifier's corrections), not from the production code: anchor (column x 128 + 64, -base + Y, row x 128 + 64)
///         mapped by (128 W - x, -y, z); size w x s by h x s; bottom edge on the anchor.
///     </para>
/// </remarks>
public sealed class ArenaSceneFlatsTests
{
    private const int Width = 5;

    /// <summary>The deleted FLOR flat's anchor in the fixture.</summary>
    private static readonly float[] DeletedAnchor = [448f, 0f, 320f];

    /// <summary>PAL.COL's one transparent entry for a flat.</summary>
    private static readonly int[] IndexZero = [0];

    /// <summary>The fixture .INF's @FLATS lines (see the type remarks).</summary>
    private static readonly string[] FixtureFlats =
    [
        "PLAIN.IMG", "TREE.IMG F:4", "BIG.IMG F:64", "ANIM.DFA F:64", "HANG.IMG Y:-50", "SUNK.IMG Y:20", "*ITEM 32",
        "RAT.DFA", "PUDDLE.IMG F:10", "GONE.IMG", "-DASHED.IMG"
    ];

    /// <summary>
    ///     The drawn flats in plane order (row by row from the north, column 0 first, MAP1 before FLOR): sprite, anchor
    ///     (document X, Y, Z) and quad width and height in native units.
    /// </summary>
    private static readonly (string Sprite, float X, float Y, float Z, float Width, float Height)[] ExpectedDrawn =
    [
        ("PLAIN.IMG", 576, 0, 64, 4, 6),
        ("TREE.IMG", 448, 0, 64, 8, 12),
        ("BIG.IMG", 320, 0, 64, 6, 10),
        ("ANIM.DFA", 192, 0, 64, 5, 7),
        ("HANG.IMG", 576, 50, 192, 4, 6),
        ("PLAIN.IMG", 192, 13, 192, 4, 6),
        ("PUDDLE.IMG", 576, 0, 320, 4, 2),
        ("SUNK.IMG", 320, -20, 320, 4, 6)
    ];

    /// <summary>The flat markers in plane order: kind, column, row, flat index, and the ITEM ids that name it.</summary>
    private static readonly (string Kind, int Column, int Row, int Flat, int[] Items)[] ExpectedMarkers =
    [
        ("entity", 1, 1, 6, new[] { 32 }),
        ("entityHook", 2, 1, 5, Array.Empty<int>()),
        ("entity", 4, 1, 255, Enumerable.Range(33, 49).ToArray()),
        ("floorDeleted", 1, 2, 6, new[] { 32 })
    ];

    /// <summary>
    ///     Every flat the game draws is a billboard node, a child of its level's node (the scene keeps one root), standing
    ///     at its anchor with a quad of its scaled size: the eight drawn flats in plane order, one per expected anchor. The
    ///     fixture is an interior, so since 2026-10-09 the level node's last child is its ceiling node, after the flats.
    /// </summary>
    [Fact]
    public void Flats_EachDrawnFlatIsAChildBillboardAtItsAnchor()
    {
        var document = ReadFixture(ModelReadPurpose.Inspection).Document;

        var level = document.Nodes[Assert.Single(Assert.Single(document.Scenes).RootNodeIndices)];
        Assert.NotNull(level.MeshIndex);
        Assert.Equal(ExpectedDrawn.Length + 1, level.Children.Count);
        Assert.Equal(Assert.Single(Ceilings(document)), level.Children[^1]);
        for (var k = 0; k < ExpectedDrawn.Length; k++)
        {
            var expected = ExpectedDrawn[k];
            var node = document.Nodes[level.Children[k]];
            Assert.StartsWith(expected.Sprite, node.Name, StringComparison.Ordinal);
            Assert.Equal(new Vector3(expected.X, expected.Y, expected.Z), node.LocalTransform.Translation);
            var (min, max) = Extent(document, node);
            Assert.Equal(new Vector2(-expected.Width / 2, 0), min);
            Assert.Equal(new Vector2(expected.Width / 2, expected.Height), max);
        }
    }

    /// <summary>
    ///     The bottom edge stands on the anchor: PLAIN at voxel (0, 0) spans Y 0 to 6 above the floor, and the FLOR flat on
    ///     the raised platform at (3, 1) starts at 13, the top face the voxel mesher draws for that platform (interior
    ///     height 0 plus thickness 13; the highest vertex of that voxel below the interior ceiling at 100). The near miss,
    ///     a vertically centred sprite, would span -3 to 3: it fails here.
    /// </summary>
    [Fact]
    public void Flats_StandOnTheirBottomEdge_NotOnTheirCentre()
    {
        var document = ReadFixture(ModelReadPurpose.Inspection).Document;
        var flats = FlatNodes(document);

        var plain = flats[0];
        var (min, max) = Extent(document, plain);
        var bottom = plain.LocalTransform.Translation.Y + min.Y;
        var top = plain.LocalTransform.Translation.Y + max.Y;
        Assert.Equal(0f, bottom);
        Assert.Equal(6f, top);
        Assert.NotEqual(-3f, bottom);

        var onPlatform = flats[5];
        Assert.Equal(13f, onPlatform.LocalTransform.Translation.Y);
        var level = document.Nodes[Assert.Single(Assert.Single(document.Scenes).RootNodeIndices)];
        var cap = document.Meshes[level.MeshIndex!.Value].Primitives.SelectMany(static primitive => primitive.Vertices)
            .Select(static vertex => vertex.Position)
            .Where(static position => position.X is >= 128 and <= 256 && position.Z is >= 128 and <= 256 &&
                                      position.Y < 100)
            .Max(static position => position.Y);
        Assert.Equal(13f, cap);
    }

    /// <summary>
    ///     Every flat node declares the camera-plane billboard locked about document +Y (rigid, front +Z, up +Y) and no
    ///     legacy presentation; its quad is wound counter-clockwise seen from +Z with texel column 0 on the left and row 0
    ///     at the top.
    /// </summary>
    [Fact]
    public void Flats_DeclareTheCameraPlaneBillboardLockedAboutY()
    {
        var document = ReadFixture(ModelReadPurpose.Inspection).Document;

        foreach (var node in FlatNodes(document))
        {
            var billboard = node.Billboard;
            Assert.NotNull(billboard);
            Assert.Same(ArenaSceneFlats.Billboard, billboard);
            Assert.Equal(SceneBillboardAim.CameraPlane, billboard.Aim);
            Assert.Equal(Vector3.UnitY, billboard.LockedAxis);
            Assert.Equal(SceneBillboardAxisFrame.Document, billboard.LockedAxisFrame);
            Assert.True(billboard.Rigid);
            Assert.Equal(Vector3.UnitZ, billboard.Front);
            Assert.Equal(Vector3.UnitY, billboard.Up);
            Assert.Equal(SceneValueProvenance.ReverseEngineered, billboard.FacingProvenance);
            Assert.Null(node.Presentation);
            var primitive = Assert.Single(document.Meshes[node.MeshIndex!.Value].Primitives);
            Assert.Equal(ArenaSceneFlats.QuadIndices, primitive.Indices);
            var a = primitive.Vertices[primitive.Indices[0]].Position;
            var b = primitive.Vertices[primitive.Indices[1]].Position;
            var c = primitive.Vertices[primitive.Indices[2]].Position;
            Assert.True(Vector3.Cross(b - a, c - a).Z > 0);
            Assert.Equal(Vector2.Zero, primitive.Vertices[0].TexCoord);
            Assert.True(primitive.Vertices[0].Position.X < primitive.Vertices[1].Position.X);
            Assert.True(primitive.Vertices[0].Position.Y > primitive.Vertices[3].Position.Y);
        }
    }

    /// <summary>
    ///     The size factor: F bit 2 is x4 (TREE 2 x 3 is 8 x 12), F bit 6 is x2 on an .IMG (BIG 3 x 5 is 6 x 10) and is
    ///     ignored on a .DFA (ANIM 5 x 7 stays 5 x 7; the verifier's x2-on-.DFA near miss scored 0/561); the level's flats
    ///     row counts one of each.
    /// </summary>
    [Fact]
    public void Flats_ScaleByF_X4_AndX2OnStaticImagesOnly()
    {
        var document = ReadFixture(ModelReadPurpose.Inspection).Document;

        var counts = FlatsRow(document)["counts"]!.AsObject();
        Assert.Equal(1, counts["quadrupled"]!.GetValue<int>());
        Assert.Equal(1, counts["doubled"]!.GetValue<int>());
        Assert.Equal(1, counts["doubleIgnored"]!.GetValue<int>());
        var flats = FlatNodes(document);
        Assert.Equal(new Vector2(4, 12), Extent(document, flats[1]).Max);
        Assert.Equal(new Vector2(3, 10), Extent(document, flats[2]).Max);
        Assert.Equal(new Vector2(2.5f, 7), Extent(document, flats[3]).Max);
    }

    /// <summary>
    ///     Entities, entity hooks and deleted FLOR flats are marker rows and never billboards: the ITEM[32] creature at
    ///     (1, 1); the 0x0200 word at (2, 1); the low byte 0xFF at (4, 1), which matches the unset ITEM[33..81] slots as
    ///     the game's repne scasb does; and the FLOR flat at (1, 2) whose low byte 6 is ITEM[32]. The deletion compares n
    ///     itself: the FLOR flat at (0, 2) has n = 7, whose n - 1 is ITEM[32], and it is drawn (the n - 1 reading of the
    ///     investigator scored 0/85,515 in the verifier's emulation).
    /// </summary>
    [Fact]
    public void Markers_EntitiesHooksAndDeletedFloorFlats_AreRowsNeverBillboards()
    {
        var document = ReadFixture(ModelReadPurpose.Inspection).Document;

        var row = ArenaMifSceneModelReaderTests.Row(document, ArenaSceneNativeState.FlatMarkersKind);
        var markers = row["markers"]!.AsArray().Select(static node => node!.AsArray()).ToList();
        Assert.Equal(ExpectedMarkers.Length, markers.Count);
        for (var k = 0; k < markers.Count; k++)
        {
            var expected = ExpectedMarkers[k];
            Assert.Equal(expected.Kind, markers[k][0]!.GetValue<string>());
            Assert.Equal(expected.Column, markers[k][2]!.GetValue<int>());
            Assert.Equal(expected.Row, markers[k][3]!.GetValue<int>());
            Assert.Equal(expected.Flat, markers[k][5]!.GetValue<int>());
            Assert.Equal(expected.Items, markers[k][6]!.AsArray().Select(static id => id!.GetValue<int>()));
        }

        var deleted = markers[3];
        Assert.Equal(DeletedAnchor, deleted[8]!.AsArray().Select(static v => v!.GetValue<float>()));
        Assert.Contains(FlatNodes(document), static node => node.Name.StartsWith("PUDDLE.IMG", StringComparison.Ordinal));
        Assert.DoesNotContain(FlatNodes(document), static node => node.Name.StartsWith("RAT", StringComparison.Ordinal));
        Assert.Contains(document.Diagnostics, static d => d.Code == ArenaSceneDiagnostics.FlatsMarkers);
        Assert.All(document.LayerSets.Where(static layer => layer.Id != CeilingsId),
            static layer => Assert.Empty(layer.Members));
        Assert.Null(document.Nodes[Assert.Single(Ceilings(document))].Billboard);
    }

    /// <summary>
    ///     A flat whose file is missing (GONE.IMG) and one whose @FLATS name carries a leading '-' (the loader skips it,
    ///     although DASHED.IMG exists) draw nothing; the level's flats row lists both at their voxels with the reason.
    /// </summary>
    [Fact]
    public void Unresolved_AMissingFileAndALeadingDash_DrawNothingWithTheirReasons()
    {
        var document = ReadFixture(ModelReadPurpose.Inspection).Document;

        var unresolved = FlatsRow(document)["unresolved"]!.AsArray().Select(static node => node!.AsArray()).ToList();
        Assert.Equal(2, unresolved.Count);
        Assert.Equal(4, unresolved[0][1]!.GetValue<int>());
        Assert.Equal("DASHED.IMG", unresolved[0][5]!.GetValue<string>());
        Assert.Contains("leading '-'", unresolved[0][6]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Equal(3, unresolved[1][1]!.GetValue<int>());
        Assert.Equal(2, unresolved[1][2]!.GetValue<int>());
        Assert.Equal("GONE.IMG", unresolved[1][5]!.GetValue<string>());
        Assert.Contains(document.Diagnostics, static d => d.Code == ArenaSceneDiagnostics.FlatsUnresolved);
        Assert.DoesNotContain(document.Images, static image => image.Name == "DASHED.IMG");
    }

    /// <summary>
    ///     The level's flats row states the census and the per-flat columns, the rules row states the animation rule
    ///     (frame = (counter mod 256) mod n), and the .DFA's sprite row its three frames and that rule; the Y &gt; 0 flat,
    ///     the puddle and the lit flats are what the static-scene diagnostic reports.
    /// </summary>
    [Fact]
    public void Rows_StateTheCensusTheRulesAndTheAnimation()
    {
        var document = ReadFixture(ModelReadPurpose.Inspection).Document;

        var counts = FlatsRow(document)["counts"]!.AsObject();
        Assert.Equal(14, counts["declared"]!.GetValue<int>());
        Assert.Equal(8, counts["drawn"]!.GetValue<int>());
        Assert.Equal(7, counts["static"]!.GetValue<int>());
        Assert.Equal(1, counts["animated"]!.GetValue<int>());
        Assert.Equal(2, counts["entities"]!.GetValue<int>());
        Assert.Equal(1, counts["entityHooks"]!.GetValue<int>());
        Assert.Equal(1, counts["floorDeleted"]!.GetValue<int>());
        Assert.Equal(2, counts["unresolved"]!.GetValue<int>());
        Assert.Equal(1, counts["belowFloor"]!.GetValue<int>());
        Assert.Equal(1, counts["puddles"]!.GetValue<int>());
        Assert.Equal(1, counts["unlit"]!.GetValue<int>());
        Assert.Equal(7, counts["lit"]!.GetValue<int>());
        var rules = ArenaMifSceneModelReaderTests.Row(document, ArenaSceneNativeState.FlatRulesKind);
        Assert.Contains("(CCBC mod 256) mod n", rules["animation"]!.GetValue<string>(), StringComparison.Ordinal);
        var sprite = document.NativeStates.Where(static state => state.Kind == ArenaSceneFlatSprites.SpriteKind)
            .Select(static state => JsonNode.Parse(state.PayloadJson)!.AsObject())
            .Single(static payload => payload["sprite"]!.GetValue<string>() == "ANIM.DFA");
        Assert.Equal(3, sprite["frames"]!.GetValue<int>());
        Assert.Equal(ArenaFlatRules.AnimationRule, sprite["animationRule"]!.GetValue<string>());
        Assert.Contains(document.Diagnostics, static d => d.Code == ArenaSceneDiagnostics.FlatsStatic);
        Assert.Contains(document.Diagnostics, static d => d.Code == ArenaSceneDiagnostics.FlatsDrawn);
    }

    /// <summary>
    ///     An inspection read describes each flat image from its header and decodes nothing: no PNG anywhere, the .DFA's
    ///     image a frame-0 derivation without a payload, and the codec never called.
    /// </summary>
    [Fact]
    public void Inspection_DescribesTheSpritesWithoutDecoding()
    {
        var spy = new ArenaSceneTestData.SpyCodec();

        var document = ReadFixture(ModelReadPurpose.Inspection, spy).Document;

        Assert.Equal(0, spy.Decodes);
        Assert.Equal(0, spy.Encodes);
        var anim = Assert.Single(document.Images, static image => image.Name == "ANIM.DFA");
        Assert.Null(anim.Source!.StandardPayload);
        Assert.Equal(XnGineModelTextures.Frame0Recipe, anim.Source.Derivation!.Recipe);
        Assert.Null(anim.Source.Derivation.Payload);
        Assert.Equal(5, anim.Source.Descriptor.Width);
        Assert.Equal(7, anim.Source.Descriptor.Height);
        Assert.All(document.Images, static image => Assert.Null(image.Source!.StandardPayload));
    }

    /// <summary>
    ///     A conversion read decodes the voxel floor and each of the seven drawn sprites once, as indexed PNGs whose tRNS
    ///     makes index 0 transparent (the flats' own PAL.COL palette); the .DFA's PNG is its frame 0 as a derivation; every
    ///     flat material is masked at 0.5, double-sided and sampled nearest and clamped (sampler 1, after the voxel
    ///     faces'); the puddle (F bit 3) is unlit and the plain flat lit.
    /// </summary>
    [Fact]
    public void Conversion_DecodesEachSpriteOnceAsAMaskedNearestTexture()
    {
        var spy = new ArenaSceneTestData.SpyCodec();

        var document = ReadFixture(ModelReadPurpose.Conversion, spy).Document;

        Assert.Equal(8, spy.Decodes);
        Assert.Equal(8, spy.Encodes);
        var flatPalette = Assert.Single(document.Palettes, static palette => palette.TransparentIndices.Count > 0);
        Assert.Equal(IndexZero, flatPalette.TransparentIndices);
        Assert.Equal(ArenaSceneFlatSprites.TransparencyRuleId, flatPalette.TransparencyRule!.Id);
        var plain = Assert.Single(document.Images, static image => image.Name == "PLAIN.IMG");
        Assert.True(HasChunk(plain.Source!.StandardPayload!.Payload.Content, "tRNS"));
        var anim = Assert.Single(document.Images, static image => image.Name == "ANIM.DFA");
        Assert.Null(anim.Source!.StandardPayload);
        Assert.NotNull(anim.Source.Derivation!.Payload);
        Assert.Equal(ArenaSceneFlats.Sampler, document.Samplers[1]);
        foreach (var node in FlatNodes(document))
        {
            var material = document.Materials[Assert.Single(document.Meshes[node.MeshIndex!.Value].Primitives)
                .MaterialIndex!.Value];
            Assert.Equal(SceneAlphaMode.Mask, material.AlphaMode);
            Assert.Equal(0.5f, material.AlphaCutoff);
            Assert.True(material.DoubleSided);
            Assert.Equal(1, material.Texture!.Value.SamplerIndex);
            Assert.Equal(node.Name.StartsWith("PUDDLE", StringComparison.Ordinal), material.Unlit);
        }
    }

    /// <summary>
    ///     The day state: in a city block (no INFO, TCN.INF) the night lamp 0x801D is drawn as flat 30 (DAY.IMG) and every
    ///     flat is unlit; in an interior the same word is flat 29 (NIGHT.DFA), lit; in the wilderness (an RMD, TWN.INF) it
    ///     stays flat 29, unlit (an exterior by day), as 0000:033D skips the wilderness.
    /// </summary>
    [Fact]
    public void Lamps_DrawTheDayStateInACityExteriorOnly()
    {
        var lampFlats = LampInf();
        var companions = LampCompanions(lampFlats);
        var city = new ArenaSceneTestData.Map(2, 1);
        city.AddLevel(null).SetMap1Voxel(0, 0, ArenaFlatRules.NightLampWord);
        var interior = new ArenaSceneTestData.Map(2, 1);
        interior.AddLevel().SetMap1Voxel(0, 0, ArenaFlatRules.NightLampWord);
        var rmd = new byte[ArenaRmdFile.UncompressedFileLength];
        BinaryPrimitives.WriteUInt16LittleEndian(rmd.AsSpan(ArenaRmdFile.BytesPerLayer), ArenaFlatRules.NightLampWord);

        var cityDocument = ArenaSceneTestData.Read(city.Build(), companions: companions).Document;
        var interiorDocument = ArenaSceneTestData.Read(interior.Build(), companions: companions).Document;
        var wildDocument = ArenaSceneTestData.Read(rmd, "WILD001.RMD", companions).Document;

        var cityFlat = Assert.Single(FlatNodes(cityDocument));
        Assert.StartsWith("DAY.IMG", cityFlat.Name, StringComparison.Ordinal);
        Assert.True(Material(cityDocument, cityFlat).Unlit);
        Assert.Equal(1, FlatsRow(cityDocument)["counts"]!["dayLamps"]!.GetValue<int>());
        var interiorFlat = Assert.Single(FlatNodes(interiorDocument));
        Assert.StartsWith("NIGHT.DFA", interiorFlat.Name, StringComparison.Ordinal);
        Assert.False(Material(interiorDocument, interiorFlat).Unlit);
        var wildFlat = Assert.Single(FlatNodes(wildDocument));
        Assert.StartsWith("NIGHT.DFA", wildFlat.Name, StringComparison.Ordinal);
        Assert.True(Material(wildDocument, wildFlat).Unlit);
        Assert.Equal(0, FlatsRow(wildDocument)["counts"]!["dayLamps"]!.GetValue<int>());
    }

    /// <summary>
    ///     An @FLATS name holding whitespace (CRYSTAL3.INF's <c>Mage', 0</c>) is reported, with the placements that name it
    ///     or the flat after it: the game reads only its first token, and its tokenizer swallows the next line.
    /// </summary>
    [Fact]
    public void Inf_ANameHoldingWhitespaceIsReported()
    {
        var map = new ArenaSceneTestData.Map(2, 1);
        map.AddLevel().SetMap1Voxel(0, 0, 0x8001);
        var companions = ArenaSceneTestData.Companions();
        companions[ArenaSceneTestData.InfName] =
            ArenaSceneTestData.Inf(ArenaSceneTestData.InfWithFlats("Mage', 0", "*ITEM 56", "BATTLEMG.DFA"));

        var document = ArenaSceneTestData.Read(map.Build(), companions: companions).Document;

        var diagnostic = Assert.Single(document.Diagnostics, static d => d.Code == ArenaSceneDiagnostics.FlatsInfNames);
        var text = diagnostic.Message.Resolve(SharedStrings.Create(CultureInfo.InvariantCulture));
        Assert.Contains("TEST.INF flat 0", text, StringComparison.Ordinal);
        Assert.Contains("*ITEM 56", text, StringComparison.Ordinal);
    }

    private static ModelReadResult ReadFixture(ModelReadPurpose purpose, IArenaSceneTextureCodec? codec = null)
    {
        var map = new ArenaSceneTestData.Map(Width, 3);
        var level = map.AddLevel();
        level.SetMap1Voxel(0, 0, 0x8000).SetMap1Voxel(1, 0, 0x8001).SetMap1Voxel(2, 0, 0x8002)
            .SetMap1Voxel(3, 0, 0x8003).SetMap1Voxel(4, 0, 0x8009)
            .SetMap1Voxel(0, 1, 0x8004).SetMap1Voxel(1, 1, 0x8006).SetMap1Voxel(2, 1, 0x8205)
            .SetMap1Voxel(3, 1, 0x0801).SetMap1Voxel(4, 1, 0x80FF)
            .SetMap1Voxel(2, 2, 0x8005).SetMap1Voxel(3, 2, 0x8008);
        level.SetFloorVoxel(3, 1, 0x0001).SetFloorVoxel(0, 2, 0x0007).SetFloorVoxel(1, 2, 0x0006);
        var companions = ArenaSceneTestData.Companions();
        companions[ArenaSceneTestData.InfName] = ArenaSceneTestData.Inf(ArenaSceneTestData.InfWithFlats(FixtureFlats));
        companions["PLAIN.IMG"] = ArenaSceneTestData.FlatImg(4, 6, 10);
        companions["TREE.IMG"] = ArenaSceneTestData.FlatImg(2, 3, 20);
        companions["BIG.IMG"] = ArenaSceneTestData.FlatImg(3, 5, 30);
        companions["ANIM.DFA"] = ArenaSceneTestData.Dfa(3, 5, 7, 40);
        companions["HANG.IMG"] = ArenaSceneTestData.FlatImg(4, 6, 50);
        companions["SUNK.IMG"] = ArenaSceneTestData.FlatImg(4, 6, 60);
        companions["PUDDLE.IMG"] = ArenaSceneTestData.FlatImg(4, 2, 70);
        companions["DASHED.IMG"] = ArenaSceneTestData.FlatImg(4, 6, 80);
        return ArenaSceneTestData.Read(map.Build(), companions: companions, purpose: purpose, codec: codec);
    }

    /// <summary>31 @FLATS lines: 0 PLAIN.IMG, 1..28 absent fillers, 29 NIGHT.DFA (the night lamp), 30 DAY.IMG.</summary>
    private static string LampInf()
    {
        var lines = new List<string> { "PLAIN.IMG" };
        lines.AddRange(Enumerable.Range(1, 28).Select(static k => "PAD" + k + ".IMG"));
        lines.Add("NIGHT.DFA");
        lines.Add("DAY.IMG");
        return ArenaSceneTestData.InfWithFlats([.. lines]);
    }

    /// <summary>The lamp .INF under the interior, city and wilderness names, with the two lamp sprites.</summary>
    private static Dictionary<string, byte[]> LampCompanions(string inf)
    {
        var companions = ArenaSceneTestData.Companions();
        foreach (var name in new[] { ArenaSceneTestData.InfName, ArenaLevelLibrary.DefaultCityInf, ArenaLevelLibrary.DefaultWildernessInf })
        {
            companions[name] = ArenaSceneTestData.Inf(inf);
        }

        companions["PLAIN.IMG"] = ArenaSceneTestData.FlatImg(4, 6, 10);
        companions["NIGHT.DFA"] = ArenaSceneTestData.Dfa(2, 6, 9, 90);
        companions["DAY.IMG"] = ArenaSceneTestData.FlatImg(6, 9, 100);
        return companions;
    }

    /// <summary>The identity of the default-on ceilings layer set.</summary>
    private static string CeilingsId => SceneLayerKinds.LayerId(SceneLayerKinds.Ceilings);

    /// <summary>
    ///     The flat nodes of a one-scene document: its root's children but its ceiling node (an interior's last child since
    ///     2026-10-09, listed by the ceilings layer set).
    /// </summary>
    private static List<SceneNode> FlatNodes(ModelDocument document)
    {
        var root = document.Nodes[Assert.Single(Assert.Single(document.Scenes).RootNodeIndices)];
        var ceilings = Ceilings(document);
        return root.Children.Where(index => !ceilings.Contains(index)).Select(index => document.Nodes[index]).ToList();
    }

    /// <summary>The members of a document's ceilings layer set.</summary>
    private static IReadOnlyList<int> Ceilings(ModelDocument document)
    {
        return Assert.Single(document.LayerSets, static layer => layer.Id == CeilingsId).Members;
    }

    /// <summary>A flat node's quad extent in its own XY plane (the node origin is the anchor).</summary>
    private static (Vector2 Min, Vector2 Max) Extent(ModelDocument document, SceneNode node)
    {
        var positions = Assert.Single(document.Meshes[node.MeshIndex!.Value].Primitives).Vertices
            .Select(static vertex => vertex.Position).ToList();
        Assert.All(positions, static position => Assert.Equal(0f, position.Z));
        return (new Vector2(positions.Min(static p => p.X), positions.Min(static p => p.Y)),
            new Vector2(positions.Max(static p => p.X), positions.Max(static p => p.Y)));
    }

    private static SceneMaterial Material(ModelDocument document, SceneNode node)
    {
        return document.Materials[Assert.Single(document.Meshes[node.MeshIndex!.Value].Primitives).MaterialIndex!.Value];
    }

    private static JsonObject FlatsRow(ModelDocument document)
    {
        return ArenaMifSceneModelReaderTests.Row(document, ArenaSceneNativeState.FlatsKind);
    }

    /// <summary>Whether a PNG carries a chunk of the given type.</summary>
    private static bool HasChunk(ReadOnlySpan<byte> png, string type)
    {
        var offset = 8;
        while (offset + 8 <= png.Length)
        {
            var length = BinaryPrimitives.ReadInt32BigEndian(png[offset..]);
            if (Encoding.ASCII.GetString(png.Slice(offset + 4, 4)) == type)
            {
                return true;
            }

            offset += 12 + length;
        }

        return false;
    }
}
