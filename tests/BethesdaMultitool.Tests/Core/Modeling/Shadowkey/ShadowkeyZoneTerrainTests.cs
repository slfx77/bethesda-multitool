using System.Buffers.Binary;
using System.Numerics;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Core.Modeling.Shadowkey;
using BethesdaMultitool.Tests.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Shadowkey.ShadowkeyModelTestSupport;

namespace BethesdaMultitool.Tests.Core.Modeling.Shadowkey;

/// <summary>
///     The zone terrain document (<see cref="ShadowkeyZoneTerrain" />, design 2026-10-26 with the review applied) on builder
///     zones, through the zone reader: the light per triangle and its variant images, the drawer's triangles written
///     reversed, the folds, zero-area and edge-on triangles, the roofs and sky lids with their layer sets, the texture
///     coordinates, the sampler, the diagnostics, the native row and the zone without interior cells. Each expected value
///     is derived by hand in the comments (and reproduced by the package's Python oracle).
/// </summary>
public sealed class ShadowkeyZoneTerrainTests
{
    private const string Stem = "testzone";

    /// <summary>The floor fold zone's stem (<see cref="FloorFoldZone" />).</summary>
    private const string FloorFoldStem = "floorfold";

    /// <summary>
    ///     Cell (1, 1) of a 4 x 4 zone lit 0x3F00 among 0x400 cells: its floor's first triangle (slots 0, 1, 2 at grid
    ///     corners (1, 2), (2, 2), (2, 1)) draws row 3 x 0x400 / 768 = 4, its second (slots 0, 2, 3, with corner (1, 1))
    ///     (0x400 + 0x400 + 0x3F00) / 768 = 23, so the face binds two variants. Control: a light per quad (the mean of the
    ///     four corners, 0x12C0, row 18) would bind one, r18, which no primitive names.
    /// </summary>
    [Fact]
    public void AQuadWhoseTrianglesCentroidToTwoRows_BindsTwoVariants()
    {
        var lights = Enumerable.Repeat((ushort)0x400, 16).ToArray();
        lights[1 * 4 + 1] = 0x3F00;

        var document = ReadZone(new ShadowkeyTestBuilder.Zone { Lights = lights }.Build()).Document;

        var main = Mesh(document, " terrain");
        var low = main.Primitives.Single(static p => p.Name == "floor/ztx00/r04");
        var high = main.Primitives.Single(static p => p.Name == "floor/ztx00/r23");
        Assert.Equal(7 * 3, low.Vertices.Count);
        // The second triangle of cell (1, 1), written (v3, v2, v0): slot 3 (1, 1), slot 2 (2, 1), slot 0 (1, 2).
        Assert.Equal(new[] { new Vector3(256, 256, 0), new Vector3(512, 256, 0), new Vector3(256, 512, 0) },
            high.Vertices.Select(static v => v.Position));
        Assert.DoesNotContain(document.Meshes.SelectMany(static m => m.Primitives), static p => p.Name.EndsWith("/r18", StringComparison.Ordinal));
        Assert.Equal(new[] { (0, 4), (0, 23), (1, 4), (1, 23) }, ShadowkeyTerrainDigest.Variants(document, Stem).Order());
        Assert.Equal(document.Materials[high.MaterialIndex!.Value].Name,
            document.Materials.Single(static m => m.Name.EndsWith("testzone.ztx00@r23", StringComparison.Ordinal)).Name);
    }

    /// <summary>
    ///     A variant is the base texture's indexed PNG with its PLTE replaced by the <c>.zlu</c> row, each 4-bit channel
    ///     times 17, and every other chunk kept byte for byte (IHDR, IDAT: the stored indices). On the recognizable table,
    ///     row 4's entry i is (4 &lt;&lt; 7) | (i &amp; 127), so PLTE entry 6 is (2 x 17, 0, 6 x 17) = (34, 0, 102), an opaque
    ///     color (no tRNS). Control: the base image's PLTE is the <c>.pal</c>'s colors, magenta (255, 0, 255) at entry 6.
    /// </summary>
    [Fact]
    public void AVariantPng_DiffersFromItsBaseOnlyInItsPalette_WhichIsTheRowTimes17()
    {
        var document = ReadZone(new ShadowkeyTestBuilder.Zone { RecognizableLightTable = true }.Build()).Document;
        var baseIndex = document.Images.ToList()
            .FindIndex(static i => i.Source?.Container == ShadowkeyModelImages.TextureContainer);
        var variant = document.Images.Single(static i => i.Name.EndsWith("testzone.ztx00@r04", StringComparison.Ordinal));

        var source = variant.Source!;
        var derivation = source.Derivation!;
        var derived = derivation.Payload!.Content.ToArray();
        var stored = document.Images[baseIndex].Source!.StandardPayload!.Payload.Content.ToArray();

        Assert.Equal(ShadowkeyModelImages.LightRowContainer, source.Container);
        Assert.Equal(SceneImageOrigin.Derived, source.Origin);
        Assert.Null(source.Original);
        Assert.Equal(ShadowkeyModelImages.LightRowRecipe, derivation.Recipe);
        Assert.Equal(new[] { baseIndex }, derivation.InputImageIndices);
        var variantChunks = Chunks(derived);
        var baseChunks = Chunks(stored);
        Assert.Equal(baseChunks.Select(static c => c.Type), variantChunks.Select(static c => c.Type));
        Assert.Equal(baseChunks.Single(static c => c.Type == "IHDR").Data, variantChunks.Single(static c => c.Type == "IHDR").Data);
        Assert.Equal(Concat(baseChunks, "IDAT"), Concat(variantChunks, "IDAT"));
        var palette = variantChunks.Single(static c => c.Type == "PLTE").Data;
        for (var index = 0; index < 256; index++)
        {
            var entry = (4 << 7) | (index & 127);
            Assert.Equal(new[] { (byte)(((entry >> 8) & 15) * 17), (byte)(((entry >> 4) & 15) * 17), (byte)((entry & 15) * 17) },
                palette.AsSpan(index * 3, 3).ToArray());
        }

        Assert.Equal(new byte[] { 34, 0, 102 }, palette.AsSpan(18, 3).ToArray());
        Assert.DoesNotContain(variantChunks, static c => c.Type == "tRNS");
        var basePalette = baseChunks.Single(static c => c.Type == "PLTE").Data;
        Assert.Equal(new byte[] { 255, 0, 255 }, basePalette.AsSpan(18, 3).ToArray());
        Assert.NotEqual(basePalette, palette);
        // The variant describes the same indexed PNG as its base's standard payload (no tRNS: every texel opaque).
        var baseDescriptor = document.Images[baseIndex].Source!.StandardPayload!.Descriptor;
        Assert.Equal((baseDescriptor.Width, baseDescriptor.Height, baseDescriptor.Channels),
            (source.Descriptor.Width, source.Descriptor.Height, source.Descriptor.Channels));
        Assert.Equal(SceneTextureChannels.Indexed, source.Descriptor.Channels);
    }

    /// <summary>
    ///     The game draws a quad as (v0, v1, v2) and (v0, v2, v3), split on the slot 0 to slot 2 diagonal, and the document
    ///     writes them reversed, (v2, v1, v0) and (v3, v2, v0). Cell (1, 1)'s floor (0, 0x40, 0x100, 0x20) is not planar, so
    ///     the diagonal is visible: slot 0 (256, 512, 0), slot 1 (512, 512, 64), slot 2 (512, 256, 256), slot 3 (256, 256,
    ///     32). Control: the other diagonal (slot 1 to slot 3) gives triangles that hold slots 1 and 3 together.
    /// </summary>
    [Fact]
    public void TheTriangles_AreTheDrawersWrittenReversed_OnTheSlot0ToSlot2Diagonal()
    {
        var cells = Enumerable.Repeat(((byte)0, (ushort)0), 16).ToArray();
        cells[1 * 4 + 1] = (0, 1);
        var document = ReadZone(new ShadowkeyTestBuilder.Zone
        {
            Cells = cells,
            Prototypes =
            [
                ShadowkeyTestBuilder.Prototype.Flat,
                new ShadowkeyTestBuilder.Prototype([0, 0x40, 0x100, 0x20], [0x400, 0x400, 0x400, 0x400])
            ]
        }.Build()).Document;

        var floor = Mesh(document, " terrain").Primitives.Single(static p => p.Name == "floor/ztx00/r04");
        var slot0 = new Vector3(256, 512, 0);
        var slot1 = new Vector3(512, 512, 64);
        var slot2 = new Vector3(512, 256, 256);
        var slot3 = new Vector3(256, 256, 32);

        Assert.Equal(new[] { slot2, slot1, slot0, slot3, slot2, slot0 },
            floor.Vertices.Take(6).Select(static v => v.Position));
        Assert.Equal(Enumerable.Range(0, floor.Vertices.Count), floor.Indices);
        var first = floor.Vertices.Take(3).Select(static v => v.Position).ToList();
        var second = floor.Vertices.Skip(3).Take(3).Select(static v => v.Position).ToList();
        Assert.False(first.Contains(slot1) && first.Contains(slot3));
        Assert.False(second.Contains(slot1) && second.Contains(slot3));
        Assert.Equal(SceneNormalMode.Flat, floor.NormalMode);
        Assert.Null(floor.Faces);
    }

    /// <summary>
    ///     The fold zone's east riser of (1, 1) (ShadowkeyTileQuadsTests.FoldZone): its first triangle faces into the cell
    ///     (cross product (-32,768, 0, 0) against the east wall's front (-1, 0, 0)), its second is wound against it
    ///     ((65,536, 0, 0)) and is dropped, the game culling it from every side it draws the wall from. Under flag 0x08 on
    ///     the cell (see-through: the game draws the wall from both sides) it is kept as stored.
    /// </summary>
    [Fact]
    public void AFoldedRiser_DropsItsInvertedTriangle_UnlessTheCellIsSeeThrough()
    {
        var dropped = ReadZone(ShadowkeyTileQuadsTests.FoldZone(0).Build(), "fold").Document;
        var kept = ReadZone(ShadowkeyTileQuadsTests.FoldZone(ShadowkeyMapCell.SeeThroughFlag).Build(), "fold").Document;

        Assert.Equal(3, Mesh(dropped, " terrain", "fold").Primitives.Single(static p => p.Name == "riser/ztx01/r04")
            .Vertices.Count);
        Assert.Equal(6, Mesh(kept, " terrain", "fold").Primitives.Single(static p => p.Name == "riser/ztx01/r04")
            .Vertices.Count);
        var droppedRow = TerrainRow(dropped);
        var keptRow = TerrainRow(kept);
        Assert.Equal(1, droppedRow["invertedDropped"]!.GetValue<int>());
        Assert.Equal(0, keptRow["invertedDropped"]!.GetValue<int>());
        Assert.Equal(1, keptRow["invertedKept"]!["riser"]!.GetValue<int>());
        Assert.Contains(dropped.Diagnostics, static d => d.Code == ShadowkeyModelDiagnostics.FoldedTriangles);
        Assert.Contains(kept.Diagnostics, static d => d.Code == ShadowkeyModelDiagnostics.FoldedTriangles);
    }

    /// <summary>
    ///     ⚑ Package review SF3: a floor the nudges fold keeps its inverted triangle only under flag 0x04 on the
    ///     DRAWN cell (the game draws that floor with the eye below its reference too). The floor fold zone
    ///     (<see cref="FloorFoldZone" />): cell (1, 1)'s nudge 1 moves grid corner (1, 1) to (384, 384) and cell
    ///     (1, 2)'s nudge 8 moves grid corner (1, 2) to (256, 384), so the floor's slots are 0 (256, 0, 384), 1 (512,
    ///     0, 512), 2 (512, 0, 256) and 3 (384, 0, 384) in the game's (x, height, row). Its first triangle's cross
    ///     product along the height axis is +65,536 (front), its second's -16,384 (wound against the floor's up front).
    ///     Flag 0x04 on (1, 1): both are drawn, the second as stored, written (v3, v2, v0) = (384, 384, 0), (512, 256,
    ///     0), (256, 384, 0): 6 floor vertices, invertedKept floor 1. Controls, each dropping it (3 floor vertices,
    ///     invertedDropped 1, no kept fold): flags 0; flag 0x08 on (1, 1) (the see-through rule keeps walls, not
    ///     floors); flag 0x04 on (1, 2), the cell whose nudge moves slot 0, instead of the drawn cell. And flag 0x04
    ///     keeps floors only: the same fold in the cell's top is dropped under it, as is the fold zone's riser. The
    ///     underside (slots 3, 2, 1, 0) stays front through the same nudges. The package's gate-2 oracle
    ///     (<c>shadowkey_cover.terrain_triangles</c>) gives the same triangles from the bytes.
    /// </summary>
    [Fact]
    public void AFloorFoldedByNudges_KeepsItsInvertedTriangle_OnlyUnderFlag0x04OnTheDrawnCell()
    {
        const byte fromBelow = ShadowkeyMapCell.FloorFromBelowFlag;
        var kept = ReadZone(FloorFoldZone(fromBelow).Build(), FloorFoldStem).Document;
        var dropped = ReadZone(FloorFoldZone(0).Build(), FloorFoldStem).Document;
        var seeThrough = ReadZone(FloorFoldZone(ShadowkeyMapCell.SeeThroughFlag).Build(), FloorFoldStem).Document;
        var nudgeCell = ReadZone(FloorFoldZone(0, fromBelow).Build(), FloorFoldStem).Document;
        var withTop = ReadZone(FloorFoldZone(fromBelow, drawsTop: true).Build(), FloorFoldStem).Document;
        var riser = ReadZone(ShadowkeyTileQuadsTests.FoldZone(fromBelow).Build(), "fold").Document;

        var slot0 = new Vector3(256, 384, 0);
        var slot1 = new Vector3(512, 512, 0);
        var slot2 = new Vector3(512, 256, 0);
        var slot3 = new Vector3(384, 384, 0);
        Assert.Equal(new[] { slot2, slot1, slot0, slot3, slot2, slot0 }, FloorFoldPositions(kept));
        var keptRow = TerrainRow(kept);
        Assert.Equal(1, keptRow["invertedKept"]!["floor"]!.GetValue<int>());
        Assert.Equal(0, keptRow["invertedDropped"]!.GetValue<int>());
        Assert.Equal(4, keptRow["kept"]!.GetValue<int>());
        Assert.Contains(kept.Diagnostics, static d => d.Code == ShadowkeyModelDiagnostics.FoldedTriangles);
        Assert.Equal(6, Mesh(kept, " terrain", FloorFoldStem).Primitives
            .Single(static p => p.Name == "underside/ztx01/r04").Vertices.Count);
        foreach (var control in new[] { dropped, seeThrough, nudgeCell })
        {
            Assert.Equal(new[] { slot2, slot1, slot0 }, FloorFoldPositions(control));
            var row = TerrainRow(control);
            Assert.Equal(1, row["invertedDropped"]!.GetValue<int>());
            Assert.Equal("{}", row["invertedKept"]!.ToJsonString());
        }

        Assert.Equal(6, FloorFoldPositions(withTop).Count);
        Assert.Equal(3, Mesh(withTop, " terrain roofs", FloorFoldStem).Primitives
            .Single(static p => p.Name == "top/ztx00/r04").Vertices.Count);
        Assert.Equal("""{"floor":1}""", TerrainRow(withTop)["invertedKept"]!.ToJsonString());
        Assert.Equal(1, TerrainRow(withTop)["invertedDropped"]!.GetValue<int>());
        Assert.Equal(3, Mesh(riser, " terrain", "fold").Primitives.Single(static p => p.Name == "riser/ztx01/r04")
            .Vertices.Count);
        Assert.Equal(1, TerrainRow(riser)["invertedDropped"]!.GetValue<int>());
        Assert.Equal("{}", TerrainRow(riser)["invertedKept"]!.ToJsonString());
    }

    /// <summary>
    ///     ⚑ Design review M2: cell (1, 1) with floor (0, 0, 0x100, 0) nudges its corner (1, 1) by (+128, +128) onto the floor's
    ///     slot 0 to slot 2 diagonal. The floor's second triangle is then a vertical sliver, cross product (-32,768, 0,
    ///     -32,768) in the game's (x, height, row) frame: real and edge-on, so it is KEPT (single-sided, shown from the side it
    ///     faces), written (v3, v2, v0) = (384, 384, 0), (512, 256, 256), (256, 512, 0). Its top's second triangle is the same
    ///     plan triangle at one height, zero area, and is dropped. Control: the pre-review axis test (degenerate = no
    ///     component along the front) would drop the sliver as well, leaving 7 floor triangles.
    /// </summary>
    [Fact]
    public void ANudgeMadeVerticalSliver_IsKept_AndAZeroAreaTriangleIsDropped()
    {
        var cells = Enumerable.Repeat(((byte)0, (ushort)0), 16).ToArray();
        cells[1 * 4 + 1] = (0, 1);
        var document = ReadZone(new ShadowkeyTestBuilder.Zone
        {
            Cells = cells,
            Prototypes =
            [
                ShadowkeyTestBuilder.Prototype.Flat,
                new ShadowkeyTestBuilder.Prototype([0, 0, 0x100, 0], [0x400, 0x400, 0x400, 0x400]) { Nudge = 1 }
            ]
        }.Build()).Document;

        var records = ShadowkeyTerrainDigest.Records(document, Stem);
        var floor = Mesh(document, " terrain").Primitives.Single(static p => p.Name == "floor/ztx00/r04");

        Assert.Equal(new[] { new Vector3(384, 384, 0), new Vector3(512, 256, 256), new Vector3(256, 512, 0) },
            floor.Vertices.Skip(3).Take(3).Select(static v => v.Position));
        var triangles = ShadowkeyTerrainDigest.Triangles(records);
        Assert.Equal(8, triangles["main/floor"]);
        Assert.Equal(7, triangles["roofs/top"]);
        var row = TerrainRow(document);
        Assert.Equal(1, row["edgeOn"]!.GetValue<int>());
        Assert.Equal(1, row["degenerate"]!.GetValue<int>());
    }

    /// <summary>
    ///     The top of an open cell lands in the roofs node when its underside is drawn and in the sky lids node when the
    ///     underside is 0xFF (cell (1, 1) here); each node has its own mesh and layer set, default ON, whose one member is that
    ///     node. Control: the builder's default zone (every underside drawn) has no sky lids node and no sky lids set.
    /// </summary>
    [Fact]
    public void RoofsAndSkyLids_AreTheirOwnNodesAndLayerSets_OnByDefault()
    {
        var cells = Enumerable.Repeat(((byte)0, (ushort)0), 16).ToArray();
        cells[1 * 4 + 1] = (0, 1);
        var document = ReadZone(new ShadowkeyTestBuilder.Zone
        {
            Cells = cells,
            Prototypes =
            [
                ShadowkeyTestBuilder.Prototype.Flat,
                ShadowkeyTestBuilder.Prototype.Flat with { Underside = ShadowkeyCellPrototype.NoSurface }
            ]
        }.Build()).Document;
        var plain = ReadZone(new ShadowkeyTestBuilder.Zone().Build()).Document;

        var records = ShadowkeyTerrainDigest.Records(document, Stem);
        Assert.Equal(new[] { ("main/floor", 8), ("main/underside", 6), ("roofs/top", 6), ("skyLids/top", 2) },
            ShadowkeyTerrainDigest.Triangles(records).Select(static pair => (pair.Key, pair.Value)));
        var roofs = Set(document, ShadowkeyZoneTerrain.RoofsLayerSetId);
        var lids = Set(document, ShadowkeyZoneTerrain.SkyLidsLayerSetId);
        Assert.Equal(new[] { NodeIndex(document, " terrain roofs") }, roofs.Members);
        Assert.Equal(new[] { NodeIndex(document, " terrain sky lids") }, lids.Members);
        Assert.True(roofs.DefaultOn);
        Assert.True(lids.DefaultOn);
        Assert.Equal(ShadowkeyZoneTerrain.RoofsLabel, roofs.Label);
        Assert.Equal(ShadowkeyZoneTerrain.SkyLidsLabel, lids.Label);
        Assert.Equal(ShadowkeyZoneTerrain.LayerSourceKind, roofs.SourceKind);
        Assert.Null(roofs.ExclusiveGroup);
        Assert.Contains(plain.LayerSets, static s => s.Id == ShadowkeyZoneTerrain.RoofsLayerSetId);
        Assert.DoesNotContain(plain.LayerSets, static s => s.Id == ShadowkeyZoneTerrain.SkyLidsLayerSetId);
        Assert.DoesNotContain(plain.Meshes, static m => m.Name.EndsWith(" terrain sky lids", StringComparison.Ordinal));
        SceneValidation.ValidateStructure(document);
    }

    /// <summary>
    ///     Floors through surface 0 (s0 2, s1 3, offU 33, offV -16): cell (1, 1)'s corners X, R in {256, 512} give u =
    ///     (X + 33) &lt;&lt; 2 = 1,156 or 2,180, u &gt;&gt; 7 = 9 or 17, and v = (R - 16) &lt;&lt; 3 = 3,968 or 1,920,
    ///     v &gt;&gt; 7 = 31 or 15, V = 256 - that = 225 or 241 (in 1/256 repeat). Tops through surface 2 (7, 7, 33, 0):
    ///     u &gt;&gt; 7 = X + 33 = 289 or 545 and V = 256 - R = -256 or 0, each triangle shifted by whole repeats so its
    ///     smallest U and V lie in [0, 1): U - 256, V + 256. Control: the unquantized U of slot 0, 1,156 / 32,768, is not
    ///     9 / 256.
    /// </summary>
    [Fact]
    public void TheUvs_AreTheHandValues_EachTriangleShiftedIntoTheFirstRepeat()
    {
        var document = ReadZone(new ShadowkeyTestBuilder.Zone
        {
            Prototypes = [ShadowkeyTestBuilder.Prototype.Flat with { Top = 2 }],
            Surfaces =
            [
                new ShadowkeyTestBuilder.Surface(2, 3, 33, -16, 0, 0), ShadowkeyTestBuilder.Surface.Plain(1),
                new ShadowkeyTestBuilder.Surface(7, 7, 33, 0, 0, 0)
            ]
        }.Build()).Document;

        var floor = Mesh(document, " terrain").Primitives.Single(static p => p.Name == "floor/ztx00/r04");
        var top = Mesh(document, " terrain roofs").Primitives.Single(static p => p.Name == "top/ztx00/r04");

        Assert.Equal(new[] { (17, 241), (17, 225), (9, 225), (9, 241), (17, 241), (9, 225) },
            floor.Vertices.Take(6).Select(static v => (Half(v.TexCoord.X), Half(v.TexCoord.Y))));
        Assert.Equal(new[] { (289, 256), (289, 0), (33, 0), (33, 256), (289, 256), (33, 0) },
            top.Vertices.Take(6).Select(static v => (Half(v.TexCoord.X), Half(v.TexCoord.Y))));
        Assert.NotEqual(1156f / 32768f, floor.Vertices[2].TexCoord.X);
    }

    /// <summary>One sampler, Repeat and Nearest on both axes (one texel per pixel, as the rasterizers sample).</summary>
    [Fact]
    public void TheSampler_IsRepeatNearest()
    {
        var document = ReadZone(new ShadowkeyTestBuilder.Zone().Build()).Document;

        var floor = Mesh(document, " terrain").Primitives.Single(static p => p.Name == "floor/ztx00/r04");
        var material = document.Materials[floor.MaterialIndex!.Value];
        var binding = material.Texture!.Value;

        Assert.Equal(new SceneSampler(SceneTextureWrap.Repeat, SceneTextureWrap.Repeat, SceneTextureFilter.Nearest,
            SceneTextureFilter.Nearest), document.Samplers[binding.SamplerIndex]);
        Assert.True(material.Unlit);
        Assert.False(material.DoubleSided);
        Assert.Equal(SceneAlphaMode.Opaque, material.AlphaMode);
    }

    /// <summary>
    ///     The zone's terrain diagnostics: the static face selection, the light per triangle and the view terms not drawn;
    ///     no fold on the default zone; the retired <c>tile-texturing-unresolved</c> is gone.
    /// </summary>
    [Fact]
    public void TheDiagnostics_StateTheStandIns_AndTheRetiredCodeIsGone()
    {
        var codes = ReadZone(new ShadowkeyTestBuilder.Zone().Build()).Document.Diagnostics.Select(static d => d.Code)
            .ToHashSet();

        Assert.Contains(ShadowkeyModelDiagnostics.StaticFaceSelection, codes);
        Assert.Contains(ShadowkeyModelDiagnostics.LightPerTriangle, codes);
        Assert.Contains(ShadowkeyModelDiagnostics.ViewTermsNotDrawn, codes);
        Assert.DoesNotContain(ShadowkeyModelDiagnostics.FoldedTriangles, codes);
        Assert.DoesNotContain("bmt.shadowkey.zone.tile-texturing-unresolved", codes);
    }

    /// <summary>
    ///     The terrain row of the default zone (four interior cells, each a floor, an underside and a roof): faces and
    ///     triangles per node and kind, the variants [texture, row, image, material] after the two base images, its rules,
    ///     at payload version 2.
    /// </summary>
    [Fact]
    public void TheTerrainRow_CountsTheFaces_AndListsTheVariants()
    {
        var document = ReadZone(new ShadowkeyTestBuilder.Zone().Build()).Document;
        var state = document.NativeStates.Single(static s => s.Kind == ShadowkeyModelNativeState.ZoneTerrainKind);
        var row = JsonNode.Parse(state.PayloadJson)!;

        Assert.Equal(ShadowkeyModelNativeState.ZoneReadPayloadVersion, state.Version);
        Assert.Equal("""{"floor":4,"underside":4}""", row["faces"]!["main"]!.ToJsonString());
        Assert.Equal("""{"top":4}""", row["faces"]!["roofs"]!.ToJsonString());
        Assert.Equal("{}", row["faces"]!["skyLids"]!.ToJsonString());
        Assert.Equal("""{"floor":8,"underside":8}""", row["triangles"]!["main"]!.ToJsonString());
        Assert.Equal(24, row["kept"]!.GetValue<int>());
        Assert.Equal("[[0,4,2,0],[1,4,3,1]]", row["variants"]!.ToJsonString());
        Assert.Equal(ShadowkeyZoneShading.FaceRule, row["faceRule"]!.GetValue<string>());
        Assert.Equal(ShadowkeyZoneShading.LightRule, row["lightRule"]!.GetValue<string>());
        Assert.Null(row["nodes"]!["skyLids"]);
        Assert.Equal(NodeIndex(document, " terrain roofs"), row["nodes"]!["roofs"]!.GetValue<int>());
    }

    /// <summary>
    ///     ⚑ Design review M4: a grid with no interior cell (2 x 2) draws no face. The terrain is its root node without a
    ///     mesh: no terrain mesh, no variant image or material, no layer set and no light-per-triangle diagnostic, and the
    ///     document is structurally valid (a mesh without primitives would not be).
    /// </summary>
    [Fact]
    public void AGridWithoutInteriorCells_HasATerrainNodeWithoutAMesh()
    {
        var result = ReadZone(new ShadowkeyTestBuilder.Zone { Width = 2, Height = 2 }.Build());
        var document = result.Document;

        SceneValidation.ValidateStructure(document);
        var terrain = document.Nodes.Single(static n => n.Name.EndsWith(" terrain", StringComparison.Ordinal));
        Assert.Null(terrain.MeshIndex);
        Assert.Empty(terrain.Children);
        Assert.DoesNotContain(document.Meshes, static m => m.Name.Contains(" terrain", StringComparison.Ordinal));
        Assert.DoesNotContain(document.Images, static i => i.Source?.Container == ShadowkeyModelImages.LightRowContainer);
        Assert.Empty(ShadowkeyTerrainDigest.Variants(document, Stem));
        Assert.DoesNotContain(document.LayerSets, static s => s.SourceKind == ShadowkeyZoneTerrain.LayerSourceKind);
        Assert.DoesNotContain(document.Diagnostics, static d => d.Code == ShadowkeyModelDiagnostics.LightPerTriangle);
        Assert.Equal(0, TerrainRow(document)["kept"]!.GetValue<int>());
        // The two .ztx base images stay, as the textures of the zone.
        Assert.Equal(2, document.Images.Count(static i => i.Source?.Container == ShadowkeyModelImages.TextureContainer));
    }

    private static int Half(float value)
    {
        return (int)MathF.Round(value * 256f);
    }

    /// <summary>
    ///     The floor fold zone (3 x 3, so only cell (1, 1) draws): (1, 1) a flat room (floor 0, ceiling 0x400) whose nudge 1
    ///     moves grid corner (1, 1) by (+128, +128), its top 0xFF unless <paramref name="drawsTop" /> (then surface 0, the
    ///     floor's); the border cell (1, 2) a flat room whose nudge 8 moves grid corner (1, 2) by (0, -128); every other
    ///     cell the flat room. Surfaces 0 (texture 0: floors, tops) and 1 (texture 1: undersides), lights 0 (row 4).
    /// </summary>
    /// <param name="drawnCellFlags">Cell (1, 1)'s flags.</param>
    /// <param name="nudgeCellFlags">Cell (1, 2)'s flags.</param>
    /// <param name="drawsTop">Whether (1, 1) draws its ceiling top.</param>
    private static ShadowkeyTestBuilder.Zone FloorFoldZone(byte drawnCellFlags, byte nudgeCellFlags = 0,
        bool drawsTop = false)
    {
        var cells = Enumerable.Repeat(((byte)0, (ushort)0), 9).ToArray();
        cells[1 * 3 + 1] = (drawnCellFlags, 1);
        cells[2 * 3 + 1] = (nudgeCellFlags, 2);
        return new ShadowkeyTestBuilder.Zone
        {
            Stem = FloorFoldStem,
            Width = 3,
            Height = 3,
            Cells = cells,
            Prototypes =
            [
                ShadowkeyTestBuilder.Prototype.Flat,
                ShadowkeyTestBuilder.Prototype.Flat with
                {
                    Nudge = 1, Top = drawsTop ? (byte)0 : ShadowkeyCellPrototype.NoSurface
                },
                ShadowkeyTestBuilder.Prototype.Flat with { Nudge = 8 }
            ]
        };
    }

    /// <summary>The floor fold zone's floor vertices in document order.</summary>
    private static List<Vector3> FloorFoldPositions(ModelDocument document)
    {
        return Mesh(document, " terrain", FloorFoldStem).Primitives.Single(static p => p.Name == "floor/ztx00/r04")
            .Vertices.Select(static v => v.Position).ToList();
    }

    private static SceneMesh Mesh(ModelDocument document, string suffix, string stem = Stem)
    {
        return document.Meshes.Single(m => m.Name.EndsWith(stem + suffix, StringComparison.Ordinal));
    }

    private static int NodeIndex(ModelDocument document, string suffix)
    {
        var indices = Enumerable.Range(0, document.Nodes.Count)
            .Where(i => document.Nodes[i].Name.EndsWith(Stem + suffix, StringComparison.Ordinal)).ToList();
        return Assert.Single(indices);
    }

    private static SceneLayerSet Set(ModelDocument document, string id)
    {
        return document.LayerSets.Single(s => s.Id == id);
    }

    private static JsonNode TerrainRow(ModelDocument document)
    {
        return JsonNode.Parse(document.NativeStates
            .Single(static s => s.Kind == ShadowkeyModelNativeState.ZoneTerrainKind).PayloadJson)!;
    }

    /// <summary>A PNG's chunks in order (type, data), the signature skipped and the CRCs not checked.</summary>
    private static List<(string Type, byte[] Data)> Chunks(byte[] png)
    {
        var chunks = new List<(string, byte[])>();
        for (var offset = 8; offset < png.Length;)
        {
            var length = (int)BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(offset));
            var type = System.Text.Encoding.ASCII.GetString(png, offset + 4, 4);
            chunks.Add((type, png.AsSpan(offset + 8, length).ToArray()));
            offset += length + 12;
        }

        return chunks;
    }

    private static byte[] Concat(List<(string Type, byte[] Data)> chunks, string type)
    {
        return chunks.Where(c => c.Type == type).SelectMany(static c => c.Data).ToArray();
    }
}
