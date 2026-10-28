using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Core.Modeling.Shadowkey;
using BethesdaMultitool.Tests.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Shadowkey.ShadowkeyModelTestSupport;

namespace BethesdaMultitool.Tests.Core.Modeling.Shadowkey;

/// <summary>
///     The zone reader's composed document (cut-2 plan section 4; slices 7 and 8; the zone textures 2026-10-26) on builder
///     zone sets: the terrain of the one face rule, textured and lit, against the Python oracle's golden digests, the
///     palette with its light table and no key (the game draws the magenta entry; reverse-engineered 2026-10-12), the
///     textures and their light-row variants, the sky, the placements with their matrices and keyed skins, and the
///     refusals, each with its control.
/// </summary>
public class ShadowkeyZoneModelReaderTests
{
    // The Python oracle's digests of golden_zone (shadowkey_cover.py selfcheck, golden.terrain): the canonical terrain
    // records and the (texture, row) variants (ShadowkeyTerrainDigest).
    private const string GoldenTerrain = "fbf8c460f79a1d8e8be1f7e7aaca23d0addf6dfaa51d1404b9f99668db3eb264";
    private const string GoldenVariants = "094a754309d4bc463aa0683a6ce2723ade372f7e1111e5b8204906ec10e17b2a";

    private static ShadowkeyTestBuilder.Zone PlacedZone(int extraPlacements = 0)
    {
        ShadowkeyTestBuilder.Placement[] placements =
        [
            new(256, 256, 0, 16384, 256, 100),
            new(300, 400, 10, 8192, 512, 200, Angle0: 5),
            new(100, 100, 0, 0, 256, 100),
            new(50, 50, 0, 0, 256, 300),
            new(60, 60, 0, 0, 256, 999)
        ];
        return new ShadowkeyTestBuilder.Zone
        {
            Records = [ShadowkeyTestBuilder.GoldenStatic(), ShadowkeyTestBuilder.GoldenAnimated()],
            Entities = [(100, 0), (200, 1), (300, 5)],
            Placements = [.. placements, .. Enumerable.Repeat(new ShadowkeyTestBuilder.Placement(10, 10, 0, 0, 256, 100),
                extraPlacements)]
        };
    }

    [Fact]
    public void Read_ComposesOneStructurallyValidZone()
    {
        var files = new ShadowkeyTestBuilder.Zone().Build();

        var result = ReadZone(files);
        var document = result.Document;

        SceneValidation.ValidateStructure(document);
        Assert.Equal(ShadowkeyModelFormatMetadata.ZoneFormatId, document.SourceFormat);
        Assert.Equal("testzone", document.Name);
        Assert.Same(ShadowkeyModelUnits.Units, document.Units);
        Assert.Same(ShadowkeyModelUnits.ZoneBasis, document.SourceBasis);
        Assert.Equal("zones/testzone.zmp", document.SourceProvenance!.RelativePath);
        Assert.Equal(Digest(files["testzone.zmp"]), document.SourceProvenance.Sha256);
        Assert.Contains("multitoolComposition", document.ExtrasJson!, StringComparison.Ordinal);
        Assert.Contains(document.Diagnostics, static d => d.Code == ShadowkeyModelDiagnostics.StaticFaceSelection);
        Assert.DoesNotContain(document.Diagnostics, static d => d.Code == "bmt.shadowkey.zone.tile-texturing-unresolved");
    }

    /// <summary>
    ///     The golden zone (ShadowkeyTileQuadsTests.GoldenZone, the oracle's golden_zone byte for byte): 48 drawn triangles
    ///     (main: 9 floor, 6 underside, 2 top, 13 riser, 10 downstand; roofs 4; sky lids 4; 4 zero-area triangles dropped)
    ///     through 17 (texture, row) variants, rows 7 to 29, pinned by the oracle's terrain and variant digests. The
    ///     raised cell (3, 2) nudges its grid corner (3, 2) by (+128, +128): cell (2, 2)'s floor reaches mesh unit
    ///     (896, 640) at height 0 and its east riser at the raised floor's 0x100.
    /// </summary>
    [Fact]
    public void TheTerrain_IsTheOneFaceRule_WithTheOraclesGoldenDigests()
    {
        var document = ReadZone(ShadowkeyTileQuadsTests.GoldenZone().Build(), "golden").Document;

        var records = ShadowkeyTerrainDigest.Records(document, "golden");
        var variants = ShadowkeyTerrainDigest.Variants(document, "golden");

        Assert.Equal(GoldenTerrain, ShadowkeyTerrainDigest.Digest(records));
        Assert.Equal(GoldenVariants, ShadowkeyTerrainDigest.VariantDigest(variants));
        Assert.Equal(new[]
            {
                ("main/downstand", 10), ("main/floor", 9), ("main/riser", 13), ("main/top", 2), ("main/underside", 6),
                ("roofs/top", 4), ("skyLids/top", 4)
            },
            ShadowkeyTerrainDigest.Triangles(records).Select(static pair => (pair.Key, pair.Value)));
        Assert.Equal(17, variants.Count);
        Assert.Equal((7, 29), (variants.Min(static v => v.Row), variants.Max(static v => v.Row)));
        var row = JsonNode.Parse(document.NativeStates
            .Single(static s => s.Kind == ShadowkeyModelNativeState.ZoneTerrainKind).PayloadJson)!;
        Assert.Equal(48, row["kept"]!.GetValue<int>());
        Assert.Equal(4, row["degenerate"]!.GetValue<int>());
        Assert.Contains(document.Diagnostics, static d => d.Code == ShadowkeyModelDiagnostics.FoldedTriangles);
        var main = document.Meshes.Single(static m => m.Name.EndsWith("golden terrain", StringComparison.Ordinal));
        Assert.Contains(main.Primitives.Where(static p => p.Name.StartsWith("floor/", StringComparison.Ordinal))
            .SelectMany(static p => p.Vertices), static v => v.Position == new Vector3(896, 640, 0));
        Assert.Contains(main.Primitives.Where(static p => p.Name.StartsWith("riser/", StringComparison.Ordinal))
            .SelectMany(static p => p.Vertices), static v => v.Position == new Vector3(896, 640, 0x100));
    }

    /// <summary>
    ///     The palette is typed with its light table and declares NO transparent index, even where the light table maps the
    ///     magenta entry 6 to 0x0F0F at every bank and level (the builder's default zone, the case that used to be keyed):
    ///     the game's .ztx rasterizers store that value with no compare (reverse-engineered from 6R51.APP 2026-10-12).
    /// </summary>
    [Fact]
    public void ThePalette_IsTypedWithItsLightTable_AndDeclaresNoKeyEvenWhereTheTablePinsMagenta()
    {
        var pinned = ReadZone(new ShadowkeyTestBuilder.Zone().Build()).Document;
        var unpinned = ReadZone(new ShadowkeyTestBuilder.Zone { LightTablePinsKey = false }.Build()).Document;

        var palette = Assert.Single(pinned.Palettes);
        Assert.Equal(ScenePaletteEncoding.Rgb8, palette.Encoding);
        Assert.Equal(256, palette.Entries.Count);
        Assert.Equal(new ScenePaletteEntry(0xFF, 0x00, 0xFF, 255), palette.Entries[6]);
        Assert.Equal(new ScenePaletteEntry(3, 252, 1, 255), palette.Entries[3]);
        Assert.Empty(palette.TransparentIndices);
        Assert.Null(palette.TransparencyRule);
        Assert.Equal(768, palette.OriginalByteLength);
        var table = Assert.Single(palette.AuxiliaryTables);
        Assert.Equal(("zlu", 131072), (table.Name, table.ByteLength));
        // The light table does pin entry 6 to 0x0F0F (the builder's default), so the empty key is the reader's rule.
        Assert.Equal(ShadowkeyLightTable.MagentaEntry,
            BinaryPrimitives.ReadUInt16LittleEndian(ShadowkeyCompressedFile.Inflate(
                new ShadowkeyTestBuilder.Zone().Build()["testzone.zlu"], "testzone.zlu").AsSpan(6 * 2)));
        Assert.Empty(Assert.Single(unpinned.Palettes).TransparentIndices);
    }

    [Fact]
    public void TheTextures_KeepTheStoredRows_AndThePngIsTopRowFirst()
    {
        var files = new ShadowkeyTestBuilder.Zone().Build();
        var stored = ShadowkeyCompressedFile.Inflate(files["testzone.ztx"], "testzone.ztx");

        var document = ReadZone(files).Document;

        // The composed zone also holds the terrain's light-row variants and the sky's skin image (cut-2 review finding 10),
        // so count the textures by their container, as the Bucket-B oracle does: the builder writes two .ztx textures, the
        // default zone draws them through row 4 (two variants) and one sky (its 256 x 256 window).
        var textures = document.Images.Where(static i => i.Source?.Container == ShadowkeyModelImages.TextureContainer)
            .ToList();
        Assert.Equal(2, textures.Count);
        Assert.Equal(2, document.Images.Count(static i => i.Source?.Container == ShadowkeyModelImages.LightRowContainer));
        Assert.Equal(5, document.Images.Count);
        Assert.Single(document.Images, static i => i.Source?.Container == ShadowkeyModelImages.SkinContainer);
        var image = textures[1];
        Assert.Equal(0, image.Source!.PaletteIndex);
        Assert.Equal(stored.AsSpan(1 + 16384, 16384).ToArray(), image.Source.Original!.Content.ToArray());
        var png = StandardPng(image);
        Assert.Equal(3, png.ColorType);
        // The builder writes stored row r of texture 1 as the value 128 + r, so the top row of the picture is 255.
        Assert.Equal(255, png.Samples[0]);
        Assert.Equal(128, png.Samples[127 * 128]);
        // Control: the stored order would put 128 first.
        Assert.NotEqual(stored[1 + 16384], png.Samples[0]);
        Assert.Empty(png.Alpha);
        Assert.Equal(768, png.Palette.Length);
        Assert.Equal(SceneAlphaMeaning.Opaque, image.Source.Descriptor.AlphaMeaning);

        // Texture 0 stores row r as the value r, so stored row 6 (top-down row 121) is the magenta entry 6: drawn as an
        // opaque color, as the game draws it.
        var magenta = StandardPng(textures[0]);
        Assert.Empty(magenta.Alpha);
        Assert.Equal(6, magenta.Samples[121 * 128]);
        Assert.Equal(new byte[] { 255, 0, 255, 255 }, magenta.Rgba().AsSpan(121 * 128 * 4, 4).ToArray());
    }

    /// <summary>
    ///     The terrain's materials are one per (texture, row) variant in first-use order, each bound to its variant image,
    ///     whose input is the base image of that texture, and each used: surfaces 0 and 2 draw texture 1 and surface 1
    ///     texture 0 here, so the first floor binds <c>testzone.ztx01@r04</c> and the first underside
    ///     <c>testzone.ztx00@r04</c>. The former neutral kind materials and per-surface materials are gone.
    /// </summary>
    [Fact]
    public void TheMaterials_AreOnePerVariant_EachBoundToItsVariantImage_AndUsed()
    {
        var document = ReadZone(new ShadowkeyTestBuilder.Zone { SurfaceTextures = [1, 0, 1] }.Build()).Document;

        var terrain = document.Materials.Take(2).ToList();
        Assert.EndsWith("testzone.ztx01@r04", terrain[0].Name, StringComparison.Ordinal);
        Assert.EndsWith("testzone.ztx00@r04", terrain[1].Name, StringComparison.Ordinal);
        var textures = Enumerable.Range(0, document.Images.Count)
            .Where(i => document.Images[i].Source?.Container == ShadowkeyModelImages.TextureContainer).ToList();
        foreach (var (material, texture) in terrain.Zip(new[] { 1, 0 }))
        {
            var image = document.Images[material.Texture!.Value.ImageIndex];
            Assert.Equal(material.Name, image.Name);
            Assert.Equal(new[] { textures[texture] }, image.Source!.Derivation!.InputImageIndices);
            Assert.Equal(SceneAlphaMode.Opaque, material.AlphaMode);
        }

        var used = document.Meshes.SelectMany(static m => m.Primitives).Select(static p => p.MaterialIndex).ToHashSet();
        Assert.Contains(0, used);
        Assert.Contains(1, used);
        Assert.DoesNotContain(document.Materials, static m => m.Name.Contains(".surface", StringComparison.Ordinal));
    }

    [Fact]
    public void TheSky_IsPlacedCameraCentered_AndAnUncountedHeaderIsDiagnosed()
    {
        var counted = ReadZone(new ShadowkeyTestBuilder.Zone().Build()).Document;
        var uncounted = ReadZone(new ShadowkeyTestBuilder.Zone
        {
            Sky = ShadowkeyTestBuilder.Zone.WindowSky(counted: false)
        }.Build()).Document;

        var sky = counted.Nodes.Single(static n => n.Name == ShadowkeyZoneComposition.SkyIdentity);
        Assert.True(sky.Presentation!.IsSky);
        // The sky drawer's composite (2026-10-27): turned, mirrored by the reader, doubled and lifted 270 above the eye.
        Assert.Equal(ShadowkeyModelUnits.SkyMatrix, sky.LocalTransform);
        Assert.NotEqual(ShadowkeyModelUnits.MeshToZone, sky.LocalTransform);
        // Its locations index the inflated payload, so the element names the file (cut-2 review finding 6), as a terrain
        // texture's does; the offset is inside the inflated payload, not the compressed file.
        var skin = counted.Images.Single(static i => i.Source?.Container == ShadowkeyModelImages.SkinContainer);
        Assert.Equal("inflated:testzone.zsk:skin:0", skin.Source!.Location!.ElementIdentity);
        Assert.EndsWith("testzone.zsk", skin.Source.Location.AssetReference!.Path, StringComparison.Ordinal);
        var texture = counted.Images.First(static i => i.Source?.Container == ShadowkeyModelImages.TextureContainer);
        Assert.Equal("inflated:testzone.ztx", texture.Source!.Location!.ElementIdentity);
        Assert.DoesNotContain(counted.Diagnostics, static d => d.Code == ShadowkeyModelDiagnostics.SkyTextureHeader);
        Assert.Contains(uncounted.Diagnostics, static d => d.Code == ShadowkeyModelDiagnostics.SkyTextureHeader);
    }

    [Fact]
    public void Placements_CarryTheirMatrices_AndShareTheirSlotsMesh()
    {
        var zone = PlacedZone();
        var files = zone.Build();

        var result = ReadZone(files);
        var document = result.Document;

        SceneValidation.ValidateStructure(document);
        for (var i = 0; i < 3; i++)
        {
            var node = document.Nodes.Single(n => n.Name == ShadowkeyZoneComposition.EntityIdentity(i));
            var placement = zone.Placements[i];
            var entity = new ShadowkeyEntity(placement.X, placement.Y, placement.Z, placement.Angle0, placement.Angle1,
                placement.Angle2, placement.Scale, placement.EntityId, "", "");
            Assert.Equal(ShadowkeyModelUnits.PlacementMatrix(entity), node.LocalTransform);
        }

        // Control: the legacy (x, z, y) map with +yaw is another matrix for the quarter turn.
        var turned = document.Nodes.Single(static n => n.Name == "ent:0").LocalTransform;
        var legacy = Matrix4x4.CreateRotationZ(16384 * MathF.Tau / 65536f);
        Assert.NotEqual(legacy.M12, turned.M12);
        // The row stands at (256, 256, 0); its origin is drawn 64 lower (0x10057190), not at the stored 0.
        Assert.Equal(new Vector3(256, 256, -64), turned.Translation);
        Assert.Equal(new Vector3(256, 255, -64), Vector3.Transform(Vector3.UnitX, turned));

        // Rows 0 and 2 place slot 0: their placed nodes share one mesh.
        int MeshOf(string identity)
        {
            var root = document.Nodes.Single(n => n.Name == identity);
            return document.Nodes[Assert.Single(root.Children)].MeshIndex!.Value;
        }

        Assert.Equal(MeshOf("ent:0"), MeshOf("ent:2"));
        Assert.NotEqual(MeshOf("ent:0"), MeshOf("ent:1"));
        // The animated slot is placed at frame 0, skin 0: no targets, no clips.
        Assert.Empty(document.Meshes[MeshOf("ent:1")].Primitives[0].MorphTargets);
        Assert.Empty(document.Animations);
    }

    /// <summary>
    ///     The rows' Init scripts set the drawn state (docs/formats/shadowkey-6r51-script-state-20261028.md): rows 0 and 2 both
    ///     place the two-skin animated slot 1; row 2's script sets SetSkin(1), SetScale(512) and PlayAnimation(1), so it
    ///     draws its own (slot 1, skin 1, frame 1) document with skin 1's displayed texels, at scale 2 (M23 = 2, the
    ///     row's .ent 256 replaced; near miss RawScale / 256 = 1) and frame 1's positions; row 0 keeps the shared (1, 0, 0)
    ///     document (near miss: the slot-only cache gives both one mesh). Row 3's field passes the rule but no file has its
    ///     name; row 1's script hides it at load, in the off-by-default layer set. The native rows carry the state, the
    ///     census the loaded scripts, and the diagnostics the new codes.
    /// </summary>
    [Fact]
    public void ScriptState_SetsSkinScaleFrameAndHiding()
    {
        var zone = new ShadowkeyTestBuilder.Zone
        {
            Records = [ShadowkeyTestBuilder.GoldenStatic(), ShadowkeyTestBuilder.GoldenAnimated()],
            Entities = [(100, 1), (200, 0)],
            Placements =
            [
                new(256, 256, 0, 0, 256, 100, Script: "plain.s"),
                new(300, 300, 0, 0, 256, 200, Script: @"monsters\Hider.s"),
                new(400, 400, 0, 0, 256, 100, Script: @"MONSTERS/Skinned.S"),
                new(500, 500, 0, 0, 256, 100, Script: "teleporter.s")
            ]
        };
        var files = zone.Build();
        files["plain.s"] = Encoding.Latin1.GetBytes("{ Init[ (s) { SetName(1); } ] }");
        files["monsters/skinned.s"] = Encoding.Latin1.GetBytes(
            "{ Init[ (s) { // SetSkin(0);\n SetSkin(1); SetScale(512); PlayAnimation(1); } ] }");
        files["monsters/Hider.s"] = Encoding.Latin1.GetBytes("{ Init[ (s) { ShowEntity(False); } ] }");

        var result = ReadZone(files);
        var document = result.Document;

        SceneValidation.ValidateStructure(document);
        int MeshOf(string identity)
        {
            var root = document.Nodes.Single(n => n.Name == identity);
            return document.Nodes[Assert.Single(root.Children)].MeshIndex!.Value;
        }

        Assert.NotEqual(MeshOf("ent:0"), MeshOf("ent:2"));
        var skinned = document.Meshes[MeshOf("ent:2")].Primitives[0];
        var plain = document.Meshes[MeshOf("ent:0")].Primitives[0];
        var skinnedImage = document.Images[document.Materials[skinned.MaterialIndex!.Value].Texture!.Value.ImageIndex];
        var plainImage = document.Images[document.Materials[plain.MaterialIndex!.Value].Texture!.Value.ImageIndex];
        Assert.NotEqual(plainImage.Source!.Original!.Sha256, skinnedImage.Source!.Original!.Sha256);
        // Frame 1 of vertex 0 is (3, -7, 11) stored, x shown negated; frame 0 is the origin.
        Assert.Contains(skinned.Vertices, static v => v.Position == new Vector3(-3, -7, 11));
        Assert.DoesNotContain(plain.Vertices, static v => v.Position == new Vector3(-3, -7, 11));
        var scaled = document.Nodes.Single(static n => n.Name == "ent:2").LocalTransform;
        Assert.Equal(2f, scaled.M23);
        Assert.NotEqual(1f, scaled.M23);

        var hidden = Assert.Single(document.LayerSets, static s => s.Id == ShadowkeyZoneComposition.HiddenLayerSetId);
        Assert.False(hidden.DefaultOn);
        Assert.Equal(document.Nodes.Select((n, i) => (n, i)).Single(static p => p.n.Name == "ent:1").i,
            Assert.Single(hidden.Members));

        var rows = document.NativeStates.Where(static s => s.Kind == ShadowkeyModelNativeState.ZonePlacementsKind)
            .SelectMany(static s => JsonNode.Parse(s.PayloadJson)!["records"]!.AsArray()).ToList();
        Assert.All(document.NativeStates.Where(static s => s.Kind == ShadowkeyModelNativeState.ZonePlacementsKind),
            static s => Assert.Equal(ShadowkeyModelNativeState.ZonePlacementsPayloadVersion, s.Version));
        Assert.Equal(1, rows[2]!["effective"]!["skin"]!.GetValue<int>());
        Assert.Equal(512, rows[2]!["effective"]!["rawScale"]!.GetValue<int>());
        Assert.Equal(1, rows[2]!["effective"]!["frame"]!.GetValue<int>());
        Assert.Equal(@"monsters\skinned.s", rows[2]!["scriptPath"]!.GetValue<string>());
        Assert.Equal("Absent", rows[3]!["scriptStatus"]!.GetValue<string>());
        Assert.True(rows[1]!["effective"]!["hidden"]!.GetValue<bool>());
        Assert.Equal(0, rows[0]!["effective"]!["skin"]!.GetValue<int>());

        Assert.Equal(ModelSourceCoverageKind.Typed, result.Coverage.GetClassification(@"script:monsters\skinned.s").Kind);
        Assert.Equal(ModelSourceCoverageKind.NativeOnly,
            result.Coverage.GetClassification(ShadowkeyModelCoverage.ScriptCallsOutsideInitIdentity).Kind);
        var codes = document.Diagnostics.Select(static d => d.Code).ToHashSet();
        Assert.Contains(ShadowkeyModelDiagnostics.PlacedSkinScripted, codes);
        Assert.Contains(ShadowkeyModelDiagnostics.ScriptAbsent, codes);
        Assert.Contains(ShadowkeyModelDiagnostics.HiddenAtLoad, codes);
        Assert.DoesNotContain(ShadowkeyModelDiagnostics.ScriptTolerated, codes);
    }

    /// <summary>A parsed script can make nine placement states exceed one native row without exceeding its own budget.</summary>
    [Fact]
    public void LongParsedScriptStates_SplitPlacementPayloadsWithoutLosingValues()
    {
        const int placementCount = 9;
        var expression = new string('x', 60_000);
        var scriptBytes = Encoding.Latin1.GetBytes("{ Init[ (s) { SetScale(" + expression + "); } ] }");
        Assert.True(scriptBytes.Length < ShadowkeySimkinScript.MaximumBytes);
        var script = ShadowkeySimkinScript.Parse(scriptBytes, "long.s");
        Assert.True(script.IsParsed);
        Assert.Equal(expression, ShadowkeyInitState.FromScript(script).ScaleExpression);
        // Each state keeps the expression in both init.scaleExpression and effective.notes, even before JSON overhead.
        Assert.True(placementCount * 2 * expression.Length > SceneNativeState.MaximumPayloadCharacters);
        var files = new ShadowkeyTestBuilder.Zone
        {
            Records = [ShadowkeyTestBuilder.GoldenStatic()],
            Entities = [(100, 0)],
            Placements = Enumerable.Range(0, placementCount)
                .Select(static i => new ShadowkeyTestBuilder.Placement(256 + i, 256, 0, 0, 256, 100, Script: "long.s"))
                .ToArray()
        }.Build();
        files["long.s"] = scriptBytes;
        var scaleNote = "SetScale(" + expression + "): the random scale is not known; the .ent scale is drawn";

        foreach (var detail in new[] { ModelNativeDetail.Metadata, ModelNativeDetail.Full })
        {
            var result = ReadZone(files, detail: detail);
            SceneValidation.ValidateStructure(result.Document);
            var states = result.Document.NativeStates
                .Where(static state => state.Kind == ShadowkeyModelNativeState.ZonePlacementsKind).ToArray();
            Assert.True(states.Length > 1);
            var next = 0;
            foreach (var state in states)
            {
                Assert.Equal(ShadowkeyModelNativeState.ZonePlacementsPayloadVersion, state.Version);
                Assert.InRange(state.PayloadJson.Length, 1, SceneNativeState.MaximumPayloadCharacters);
                var payload = JsonNode.Parse(state.PayloadJson)!;
                var records = payload["records"]!.AsArray();
                Assert.Equal(next, payload["first"]!.GetValue<int>());
                Assert.Equal(records.Count, payload["count"]!.GetValue<int>());
                Assert.InRange(records.Count, 1, ShadowkeyModelNativeState.PlacementsPerRow);
                foreach (var record in records)
                {
                    Assert.Equal(next, record!["index"]!.GetValue<int>());
                    Assert.Equal(256 + next, record["rawX"]!.GetValue<int>());
                    Assert.Equal("Loaded", record["scriptStatus"]!.GetValue<string>());
                    Assert.Equal("long.s", record["scriptPath"]!.GetValue<string>());
                    Assert.Equal(expression, record["init"]!["scaleExpression"]!.GetValue<string>());
                    Assert.Equal(256, record["effective"]!["rawScale"]!.GetValue<int>());
                    Assert.Equal(new[] { scaleNote, "no StringTable.eng was read, so the in-game name is not known" },
                        record["effective"]!["notes"]!.AsArray().Select(static note => note!.GetValue<string>()));
                    Assert.Equal(ModelSourceCoverageKind.Typed, result.Coverage.GetClassification($"ent:{next}").Kind);
                    next++;
                }
            }

            Assert.Equal(placementCount, next);
        }
    }

    /// <summary>
    ///     An id-1 row is the camera start InitLevel writes into the camera entity (0x10025C64), not an entity: it is not
    ///     composed, its census row is NativeOnly, its native row says cameraStart, and the Information diagnostic counts
    ///     it; an id below 1 creates nothing. Near miss: the same row with id 2 is composed.
    /// </summary>
    [Fact]
    public void CameraStartAndUncreatedRows_AreNotComposed()
    {
        var zone = new ShadowkeyTestBuilder.Zone
        {
            Records = [ShadowkeyTestBuilder.GoldenStatic()],
            Entities = [(1, 0), (2, 0), (0, 0)],
            Placements = [new(256, 256, 0, 0, 256, 1), new(256, 256, 0, 0, 256, 2), new(256, 256, 0, 0, 256, 0)]
        };

        var result = ReadZone(zone.Build());
        var document = result.Document;

        Assert.DoesNotContain(document.Nodes, static n => n.Name == "ent:0");
        Assert.Contains(document.Nodes, static n => n.Name == "ent:1");
        Assert.DoesNotContain(document.Nodes, static n => n.Name == "ent:2");
        Assert.Equal(ModelSourceCoverageKind.NativeOnly, result.Coverage.GetClassification("ent:0").Kind);
        Assert.Equal(ModelSourceCoverageKind.Typed, result.Coverage.GetClassification("ent:1").Kind);
        Assert.Equal(ModelSourceCoverageKind.NativeOnly, result.Coverage.GetClassification("ent:2").Kind);
        var rows = document.NativeStates.Where(static s => s.Kind == ShadowkeyModelNativeState.ZonePlacementsKind)
            .SelectMany(static s => JsonNode.Parse(s.PayloadJson)!["records"]!.AsArray()).ToList();
        Assert.True(rows[0]!["cameraStart"]!.GetValue<bool>());
        Assert.False(rows[0]!["composed"]!.GetValue<bool>());
        Assert.True(rows[0]!["resolved"]!.GetValue<bool>());
        Assert.False(rows[1]!["cameraStart"]!.GetValue<bool>());
        Assert.True(rows[1]!["composed"]!.GetValue<bool>());
        Assert.False(rows[2]!["composed"]!.GetValue<bool>());
        var start = Assert.Single(document.Diagnostics, static d => d.Code == ShadowkeyModelDiagnostics.CameraStartRows);
        Assert.Equal(SceneDiagnosticSeverity.Information, start.Severity);
        Assert.Contains(document.Diagnostics, static d => d.Code == ShadowkeyModelDiagnostics.UncreatedRows);
        Assert.DoesNotContain(document.Diagnostics, static d => d.Code == ShadowkeyModelDiagnostics.PlacementUnresolved);
    }

    /// <summary>
    ///     Every composed row's origin is drawn 64 below its z whatever its entity (0x10057190 has no kind, model or
    ///     models.txt term), and a pitched row takes the composite's rows (Angle0 0x4000: [1 0 0] [0 -1 0] [0 0 -1]).
    ///     Near misses: the stored z (BMT before 2026-10-27) and the -128 settle reading.
    /// </summary>
    [Fact]
    public void TheDrawnHeight_IsZMinus64_ForEveryRow_AndAPitchIsApplied()
    {
        var zone = new ShadowkeyTestBuilder.Zone
        {
            Records = [ShadowkeyTestBuilder.GoldenStatic(), ShadowkeyTestBuilder.GoldenAnimated()],
            Entities = [(100, 0), (200, 1)],
            Placements = [new(256, 256, 1000, 0, 256, 100), new(512, 256, 1000, 0, 512, 200, Angle0: 0x4000)]
        };

        var document = ReadZone(zone.Build()).Document;

        var flat = document.Nodes.Single(static n => n.Name == "ent:0").LocalTransform;
        var pitched = document.Nodes.Single(static n => n.Name == "ent:1").LocalTransform;
        Assert.Equal(936f, flat.M43);
        Assert.Equal(936f, pitched.M43);
        Assert.NotEqual(1000f, flat.M43);
        Assert.NotEqual(872f, flat.M43);
        Assert.Equal(new Matrix4x4(2, 0, 0, 0, 0, -2, 0, 0, 0, 0, -2, 0, 512, 256, 936, 1), pitched);
    }

    [Fact]
    public void UnresolvedPlacements_AreNativeStateOnly_WithTheDiagnostics()
    {
        var result = ReadZone(PlacedZone().Build());
        var document = result.Document;

        Assert.DoesNotContain(document.Nodes, static n => n.Name is "ent:3" or "ent:4");
        Assert.Equal(ModelSourceCoverageKind.NativeOnly, result.Coverage.GetClassification("ent:3").Kind);
        Assert.Equal(ModelSourceCoverageKind.NativeOnly, result.Coverage.GetClassification("ent:4").Kind);
        Assert.Equal(ModelSourceCoverageKind.Typed, result.Coverage.GetClassification("ent:2").Kind);
        var codes = document.Diagnostics.Select(static d => d.Code).ToHashSet();
        Assert.Contains(ShadowkeyModelDiagnostics.PlacementUnresolved, codes);
        Assert.Contains(ShadowkeyModelDiagnostics.PlacementComposite, codes);
        Assert.Contains(ShadowkeyModelDiagnostics.StaticPlacements, codes);
        Assert.Contains(ShadowkeyModelDiagnostics.PlacedSkinScripted, codes);
        Assert.DoesNotContain("bmt.shadowkey.zone.placed-skin-default", codes);
        // The retired codes are gone, and the composite is Information naming the one tilted row (Angle0 5).
        Assert.DoesNotContain("bmt.shadowkey.zone.chirality-assumed", codes);
        Assert.DoesNotContain("bmt.shadowkey.zone.pitch-roll-unapplied", codes);
        Assert.DoesNotContain(ShadowkeyModelDiagnostics.CameraStartRows, codes);
        var composite = Assert.Single(document.Diagnostics,
            static d => d.Code == ShadowkeyModelDiagnostics.PlacementComposite);
        Assert.Equal(SceneDiagnosticSeverity.Information, composite.Severity);
        Assert.DoesNotContain(codes, static code => code.Contains("magenta", StringComparison.Ordinal));
        var rows = document.NativeStates.Where(static s => s.Kind == ShadowkeyModelNativeState.ZonePlacementsKind)
            .SelectMany(static s => JsonNode.Parse(s.PayloadJson)!["records"]!.AsArray()).ToList();
        Assert.Equal(5, rows.Count);
        Assert.False(rows[4]!["resolved"]!.GetValue<bool>());
        Assert.Equal(5, rows[1]!["angles"]![0]!.GetValue<int>());
        // The entities.txt definition's kind and name (the builder writes every row as kind 1, "!thing"), not the .ent
        // instance name, which "name" carries (cut-2 review findings 2 and 9).
        Assert.Equal("!thing", rows[0]!["entityName"]!.GetValue<string>());
        Assert.Equal(1, rows[0]!["entityKind"]!.GetValue<int>());
        Assert.Equal("p0", rows[0]!["name"]!.GetValue<string>());
        // Control: id 999 is in no entities.txt row, so both are null (a present .ent row still names it "p4").
        Assert.Null(rows[4]!["entityName"]);
        Assert.Null(rows[4]!["entityKind"]);
        Assert.Equal("p4", rows[4]!["name"]!.GetValue<string>());
    }

    /// <summary>
    ///     A placed record's skin is the mesh reader's (reverse-engineered 2026-10-12): the golden animated slot shows its
    ///     skin 0 displayed (stored texels 1..3, then skin 1's first) with the key at texel 2 cut out and a MASK material,
    ///     while the golden static slot, whose displayed skin holds no key, is opaque. The sky shows its drawer's window
    ///     (reverse-engineered and verified 2026-10-12): on this counted sky the stored texels one word later, so the
    ///     0x0F0F stored at texel 1 is shown at texel 0, drawn as an opaque color, never keyed. Controls: the stored
    ///     reading would key the animated skin at texel 3 and would put the sky's stored texel 0 first.
    /// </summary>
    [Fact]
    public void PlacedSkinsAreKeyedOnTheirDisplayedTexels_AndTheSkyShowsItsDrawersWindowUnkeyed()
    {
        var skyTexels = ShadowkeyTestBuilder.Zone.SkyRamp(256 * 256);
        skyTexels[1] = 0x0F0F;
        var skyBytes = ShadowkeyTestBuilder.Zone.WindowSky(texels: skyTexels);
        var files = new ShadowkeyTestBuilder.Zone
        {
            Sky = skyBytes,
            Records = [ShadowkeyTestBuilder.GoldenStatic(), ShadowkeyTestBuilder.GoldenAnimated()],
            Entities = [(100, 0), (200, 1)],
            Placements = [new(256, 256, 0, 0, 256, 100), new(300, 400, 0, 0, 256, 200)]
        }.Build();

        var document = ReadZone(files).Document;

        SceneMaterial MaterialOf(string identity)
        {
            var root = document.Nodes.Single(n => n.Name == identity);
            var mesh = document.Meshes[document.Nodes[Assert.Single(root.Children)].MeshIndex!.Value];
            return document.Materials[mesh.Primitives[0].MaterialIndex!.Value];
        }

        var animated = MaterialOf("ent:1");
        Assert.Equal(SceneAlphaMode.Mask, animated.AlphaMode);
        var animatedPng = StandardPng(document.Images[animated.Texture!.Value.ImageIndex]);
        Assert.Equal(ExpandKeyedTexels([0x00F0, 0x000F, 0x0F0F, 0x0123]), animatedPng.Rgba());
        Assert.Equal(255, animatedPng.Rgba()[3 * 4 + 3]);
        var still = MaterialOf("ent:0");
        Assert.Equal(SceneAlphaMode.Opaque, still.AlphaMode);
        Assert.Empty(StandardPng(document.Images[still.Texture!.Value.ImageIndex]).Alpha);

        var skyImage = document.Images.Single(static i =>
            i.Source is { Container: ShadowkeyModelImages.SkinContainer, Location.ElementIdentity: { } element } &&
            element.StartsWith("inflated:testzone.zsk:", StringComparison.Ordinal));
        var skyMesh = ShadowkeyMesh.Parse(skyBytes, "testzone.zsk", ShadowkeyMesh.DetectTextureHeader(skyBytes, "testzone.zsk"));
        var window = skyMesh.Section("texture-header").Offset + 8;
        Assert.Equal(skyBytes.AsSpan(window, 2 * 256 * 256).ToArray(), skyImage.Source!.Original!.CopyContent());
        Assert.Equal((256, 256), (skyImage.Source.Descriptor.Width, skyImage.Source.Descriptor.Height));
        Assert.Equal(ShadowkeyModelImages.SkyCountedLayout, skyImage.Source.Descriptor.Layout);
        Assert.Equal(SceneAlphaMeaning.Opaque, skyImage.Source.Descriptor.AlphaMeaning);
        ushort[] shown = [.. skyTexels.Skip(1), (ushort)1];
        var skyPng = StandardPng(skyImage);
        Assert.Empty(skyPng.Alpha);
        Assert.Equal(ExpandTexels(shown), skyPng.Rgba());
        Assert.Equal(new byte[] { 255, 0, 255, 255 }, skyPng.Rgba().AsSpan(0, 4).ToArray());
        // Control: the stored reading.
        Assert.NotEqual(ExpandTexels(skyTexels), skyPng.Rgba());

        // The sky document's own header row states the window and that the sky rasterizer does not key.
        var skyDocument = ShadowkeyMeshDocumentBuilder.Build(skyMesh, skyBytes, ShadowkeyMeshDocumentShape.Sky,
            new ShadowkeyMeshDocumentSource("testzone sky", "testzone.zsk", null, null, null, 0, string.Empty),
            ModelNativeDetail.Metadata, CancellationToken.None);
        var skyHeader = JsonNode.Parse(skyDocument.NativeStates.Single(static s =>
            s.Kind == ShadowkeyModelNativeState.MeshHeaderKind).PayloadJson)!;
        Assert.Equal(ShadowkeyModelNativeState.SkyCountedTexelSampling, skyHeader["texelSampling"]!.GetValue<string>());
        Assert.Equal(ShadowkeyModelNativeState.SkyColorKey, skyHeader["colorKey"]!.GetValue<string>());
        Assert.Null(skyHeader["keyedTexels"]);
        Assert.Equal(SceneAlphaMode.Opaque, Assert.Single(skyDocument.Materials).AlphaMode);
    }

    [Fact]
    public void TheCoverage_AndTheNativeRows_FollowTheZonesFiles()
    {
        var files = new ShadowkeyTestBuilder.Zone { WithSta = true, Placements = [new(10, 10, 0, 0, 256, 100)] }.Build();

        var metadata = ReadZone(files);
        var full = ReadZone(files, detail: ModelNativeDetail.Full);

        Assert.Equal(new[]
            {
                "zmp:header", "zmp:cells", "zcp:heights", "zcp:bytes-33-34", "sur", "ztx:0", "ztx:1", "pal", "zlu",
                "zfg", "zsk", "ent:0", "zon", "pth", "stn", "sta", "models-list"
            },
            metadata.Coverage.Elements.Select(static e => e.Identity));
        Assert.Equal(0, metadata.Coverage.DroppedCount);
        Assert.Equal(ModelSourceCoverageKind.Typed, metadata.Coverage.GetClassification("sur").Kind);
        Assert.Equal(ModelSourceCoverageKind.NativeOnly, metadata.Coverage.GetClassification("zcp:bytes-33-34").Kind);
        Assert.Equal(ModelSourceCoverageKind.NativeOnly, metadata.Coverage.GetClassification("zfg").Kind);
        var kinds = metadata.Document.NativeStates.Select(static s => s.Kind).ToHashSet();
        foreach (var kind in new[]
                 {
                     ShadowkeyModelNativeState.ZoneHeaderKind, ShadowkeyModelNativeState.ZoneCellsKind,
                     ShadowkeyModelNativeState.ZonePrototypesKind, ShadowkeyModelNativeState.ZoneSurfacesKind,
                     ShadowkeyModelNativeState.ZoneTerrainKind, ShadowkeyModelNativeState.ZoneFogKind,
                     ShadowkeyModelNativeState.ZoneTriggersKind, ShadowkeyModelNativeState.ZonePathsKind,
                     ShadowkeyModelNativeState.ZoneLocksKind, ShadowkeyModelNativeState.ZoneStaKind,
                     ShadowkeyModelNativeState.ZonePlacementsKind, ShadowkeyModelNativeState.MeshHeaderKind
                 })
        {
            Assert.Contains(kind, kinds);
        }

        // Review S3: the rows the 6R51.APP reading changed are version 2, the rest version 1.
        Assert.All(metadata.Document.NativeStates.Where(static s => s.Kind is ShadowkeyModelNativeState.ZoneCellsKind
                or ShadowkeyModelNativeState.ZonePrototypesKind or ShadowkeyModelNativeState.ZoneSurfacesKind
                or ShadowkeyModelNativeState.ZoneTerrainKind),
            static s => Assert.Equal(ShadowkeyModelNativeState.ZoneReadPayloadVersion, s.Version));
        Assert.Equal(ShadowkeyModelNativeState.PayloadVersion, metadata.Document.NativeStates
            .Single(static s => s.Kind == ShadowkeyModelNativeState.ZoneFogKind).Version);
        Assert.False(metadata.Document.NativeStates.Single(static s => s.Kind == ShadowkeyModelNativeState.ZoneCellsKind)
            .HasRawContent);
        // The 4 x 4 default grid: 16 cells of 6 bytes.
        Assert.Equal(6 * 16, full.Document.NativeStates.Single(static s => s.Kind == ShadowkeyModelNativeState.ZoneCellsKind)
            .RawByteLength);
    }

    /// <summary>
    ///     A <c>.sur</c> row that scrolls (flag 0x80) adds the NativeOnly <c>sur:scroll</c> element after <c>sur</c>; the
    ///     terrain is drawn at frame 0. Control: the default zone's rows do not scroll and carry no such element.
    /// </summary>
    [Fact]
    public void AScrollingSurface_HasItsOwnNativeOnlyElement()
    {
        var scrolling = ReadZone(new ShadowkeyTestBuilder.Zone
        {
            Surfaces = [new ShadowkeyTestBuilder.Surface(7, 7, 0, 0, ShadowkeySurface.ScrollVFlag, 0),
                ShadowkeyTestBuilder.Surface.Plain(1)]
        }.Build());
        var plain = ReadZone(new ShadowkeyTestBuilder.Zone().Build());

        var identities = scrolling.Coverage.Elements.Select(static e => e.Identity).ToList();
        Assert.Equal(identities.IndexOf("sur") + 1, identities.IndexOf(ShadowkeyModelCoverage.SurfaceScrollIdentity));
        Assert.Equal(ModelSourceCoverageKind.NativeOnly,
            scrolling.Coverage.GetClassification(ShadowkeyModelCoverage.SurfaceScrollIdentity).Kind);
        Assert.DoesNotContain(plain.Coverage.Elements, static e => e.Identity == ShadowkeyModelCoverage.SurfaceScrollIdentity);
    }

    /// <summary>
    ///     The <c>.pth</c> paths and the <c>.stn</c> locks reach their rows as stored: the path's name and its raw 24.8 point
    ///     pairs in file order, the lock's condition and instance name. Control: the builder's default zone stores neither,
    ///     so both rows hold empty lists.
    /// </summary>
    [Fact]
    public void ThePathsAndLocks_ReachTheirNativeRows_AsStored()
    {
        var files = new ShadowkeyTestBuilder.Zone().Build();
        var pth = new byte[2 + ShadowkeyZoneFiles.PathHeaderLength + 2 * ShadowkeyZoneFiles.PathPointLength];
        BinaryPrimitives.WriteUInt16LittleEndian(pth, 1);
        "patrol"u8.CopyTo(pth.AsSpan(2));
        BinaryPrimitives.WriteUInt16LittleEndian(pth.AsSpan(2 + ShadowkeyZoneFiles.NameFieldLength), 2);
        var points = pth.AsSpan(2 + ShadowkeyZoneFiles.PathHeaderLength);
        BinaryPrimitives.WriteUInt32LittleEndian(points, 0x100);
        BinaryPrimitives.WriteUInt32LittleEndian(points[4..], 0x280);
        BinaryPrimitives.WriteUInt32LittleEndian(points[8..], 0x300);
        BinaryPrimitives.WriteUInt32LittleEndian(points[12..], 0x80);
        files["testzone.pth"] = pth;
        files["testzone.stn"] = [1, 0, 3, 0, .. "key"u8, 2, 0, .. "p0"u8];

        var stored = ReadZone(files).Document;
        var plain = ReadZone(new ShadowkeyTestBuilder.Zone().Build()).Document;

        Assert.Equal(
            """{"paths":[{"name":"patrol","points":[[256,640],[768,128]]}],"unit":"24.8 fixed-point tiles (mesh units)"}""",
            NativePayload(stored, ShadowkeyModelNativeState.ZonePathsKind));
        Assert.Equal("""{"locks":[{"condition":"key","entity":"p0"}]}""",
            NativePayload(stored, ShadowkeyModelNativeState.ZoneLocksKind));
        Assert.Equal("""{"paths":[],"unit":"24.8 fixed-point tiles (mesh units)"}""",
            NativePayload(plain, ShadowkeyModelNativeState.ZonePathsKind));
        Assert.Equal("""{"locks":[]}""", NativePayload(plain, ShadowkeyModelNativeState.ZoneLocksKind));
    }

    private static string NativePayload(ModelDocument document, string kind)
    {
        return document.NativeStates.Single(state => state.Kind == kind).PayloadJson;
    }

    [Fact]
    public void AMissingCompanion_OrAStreamThatDoesNotEndAtTheLastByte_IsInvalidData()
    {
        var missing = new ShadowkeyTestBuilder.Zone { Omit = [".zcp"] }.Build();
        var trailing = new ShadowkeyTestBuilder.Zone().Build();
        trailing["testzone.zlu"] = [.. trailing["testzone.zlu"], 0];

        Assert.Contains("testzone.zcp", Assert.Throws<InvalidDataException>(() => ReadZone(missing)).Message,
            StringComparison.Ordinal);
        Assert.Contains("Adler-32", Assert.Throws<InvalidDataException>(() => ReadZone(trailing)).Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public void MorePlacementsThanTheComposerAdmits_AreRefusedBeforeComposing()
    {
        var files = PlacedZone(ModelSceneComposerLimit() - 3 - 2 + 1).Build();

        var error = Assert.Throws<NotSupportedException>(() => ReadZone(files));

        Assert.Contains("placements", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AnotherGame_IsRefused()
    {
        Assert.Throws<ArgumentException>(() => ReadZone(new ShadowkeyTestBuilder.Zone().Build(), options: Game("redguard")));
    }

    /// <summary>
    ///     A prototype no drawn face reaches (cut-2 review finding 4, under the interior-cell rule of 2026-10-26, review S4):
    ///     used only by the grid corner cell (0, 0), which neither is interior nor borders an interior cell, so the terrain
    ///     draws none of its corner heights; the prototypes row keeps every record's corners, the cells row every cell's
    ///     prototype index, and the census gives those heights their own NativeOnly element. Control: the same prototype on
    ///     the border cell (1, 0), the -row neighbor of interior cell (1, 1), paints (1, 1)'s riser and downstand toward it
    ///     with its slots 29 and 25 and their corners read its heights (0x110 at slot 1, 0x310), and the element disappears.
    /// </summary>
    [Fact]
    public void APrototypeNoDrawnFaceReaches_KeepsItsCornersInNativeState_AndItsOwnCensusElement()
    {
        var raised = new ShadowkeyTestBuilder.Prototype([0x100, 0x110, 0x120, 0x130], [0x300, 0x310, 0x320, 0x330])
        {
            WallSlots = [0, 0, 0, 0, 1, 1, 1, 1]
        };
        ShadowkeyTestBuilder.Zone RaisedAt(int cell)
        {
            var cells = Enumerable.Repeat(((byte)0, (ushort)0), 12).ToArray();
            cells[cell] = (0, 1);
            return new ShadowkeyTestBuilder.Zone
            {
                Width = 4, Height = 3, Cells = cells, Prototypes = [ShadowkeyTestBuilder.Prototype.Flat, raised]
            };
        }

        var corner = ReadZone(RaisedAt(0).Build());
        var border = ReadZone(RaisedAt(1).Build());

        Assert.Equal(ModelSourceCoverageKind.NativeOnly,
            corner.Coverage.GetClassification(ShadowkeyModelCoverage.UnplacedHeightsIdentity).Kind);
        Assert.Equal(new[] { "zmp:header", "zmp:cells", "zcp:heights", ShadowkeyModelCoverage.UnplacedHeightsIdentity },
            corner.Coverage.Elements.Take(4).Select(static e => e.Identity));
        var cells = JsonNode.Parse(corner.Document.NativeStates
            .Single(static s => s.Kind == ShadowkeyModelNativeState.ZoneCellsKind).PayloadJson)!;
        Assert.Equal(new[] { 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 },
            cells["prototype"]!.AsArray().Select(static v => v!.GetValue<int>()));
        var prototypes = JsonNode.Parse(corner.Document.NativeStates
            .Single(static s => s.Kind == ShadowkeyModelNativeState.ZonePrototypesKind).PayloadJson)!;
        Assert.Equal(new[] { 0x100, 0x110, 0x120, 0x130 },
            prototypes["floorCorners"]![1]!.AsArray().Select(static v => v!.GetValue<int>()));
        Assert.Equal(new[] { 0x300, 0x310, 0x320, 0x330 },
            prototypes["ceilingCorners"]![1]!.AsArray().Select(static v => v!.GetValue<int>()));
        // Without the native arrays those heights would exist nowhere: no terrain vertex carries 0x110.
        Assert.DoesNotContain(TerrainHeights(corner.Document), static z => z == 0x110);

        Assert.DoesNotContain(border.Coverage.Elements,
            static e => e.Identity == ShadowkeyModelCoverage.UnplacedHeightsIdentity);
        Assert.Contains(TerrainHeights(border.Document), static z => z == 0x110);
        Assert.Contains(TerrainHeights(border.Document), static z => z == 0x310);
    }

    private static IEnumerable<float> TerrainHeights(ModelDocument document)
    {
        return document.Meshes.Where(static m => m.Name.Contains(" terrain", StringComparison.Ordinal))
            .SelectMany(static m => m.Primitives).SelectMany(static p => p.Vertices).Select(static v => v.Position.Z);
    }

    private static int ModelSceneComposerLimit()
    {
        return Slfx77.Multitool.Core.Models.Composition.ModelSceneComposer.MaximumPlacements;
    }
}
