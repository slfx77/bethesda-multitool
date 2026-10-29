using System.Buffers.Binary;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Scene;
using BethesdaMultitool.Core.Modeling.Scene.Redguard;
using BethesdaMultitool.Core.Modeling.Xngine;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Battlespire;
using BethesdaMultitool.Tests.Core.Modeling.Xngine;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Redguard;

/// <summary>
///     The Redguard map scene reader on a synthetic install (<see cref="RedguardSceneTestInstall" />): placements, the
///     measured RGM frame, instancing, the placeholder path, flats, terrain, layer sets, native rows and admission. Every
///     expected value is hand-derived from the literal fixture, never computed by the code under test.
/// </summary>
public sealed class RedguardSceneModelReaderTests
{
    /// <summary>
    ///     Every resolved row is one placement, the object without a mesh is none, and one document serves every
    ///     placement of a segment. Rejects per-placement copies (five meshes instead of four), a nonmesh object promoted
    ///     to a placement, and a lost source hash.
    /// </summary>
    [Fact]
    public void Read_PlacesEveryResolvedRow_AndSharesOneDocumentPerSegment()
    {
        var install = RedguardSceneTestInstall.Standard();
        var result = install.Read(cancellationToken: TestContext.Current.CancellationToken);
        var document = result.Document;
        Assert.Equal(RedguardSceneFormat.FormatId, document.SourceFormat);
        Assert.Equal("TEST", document.Name);
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(install.Files[RedguardSceneTestInstall.MapPath])),
            document.SourceProvenance!.Sha256);
        Assert.Equal(1.0 / 20480, document.Units!.MetersPerUnit);
        Assert.Equal(SceneValueProvenance.Assumed, document.Units.Provenance);
        string[] expected = ["static:0", "static:1", "object:0", "object:2", "flat:0"];
        Assert.Equal(expected, document.Nodes.Select(static node => node.Name).Where(static name =>
            name.StartsWith("static:", StringComparison.Ordinal) || name.StartsWith("object:", StringComparison.Ordinal) ||
            name.StartsWith("flat:", StringComparison.Ordinal) || name == "terrain"));
        var wallA = Placed(document, "static:0").MeshIndex;
        var wallB = Placed(document, "static:1").MeshIndex;
        Assert.NotNull(wallA);
        Assert.Equal(wallA, wallB);
        Assert.NotEqual(wallA, Placed(document, "object:0").MeshIndex);
        Assert.Equal(4, document.Meshes.Count);
        var coverage = result.Coverage;
        Assert.Equal(13, coverage.TotalCount);
        Assert.Equal(8, coverage.TypedCount);
        Assert.Equal(5, coverage.NativeOnlyCount);
        Assert.Equal(0, coverage.DroppedCount);
    }

    /// <summary>
    ///     Placement transforms in the document frame Q = diag(1, -1, -1), hand-derived from the fixture with RG.EXE's rules
    ///     (TestOutput/xngine-chirality-s2s3-20261006/scripts/expected_values.py): statics scale world units by 256 and
    ///     negate Y and Z; static 1's stored matrix maps (x, y, z) to (z, y, -x), so Q M Q sends document (1, 2, 3) to
    ///     (-3, 2, 1), which its transpose would send to (3, 2, -1) (as would the staged version-1 frame diag(1, -1, 1));
    ///     object 0's 512-unit yaw is RG.EXE's Ry(-y), so Q M Q sends (1, 2, 3) to (3, 2, -1) where an unnegated yaw (or the
    ///     version-1 frame) gives (-3, 2, 1); object positions are native already and drawn at 256 (pos &gt;&gt; 8) (dividing by
    ///     256 would put object 0 at (10, 2, -20)); the flat carries its world position only. Every placement is a rotation
    ///     (determinant +1), where the per-placement mirror would make it -1.
    /// </summary>
    [Fact]
    public void Placements_FollowTheMeasuredRgmFrame()
    {
        var document = RedguardSceneTestInstall.Standard().Read(cancellationToken: TestContext.Current.CancellationToken)
            .Document;
        var static0 = Placement(document, "static:0").LocalTransform;
        Assert.Equal(new Vector3(2560, -5120, -7680), static0.Translation);
        Near(new Vector3(1, 2, 3), Vector3.TransformNormal(new Vector3(1, 2, 3), static0), 0f);

        var static1 = Placement(document, "static:1").LocalTransform;
        Assert.Equal(new Vector3(10240, 0, -12800), static1.Translation);
        Near(new Vector3(-3, 2, 1), Vector3.TransformNormal(new Vector3(1, 2, 3), static1), 0f);
        Assert.Equal(1f, static1.GetDeterminant());

        var object0 = Placement(document, "object:0").LocalTransform;
        Assert.Equal(new Vector3(2560, 512, -5120), object0.Translation);
        Near(new Vector3(3, 2, -1), Vector3.TransformNormal(new Vector3(1, 2, 3), object0), 1e-5f);
        Assert.InRange(object0.GetDeterminant(), 0.9999f, 1.0001f);

        var object2 = Placement(document, "object:2").LocalTransform;
        Assert.Equal(new Vector3(256, 0, -256), object2.Translation);
        Near(new Vector3(1, 2, 3), Vector3.TransformNormal(new Vector3(1, 2, 3), object2), 1e-6f);

        var flat = Placement(document, "flat:0").LocalTransform;
        Assert.Equal(Matrix4x4.CreateTranslation(25600, 2560, -51200), flat);
    }

    /// <summary>
    ///     The composed scene is the game's proper image, read through the cut-1c reader (which normalizes a native point n
    ///     to Q n): static 1 places WALL (native corners (0,0,0), (256,0,0), (256,0,256), (0,0,256)) at world (40, 0, 50)
    ///     under world = (z, y, -x); RG.EXE puts the corners at (10240, 0, 12800), (10240, 0, 12544), (10496, 0, 12544) and
    ///     (10496, 0, 12800), so the document must hold Q of them, (10240, 0, -12800), (10240, 0, -12544), (10496, 0,
    ///     -12544) and (10496, 0, -12800). Rejects the scene's mirror image (z +12,800 and +12,544, the staged version-1
    ///     frame) and a reader that still writes (X, -Y, Z) under these Q M Q placements (x 9,984 instead of 10,496).
    /// </summary>
    [Fact]
    public void Static_PlacesTheReadMeshAtTheEnginesProperImage()
    {
        var document = RedguardSceneTestInstall.Standard().Read(cancellationToken: TestContext.Current.CancellationToken)
            .Document;
        var root = Placement(document, "static:1");
        var node = document.Nodes[Assert.Single(root.Children)];
        var world = node.LocalTransform * root.LocalTransform;
        var positions = document.Meshes[node.MeshIndex!.Value].Primitives
            .SelectMany(static primitive => primitive.Vertices)
            .Select(vertex => Vector3.Transform(vertex.Position, world)).ToList();
        foreach (var expected in new[]
                 {
                     new Vector3(10240, 0, -12800), new Vector3(10240, 0, -12544), new Vector3(10496, 0, -12544),
                     new Vector3(10496, 0, -12800)
                 })
        {
            Assert.Contains(positions, actual => Vector3.Distance(actual, expected) < 0.01f);
        }

        Assert.DoesNotContain(positions, static actual => actual.Z > 0);
        Assert.DoesNotContain(positions, static actual => Math.Abs(actual.X - 9984) < 0.01f);
    }

    /// <summary>
    ///     A flat is RG.EXE's centered quad: TEXTURE.352 record 1 is 2 wide and 4 tall with scale word 0 (256 native units
    ///     per texel), so (-256, 512) to (256, -512) about its position. Its billboard is the engine's camera-plane aim locked
    ///     about +Y (document frame, rigid, no roll, ReverseEngineered) with no legacy presentation, and its texture layout is
    ///     RG.EXE's (<see cref="Bs6SceneTestSupport.FlatQuadLayout" />): UV (0, 0) at the (-X, top) corner, u along +X and v
    ///     down, both triangles counter-clockwise seen from +Z. Rejects the base anchor ((-256, 1024) to (256, 0), the staged
    ///     reading), swapped width and height, a binding to record 0 (its original byte range differs), a horizontally
    ///     mirrored sprite and the opposite winding.
    /// </summary>
    [Fact]
    public void Flats_AreBillboardQuadsSizedAndTexturedFromTheirRecord()
    {
        var document = RedguardSceneTestInstall.Standard().Read(cancellationToken: TestContext.Current.CancellationToken)
            .Document;
        var quad = Placed(document, "flat:0");
        var billboard = Assert.IsType<SceneBillboard>(quad.Billboard);
        Assert.Equal(SceneBillboardAim.CameraPlane, billboard.Aim);
        Assert.Equal(Vector3.UnitY, billboard.LockedAxis);
        Assert.Equal(SceneBillboardAxisFrame.Document, billboard.LockedAxisFrame);
        Assert.Null(billboard.Roll);
        Assert.Equal(SceneValueProvenance.ReverseEngineered, billboard.FacingProvenance);
        Assert.Null(quad.Presentation);
        var primitive = Assert.Single(document.Meshes[quad.MeshIndex!.Value].Primitives);
        Assert.Equal(new[] { new Vector3(-256, 512, 0), new Vector3(256, 512, 0), new Vector3(256, -512, 0),
            new Vector3(-256, -512, 0) }, primitive.Vertices.Select(static vertex => vertex.Position));
        Bs6SceneTestSupport.FlatQuadLayout(primitive);
        var material = document.Materials[primitive.MaterialIndex!.Value];
        Assert.Equal("TEXTURE.352#1", material.Name);
        var image = document.Images[material.Texture!.Value.ImageIndex];
        var original = image.Source?.Original;
        Assert.NotNull(original);
        var (_, ranges) = XnGineTestTextureBuilder.TextureFile("Scene Set",
            new XnGineTestTextureBuilder.TextureRecord(4, 2, [[1, 2, 3, 4, 5, 6, 7, 8]]),
            new XnGineTestTextureBuilder.TextureRecord(2, 4, [[9, 10, 11, 12, 13, 14, 15, 16]]));
        var texture = RedguardSceneTestInstall.Texture();
        Assert.Equal(texture.AsSpan(ranges[1].Start, ranges[1].End - ranges[1].Start).ToArray(),
            original.Content.ToArray());
        Assert.NotEqual(texture.AsSpan(ranges[0].Start, ranges[0].End - ranges[0].Start).ToArray(),
            original.Content.ToArray());
        Assert.Contains(document.Diagnostics,
            static diagnostic => diagnostic.Code == RedguardSceneDiagnostics.FlatPresentation);
        Assert.DoesNotContain(document.Diagnostics,
            static diagnostic => diagnostic.Code == RedguardSceneDiagnostics.FlatScaleWrapped);
    }

    /// <summary>
    ///     RG.EXE sizes a flat by the TEXTURE record header's i16 at +0x18 (ScaleX) on both axes and never reads +0x1A:
    ///     TEXTURE.352 record 1 (2 x 4) with ScaleX -128 and ScaleY 0 is 128 native units per texel, a centered quad
    ///     (-128, 256) to (128, -256). Rejects one world unit per texel ((-256, 512) to (256, -512)), a base anchor (y 0
    ///     to 512) and a +0x1A height (y +-512).
    /// </summary>
    [Fact]
    public void Flats_ScaleWordAtPlus18SizesBothAxes_AndCentersTheQuad()
    {
        var install = RedguardSceneTestInstall.Standard();
        var (texture, ranges) = XnGineTestTextureBuilder.TextureFile("Scene Set",
            new XnGineTestTextureBuilder.TextureRecord(4, 2, [[1, 2, 3, 4, 5, 6, 7, 8]]),
            new XnGineTestTextureBuilder.TextureRecord(2, 4, [[9, 10, 11, 12, 13, 14, 15, 16]]));
        BinaryPrimitives.WriteInt16LittleEndian(texture.AsSpan(ranges[1].Start + 24), -128);
        install.Files[RedguardSceneTestInstall.TexturePath] = texture;
        var document = install.Read(cancellationToken: TestContext.Current.CancellationToken).Document;
        var primitive = Assert.Single(document.Meshes[Placed(document, "flat:0").MeshIndex!.Value].Primitives);
        Assert.Equal(new[] { new Vector3(-128, 256, 0), new Vector3(128, 256, 0), new Vector3(128, -256, 0),
            new Vector3(-128, -256, 0) }, primitive.Vertices.Select(static vertex => vertex.Position));
    }

    /// <summary>
    ///     RG.EXE halves each extent with a logical shift after scaling: a 3 x 4 record at scale word -93 (163 native units
    ///     per texel) is 244 either side (489 halved, not 244.5) and 326 up and down. The factor is the engine's 16-bit
    ///     (256 + scale) &amp; 0xFFFF for every word: 256 at 0, 0 at -256 (drawn as nothing) and 65,492 at -300 (a wrapped
    ///     giant: 65,492 either side of a 2-texel record).
    /// </summary>
    [Fact]
    public void QuadVertices_HalveLikeTheEngine_WithTheSixteenBitFactor()
    {
        Assert.Equal(163, RedguardSceneFlats.NativeUnitsPerTexel(-93));
        Assert.Equal(256, RedguardSceneFlats.NativeUnitsPerTexel(0));
        Assert.Equal(0, RedguardSceneFlats.NativeUnitsPerTexel(-256));
        Assert.Equal(65492, RedguardSceneFlats.NativeUnitsPerTexel(-300));
        Assert.True(RedguardSceneFlats.FactorWraps(-256));
        Assert.False(RedguardSceneFlats.FactorWraps(-255));
        var vertices = RedguardSceneFlats.QuadVertices(3, 4, 163);
        Assert.Equal(new Vector3(-244, 326, 0), vertices[0].Position);
        Assert.Equal(new Vector3(244, -326, 0), vertices[2].Position);
        var giant = RedguardSceneFlats.QuadVertices(2, 4, 65492);
        Assert.Equal(new Vector3(-65492, 130984, 0), giant[0].Position);
    }

    /// <summary>
    ///     A record whose 16-bit factor is 0 (scale word -256) draws nothing in RG.EXE, so the flat stays a native row with
    ///     the reason and places no quad; a wrapped factor (scale word -300) is drawn at that size. Both are reported, and
    ///     the rest of the map is still placed.
    /// </summary>
    [Fact]
    public void Flats_NonPositiveScaleFollowTheEnginesSixteenBitFactor()
    {
        foreach (var (scale, placed) in new[] { ((short)-256, false), ((short)-300, true) })
        {
            var install = RedguardSceneTestInstall.Standard();
            var (texture, ranges) = XnGineTestTextureBuilder.TextureFile("Scene Set",
                new XnGineTestTextureBuilder.TextureRecord(4, 2, [[1, 2, 3, 4, 5, 6, 7, 8]]),
                new XnGineTestTextureBuilder.TextureRecord(2, 4, [[9, 10, 11, 12, 13, 14, 15, 16]]));
            BinaryPrimitives.WriteInt16LittleEndian(texture.AsSpan(ranges[1].Start + 24), scale);
            install.Files[RedguardSceneTestInstall.TexturePath] = texture;
            var document = install.Read(cancellationToken: TestContext.Current.CancellationToken).Document;
            Assert.Equal(placed, document.Nodes.Any(static node => node.Name == "flat:0"));
            Assert.Contains(document.Nodes, static node => node.Name == "static:0");
            Assert.Contains(document.Diagnostics,
                static diagnostic => diagnostic.Code == RedguardSceneDiagnostics.FlatScaleWrapped);
            if (placed)
            {
                var primitive = Assert.Single(document.Meshes[Placed(document, "flat:0").MeshIndex!.Value].Primitives);
                Assert.Equal(new Vector3(-65492, 130984, 0), primitive.Vertices[0].Position);
            }
            else
            {
                Assert.Contains(document.Diagnostics,
                    static diagnostic => diagnostic.Code == RedguardSceneDiagnostics.FlatUnresolved);
            }
        }
    }

    /// <summary>
    ///     An empty segment resolves through its loose .3DC, read under the placeholder's ROB facts: the container row
    ///     names TEST.ROB's ACTOR segment (size 0, type 512) and the stack's pose clip is placed; a nonempty segment never
    ///     falls back to a loose namesake.
    /// </summary>
    [Fact]
    public void Placeholder_IsTheLooseStackUnderItsSegmentFacts_AndInlineNeverFallsBack()
    {
        var install = RedguardSceneTestInstall.Standard();
        install.Files["3dart/DOOR.3DC"] = [1, 2, 3, 4];
        var document = install.Read(cancellationToken: TestContext.Current.CancellationToken).Document;
        var meshes = Rows(document, RedguardSceneNativeState.MeshesKind).SelectMany(static part =>
            part.GetProperty("rows").EnumerateArray()).ToDictionary(static row => row.GetProperty("name").GetString()!,
            StringComparer.Ordinal);
        var actor = meshes["ACTOR"];
        Assert.Equal("Placeholder", actor.GetProperty("origin").GetString());
        Assert.Equal(RedguardSceneTestInstall.ActorPath, actor.GetProperty("loose").GetProperty("path").GetString());
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(install.Files[RedguardSceneTestInstall.ActorPath])),
            actor.GetProperty("loose").GetProperty("sha256").GetString());
        Assert.Equal(0, actor.GetProperty("segment").GetProperty("payloadLength").GetInt32());
        Assert.Equal(512u, actor.GetProperty("segment").GetProperty("typeWord").GetUInt32());
        Assert.Equal("Inline", meshes["DOOR"].GetProperty("origin").GetString());
        Assert.Equal(JsonValueKind.Null, meshes["DOOR"].GetProperty("loose").ValueKind);
        var container = Assert.Single(Rows(document, XnGineModelNativeState.ContainerKind),
            static row => row.GetProperty("entryName").GetString() == "ACTOR");
        Assert.Equal("RedguardRob", container.GetProperty("kind").GetString());
        Assert.Equal("TEST.ROB", container.GetProperty("container").GetString());
        Assert.Equal(0, container.GetProperty("storedSize").GetInt32());
        Assert.Equal(2, container.GetProperty("entryIndex").GetInt32());
        Assert.Equal(4, container.GetProperty("entryCount").GetInt32());
        Assert.Single(document.Animations);
        Assert.Contains(document.Diagnostics,
            static diagnostic => diagnostic.Code == RedguardSceneDiagnostics.PlaceholderKeyframe);
    }

    /// <summary>
    ///     Meshes, the placeholder's solid color and the flat all take WORLD.INI's palette for the map (through the ROB's
    ///     facts); without the registry entry the ROB's stem palette applies. Rejects the loose-mesh default palette and a
    ///     palette chosen by file order.
    /// </summary>
    [Fact]
    public void Palette_IsTheMapsWorldPalette_ThenItsStemPalette()
    {
        var install = RedguardSceneTestInstall.Standard();
        var world = install.Files[RedguardSceneTestInstall.PalettePath];
        var stem = XnGineTestTextureBuilder.ColFile(XnGineTestTextureBuilder.Rgb768(static i => (7, (byte)i, 9)));
        install.Files["3dart/TEST.COL"] = stem;
        install.Files["3dart/art_pal.col"] = XnGineTestTextureBuilder.ColFile(new byte[768]);
        var document = install.Read(cancellationToken: TestContext.Current.CancellationToken).Document;
        Assert.NotEmpty(document.Palettes);
        Assert.All(document.Palettes, palette => Assert.Equal(world, palette.OriginalContent.ToArray()));
        var door = document.Materials.Single(static material => material.Name == "TEXTURE.001#5");
        Assert.Equal(new Vector4(XnGineTextureTestSupport.Linear(133), XnGineTextureTestSupport.Linear(122),
            XnGineTextureTestSupport.Linear(7), 1f), door.BaseColor);

        install.Files[RedguardSceneTestInstall.RegistryPath] = Encoding.ASCII.GetBytes("[world]\nworld_map[1]=maps\\TEST.RGM\n");
        var byStem = install.Read(cancellationToken: TestContext.Current.CancellationToken).Document;
        Assert.NotEmpty(byStem.Palettes);
        Assert.All(byStem.Palettes, palette => Assert.Equal(stem, palette.OriginalContent.ToArray()));
    }

    /// <summary>
    ///     The registered WLD is one placement at identity and the only member of the default-off scene.terrain set (the
    ///     other include sets default-off and empty, the sixth, scene.ceilings, default-on and empty since 2026-10-09); its
    ///     first cell is (0, 0)-(65,536, 0) native along x at z = -2^24 (the scape window's z = 65,536 world units under
    ///     Q = diag(1, -1, -1)) and height 256 x HeightTable[1], and its first triangle winds up (+Y) in RG.EXE's corner
    ///     order (vertex 0, 2, 1), which the builder writes. Each cell's UVs are RG.EXE's texels 1 to 63 of 64 (1/64 or 63/64 at
    ///     every corner); the 0..1 mapping fails. Rejects an unscaled world-unit terrain, an unreflected height, the staged
    ///     version-1 z = +2^24 (the mirror image) and an inverted winding.
    /// </summary>
    [Fact]
    public void Terrain_IsTheDefaultOffTerrainLayerAtIdentity()
    {
        var document = RedguardSceneTestInstall.Standard(terrain: true)
            .Read(cancellationToken: TestContext.Current.CancellationToken).Document;
        var helper = Placement(document, "terrain");
        Assert.Equal(Matrix4x4.Identity, helper.LocalTransform);
        var helperIndex = document.Nodes.ToList().IndexOf(helper);
        var ground = Assert.Single(helper.Children);
        Assert.Equal(SceneLayerKinds.All.Select(SceneLayerKinds.LayerId), document.LayerSets.Select(static set => set.Id));
        Assert.All(document.LayerSets, static set => Assert.Equal(set.Id == "scene.ceilings", set.DefaultOn));
        var terrainSet = Assert.Single(document.LayerSets, static set => set.Id == "scene.terrain");
        Assert.Equal(new[] { ground, helperIndex }.Order(), terrainSet.Members.Order());
        Assert.All(document.LayerSets.Where(static set => set.Id != "scene.terrain"), static set => Assert.Empty(set.Members));
        var primitive = document.Meshes[document.Nodes[ground].MeshIndex!.Value].Primitives[0];
        var height = 256f * RedguardWldFile.HeightTable[1];
        var a = primitive.Vertices[0].Position;
        var b = primitive.Vertices[1].Position;
        var c = primitive.Vertices[2].Position;
        Assert.Equal(new Vector3(0, height, -16777216), a);
        Assert.Equal(new Vector3(65536, height, -16777216), b);
        Assert.Equal(new Vector3(65536, height, -16777216 + 65536), c);
        Assert.Equal(new[] { 0, 2, 1, 0, 3, 2 }, primitive.Indices.Take(6));
        var i0 = primitive.Vertices[primitive.Indices[0]].Position;
        var i1 = primitive.Vertices[primitive.Indices[1]].Position;
        var i2 = primitive.Vertices[primitive.Indices[2]].Position;
        Assert.True(Vector3.Cross(i1 - i0, i2 - i0).Y > 0);
        Assert.All(primitive.Vertices, static vertex =>
        {
            Assert.Contains(vertex.TexCoord.X, new[] { 1f / 64, 63f / 64 });
            Assert.Contains(vertex.TexCoord.Y, new[] { 1f / 64, 63f / 64 });
        });
        var terrainRow = Assert.Single(Rows(document, RedguardSceneTerrain.TerrainKind));
        Assert.Equal(255 * 255, terrainRow.GetProperty("quads").GetInt32());
    }

    /// <summary>
    ///     Scatter flats are never placed, so a WLD that names any is reported: the fixture fills scatter quarter (layer 1)
    ///     of tile t with 2 + 16 t, whose bits 2-7 are 0, 4, 8 and 12, so tiles 1 to 3 name a flat in all 3 x 128 x 128 =
    ///     49,152 of their cells and tile 0 in none. With layer 1 zeroed (as on every retail WLD) the count is 0 and the
    ///     diagnostic is absent. Rejects counting the raw byte (bits 0-1 would add tile 0's 16,384 cells) and a silent drop.
    /// </summary>
    [Fact]
    public void TerrainScatter_IsReportedWithItsCellCount_OnlyWhenTheLayerNamesAFlat()
    {
        var scattered = RedguardSceneTestInstall.Standard(terrain: true)
            .Read(cancellationToken: TestContext.Current.CancellationToken).Document;
        Assert.Equal(49152, Assert.Single(Rows(scattered, RedguardSceneTerrain.TerrainKind))
            .GetProperty("scatterCells").GetInt32());
        Assert.Contains(scattered.Diagnostics,
            static diagnostic => diagnostic.Code == RedguardSceneDiagnostics.TerrainScatterUnplaced);

        var install = RedguardSceneTestInstall.Standard(terrain: true);
        var wld = install.Files[RedguardSceneTestInstall.TerrainPath];
        for (var tile = 0; tile < 4; tile++)
        {
            wld.AsSpan(1184 + tile * 65558 + 22 + 16384, 16384).Clear();
        }

        var bare = install.Read(cancellationToken: TestContext.Current.CancellationToken).Document;
        Assert.Equal(0, Assert.Single(Rows(bare, RedguardSceneTerrain.TerrainKind)).GetProperty("scatterCells").GetInt32());
        Assert.DoesNotContain(bare.Diagnostics,
            static diagnostic => diagnostic.Code == RedguardSceneDiagnostics.TerrainScatterUnplaced);
        Assert.Contains(bare.Diagnostics, static diagnostic => diagnostic.Code == RedguardSceneDiagnostics.TerrainAssumed);
    }

    /// <summary>
    ///     The scene declares exactly the six conventional sets (the five include kinds and, since 2026-10-09, the default-on
    ///     ceilings, all empty here); the include guard refuses a composition that carries any other layer set (a placed
    ///     document's LOD group would be hidden by an explicit --include selection) and admits one without.
    /// </summary>
    [Fact]
    public void LayerSets_AreOnlyTheSixConventionalKinds_AndTheGuardRefusesAnyOther()
    {
        var document = RedguardSceneTestInstall.Standard().Read(cancellationToken: TestContext.Current.CancellationToken)
            .Document;
        Assert.Equal(6, document.LayerSets.Count);
        Assert.All(document.LayerSets, static set => Assert.Equal(SceneLayerKinds.SourceKind, set.SourceKind));
        Assert.All(document.LayerSets, static set => Assert.Empty(set.Members));
        var plain = new ModelDocument("test", "doc", [new SceneDefinition("scene", [0])],
            [new SceneNode("node", Matrix4x4.Identity)], []);
        RedguardSceneLayers.RequireNoSourceLayerSets(plain);
        var layered = new ModelDocument("test", "doc", [new SceneDefinition("scene", [0])],
            [new SceneNode("node", Matrix4x4.Identity)], [],
            layerSets: [new SceneLayerSet("lod0", "LOD 0", [0], true, "test.lod")]);
        var refusal = Assert.Throws<NotSupportedException>(() => RedguardSceneLayers.RequireNoSourceLayerSets(layered));
        Assert.Contains("lod0", refusal.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Inspection decodes no pixel; conversion decodes each distinct (document, record) once: WALL's record 0 once
    ///     although WALL is placed twice, the flat's record 1, and nothing for the solid DOOR key or the .3DC's solid key
    ///     (1, 3) (since RG-3DC a textured .3DC key would decode like any other). Rejects per-placement decoding (three).
    /// </summary>
    [Fact]
    public void Inspection_DecodesNoPixel_ConversionDecodesEachDistinctRecordOnce()
    {
        var install = RedguardSceneTestInstall.Standard();
        var inspection = new XnGineTextureTestSupport.SpyCodec();
        var inspected = install.Read(ModelReadPurpose.Inspection, inspection, cancellationToken: TestContext.Current.CancellationToken)
            .Document;
        Assert.Equal(0, inspection.Calls);
        Assert.Equal(2, inspected.Images.Count);
        var conversion = new XnGineTextureTestSupport.SpyCodec();
        install.Read(ModelReadPurpose.Conversion, conversion, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(2, conversion.TextureDecodes);
        Assert.Equal(2, conversion.Encodes);
        Assert.Equal(0, conversion.BsiDecodes);
    }

    /// <summary>
    ///     The scene-wide budget charges a record from its headers before the decode: two records of 8 pixels charge
    ///     2 x (8 x 16 + 128 + 4,096) = 8,704 bytes, so 8,703 refuses the second before the codec runs and 8,704 admits it.
    /// </summary>
    [Fact]
    public void TextureBudget_RefusesTheRecordPastIt_BeforeDecoding()
    {
        var texture = RedguardSceneTestInstall.Texture();
        Assert.Equal(4352L, RedguardSceneTextureCodec.Charge(4, 2, 1));
        var spy = new XnGineTextureTestSupport.SpyCodec();
        var tight = new RedguardSceneTextureCodec(spy, 8703, TestContext.Current.CancellationToken);
        Assert.Equal(8, tight.DecodeTextureRecordFrame0(texture, "TEXTURE.352", 0,
            BethesdaMultitool.Core.Games.BethesdaGame.Redguard).Length);
        Assert.Throws<NotSupportedException>(() => tight.DecodeTextureRecordFrame0(texture, "TEXTURE.352", 1,
            BethesdaMultitool.Core.Games.BethesdaGame.Redguard));
        Assert.Equal(1, spy.TextureDecodes);
        var exact = new RedguardSceneTextureCodec(spy, 8704, TestContext.Current.CancellationToken);
        exact.DecodeTextureRecordFrame0(texture, "TEXTURE.352", 0, BethesdaMultitool.Core.Games.BethesdaGame.Redguard);
        exact.DecodeTextureRecordFrame0(texture, "TEXTURE.352", 1, BethesdaMultitool.Core.Games.BethesdaGame.Redguard);
        Assert.Equal(3, spy.TextureDecodes);
        Assert.Equal(8704L, exact.ChargedBytes);
        Assert.Throws<NotSupportedException>(() => exact.DecodeBsiImageFrame0([], "X.BSI", 0));
        Assert.Throws<NotSupportedException>(() => new RedguardSceneTextureCodec(spy, 1, TestContext.Current.CancellationToken)
            .EncodeIndexedPng(1, 1, [0], new byte[768], []));
    }

    /// <summary>
    ///     Without the ROB nothing of it is placed and the reason is kept; with no palette for the flat either, the map
    ///     places nothing and is declined; with the default palette present the flat alone places.
    /// </summary>
    [Fact]
    public void MissingRob_KeepsRowsNative_AndDeclinesAMapThatPlacesNothing()
    {
        var install = RedguardSceneTestInstall.Standard();
        install.Files.Remove(RedguardSceneTestInstall.RobPath);
        Assert.Throws<NotSupportedException>(() =>
            install.Read(cancellationToken: TestContext.Current.CancellationToken));
        install.Files["3dart/art_pal.col"] = XnGineTestTextureBuilder.ColFile(new byte[768]);
        var document = install.Read(cancellationToken: TestContext.Current.CancellationToken).Document;
        Assert.Single(document.Nodes, static node => node.Name == "flat:0");
        Assert.DoesNotContain(document.Nodes, static node => node.Name.StartsWith("static:", StringComparison.Ordinal));
        Assert.Contains(document.Diagnostics,
            static diagnostic => diagnostic.Code == RedguardSceneDiagnostics.ArchiveUnavailable);
        var statics = Rows(document, RedguardSceneNativeState.StaticsKind).Single().GetProperty("rows");
        Assert.All(statics.EnumerateArray(), static row =>
            Assert.Contains("TEST.ROB is unavailable", row.GetProperty("reason").GetString(), StringComparison.Ordinal));
    }

    /// <summary>
    ///     A static whose name no ROB segment can carry (more than eight characters) and an object naming an absent segment
    ///     stay native rows with their reasons, without failing the ROB read for every other mesh.
    /// </summary>
    [Fact]
    public void UnsafeAndAbsentNames_StayNative_WithoutFailingTheOtherMeshes()
    {
        var install = RedguardSceneTestInstall.Standard();
        install.Files[RedguardSceneTestInstall.MapPath] = RedguardSceneTestData.Rgm(
            ("MPSO", RedguardSceneTestData.Statics(
                new RedguardSceneTestData.StaticRow("WALL", (1, 2, 3), RedguardSceneTestData.IdentityMatrix),
                new RedguardSceneTestData.StaticRow("LONGNAME1", (4, 5, 6), RedguardSceneTestData.IdentityMatrix))),
            ("MPOB", RedguardSceneTestData.Objects(
                new RedguardSceneTestData.ObjectRow(1, "GONE", "NOSUCH.3D", true, (0, 0, 0), (0, 0, 0)))));
        var document = install.Read(cancellationToken: TestContext.Current.CancellationToken).Document;
        Assert.Single(document.Nodes, static node => node.Name == "static:0");
        Assert.DoesNotContain(document.Nodes, static node => node.Name is "static:1" or "object:0");
        var statics = Rows(document, RedguardSceneNativeState.StaticsKind).Single().GetProperty("rows");
        Assert.Contains("not an archive-local ROB segment name", statics[1].GetProperty("reason").GetString(),
            StringComparison.Ordinal);
        var objects = Rows(document, RedguardSceneNativeState.ObjectsKind).Single().GetProperty("rows");
        Assert.Contains("holds no segment named NOSUCH", objects[0].GetProperty("reason").GetString(),
            StringComparison.Ordinal);
        Assert.Contains(document.Diagnostics, static diagnostic => diagnostic.Code == RedguardSceneDiagnostics.MeshUnresolved);
    }

    /// <summary>The game option may be absent, auto or Redguard; naming another game is refused.</summary>
    [Fact]
    public void GameOption_NamingAnotherGame_IsRefused()
    {
        var install = RedguardSceneTestInstall.Standard();
        Assert.Throws<ArgumentException>(() => install.Read(
            options: new Dictionary<string, string> { [BethesdaModelRegistration.GameOption] = "battlespire" },
            cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal(RedguardSceneFormat.FormatId, install.Read(
            options: new Dictionary<string, string> { [BethesdaModelRegistration.GameOption] = "auto" },
            cancellationToken: TestContext.Current.CancellationToken).Document.SourceFormat);
        Assert.Equal(RedguardSceneFormat.FormatId, install.Read(
            options: new Dictionary<string, string> { [BethesdaModelRegistration.GameOption] = "Redguard" },
            cancellationToken: TestContext.Current.CancellationToken).Document.SourceFormat);
    }

    /// <summary>
    ///     4,096 statics are admitted alone but refused with a registered terrain (4,097 placements), and the refusal comes
    ///     before the ROB is even requested: only WORLD.INI was asked for.
    /// </summary>
    [Fact]
    public void PlacementCeiling_CountsTheTerrain_BeforeTheRobIsRequested()
    {
        var rows = Enumerable.Range(0, 4096).Select(static _ =>
            new RedguardSceneTestData.StaticRow("WALL", (0, 0, 0), RedguardSceneTestData.IdentityMatrix)).ToArray();
        var install = RedguardSceneTestInstall.Standard(terrain: true);
        install.Files[RedguardSceneTestInstall.MapPath] =
            RedguardSceneTestData.Rgm(("MPSO", RedguardSceneTestData.Statics(rows)));
        var asked = new List<string>();
        ModelCompanionResolver resolver = (owner, name, token) =>
        {
            asked.Add(name);
            return ValueTask.FromResult(Resolve(install, name));
        };
        Assert.Throws<NotSupportedException>(() => install.Read(resolver: resolver,
            cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal(new[] { RedguardWorldIni.FileName }, asked);
        install.Files[RedguardSceneTestInstall.RegistryPath] = Encoding.ASCII.GetBytes(RedguardSceneTestInstall.Registry);
        var document = install.Read(cancellationToken: TestContext.Current.CancellationToken).Document;
        Assert.Equal(4096, document.Nodes.Count(static node => node.Name.StartsWith("static:", StringComparison.Ordinal)));
    }

    /// <summary>Cancellation raised while a companion is resolved escapes the read before any later companion.</summary>
    [Fact]
    public void Cancellation_DuringResolution_StopsTheRead()
    {
        var install = RedguardSceneTestInstall.Standard();
        using var cancellation = new CancellationTokenSource();
        var asked = new List<string>();
        ModelCompanionResolver resolver = (owner, name, token) =>
        {
            asked.Add(name);
            if (name == "TEST.ROB")
            {
                cancellation.Cancel();
            }

            return ValueTask.FromResult(Resolve(install, name));
        };
        Assert.Throws<OperationCanceledException>(() => install.Read(resolver: resolver,
            cancellationToken: cancellation.Token));
        Assert.Equal(new[] { RedguardWorldIni.FileName, "TEST.ROB" }, asked);
    }

    /// <summary>
    ///     Lights, markers and the nonmesh object stay native rows with their literal fields; RAGR is reported undecoded.
    ///     Rejects a marker reader that takes 13-byte records (it would read the second marker's position from the flags).
    /// </summary>
    [Fact]
    public void NativeRows_KeepLightsMarkersAndNonmeshObjects()
    {
        var document = RedguardSceneTestInstall.Standard().Read(cancellationToken: TestContext.Current.CancellationToken)
            .Document;
        var light = Assert.Single(Rows(document, RedguardSceneNativeState.LightsKind).Single().GetProperty("lights")
            .EnumerateArray());
        Assert.Equal(1, light.GetProperty("world").GetInt32());
        Assert.Equal(new[] { 5, -6, 7 }, Integers(light.GetProperty("position")));
        Assert.Equal(300, light.GetProperty("radius").GetInt32());
        Assert.Equal(new[] { 255, 128, 64 }, Integers(light.GetProperty("rgb")));
        var markers = Rows(document, RedguardSceneNativeState.MarkersKind).Single().GetProperty("markers");
        Assert.Equal(new[] { 4, 5, 6 }, Integers(markers[1].GetProperty("position")));
        Assert.False(markers[1].GetProperty("used").GetBoolean());
        Assert.True(markers[0].GetProperty("used").GetBoolean());
        var objects = Rows(document, RedguardSceneNativeState.ObjectsKind).Single().GetProperty("rows");
        Assert.Equal(JsonValueKind.Null, objects[1].GetProperty("identity").ValueKind);
        Assert.Equal(2, objects[1].GetProperty("type").GetInt32());
        Assert.Equal("object:2", objects[2].GetProperty("identity").GetString());
        foreach (var code in new[]
                 {
                     RedguardSceneDiagnostics.LightsNative, RedguardSceneDiagnostics.MarkersNative,
                     RedguardSceneDiagnostics.ObjectsNative, RedguardSceneDiagnostics.AnimationUndecoded
                 })
        {
            Assert.Contains(document.Diagnostics, diagnostic => diagnostic.Code == code);
        }
    }

    /// <summary>A placement's helper root, named after its identity.</summary>
    private static SceneNode Placement(ModelDocument document, string identity)
    {
        return Assert.Single(document.Nodes, node => node.Name == identity);
    }

    /// <summary>The placed document's node under a placement's helper root.</summary>
    private static SceneNode Placed(ModelDocument document, string identity)
    {
        return document.Nodes[Assert.Single(Placement(document, identity).Children)];
    }

    /// <summary>Every native row of a kind, parsed.</summary>
    private static List<JsonElement> Rows(ModelDocument document, string kind)
    {
        return document.NativeStates.Where(row => row.Kind == kind)
            .Select(static row => JsonDocument.Parse(row.PayloadJson).RootElement.Clone()).ToList();
    }

    private static int[] Integers(JsonElement array)
    {
        return array.EnumerateArray().Select(static value => value.GetInt32()).ToArray();
    }

    private static void Near(Vector3 expected, Vector3 actual, float tolerance)
    {
        Assert.InRange(Math.Abs(expected.X - actual.X), 0f, tolerance);
        Assert.InRange(Math.Abs(expected.Y - actual.Y), 0f, tolerance);
        Assert.InRange(Math.Abs(expected.Z - actual.Z), 0f, tolerance);
    }

    /// <summary>Resolves a basename among the install's files, as Shared's default resolver would without siblings.</summary>
    private static IReadOnlyList<ModelSourceItem> Resolve(RedguardSceneTestInstall install, string name)
    {
        var source = new InMemoryAssetSource("redguard-scene-resolver");
        var items = new List<ModelSourceItem>();
        foreach (var (path, bytes) in install.Files)
        {
            if (string.Equals(path[(path.LastIndexOf('/') + 1)..], name, StringComparison.Ordinal))
            {
                items.Add(new ModelSourceItem(source, source.Add(path, bytes)));
            }
        }

        return items;
    }
}
