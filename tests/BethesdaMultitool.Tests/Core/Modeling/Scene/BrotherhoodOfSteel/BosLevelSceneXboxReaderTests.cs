using System.Numerics;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel.BosLevelSceneTestSupport;
using Fixture = BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel.BosLevelSceneXboxFixture;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     The S5 Xbox branch of the scene reader on the synthetic Xbox level (<see cref="BosLevelSceneXboxFixture" />): the
///     same document shape as the PS2 one (one node per drawn element with [R | R p / 4], the mirror kept, the water quad
///     at pz / 4, the untextured element, the markers), built from mesh records: the strip minus its stitch, orientation
///     by vertex normals, the zero normal repaired, UVs through the power-of-two texture (spec 7.4), the P8 water texture
///     with its stored alpha, the Xbox native rows, coverage and diagnostics, and the level whose disc ships no world.
///     Each rule is checked against the rival reading it rules out.
/// </summary>
public sealed class BosLevelSceneXboxReaderTests
{
    private const string Untextured = BosLevelSceneWorld.UntexturedMaterialName;

    private static readonly string[] DrawnNodes = ["element:0", "element:1", "element:2", "water:3"];

    /// <summary>
    ///     The Xbox level composes into the same shape as the PS2 fixture's: 9 nodes, 4 meshes (three elements and the
    ///     water quad), 4 materials, 3 images (two world textures and the water) and 2 palettes; every material
    ///     double-sided. The world is read as an Xbox world (its census is clean, its payloads two mesh records) and the
    ///     geometry row lists the records where a PS2 level lists packets. Control: the PS2 fixture's geometry row has
    ///     packets and no mesh records.
    /// </summary>
    [Fact]
    public void Read_ComposesTheXboxLevelInThePs2Shape()
    {
        var document = Read(Fixture.Files(), Fixture.DataFilePath).Document;

        Assert.Equal(BosLevelSceneFormat.FormatId, document.SourceFormat);
        Assert.Equal(Fixture.LongName, document.Name);
        Assert.Equal(9, document.Nodes.Count);
        Assert.Equal((4, 4, 3, 2), (document.Meshes.Count, document.Materials.Count, document.Images.Count,
            document.Palettes.Count));
        Assert.All(DrawnNodes, name => Assert.NotNull(Node(document, name).MeshIndex));
        Assert.All(document.Materials, static material => Assert.True(material.DoubleSided));
        Assert.Equal("Xbox", Row(document, BosLevelSceneNativeState.LevelKind)["platform"]!.GetValue<string>());
        var geometry = Row(document, BosLevelSceneNativeState.GeometryKind);
        Assert.Equal(2, geometry["meshRecords"]!.AsArray().Count);
        Assert.Null(geometry["packets"]);

        // ⛔ Control: the PS2 level's row.
        var ps2 = Row(Read(BosLevelSceneFixture.Files()).Document, BosLevelSceneNativeState.GeometryKind);
        Assert.Equal(2, ps2["packets"]!.AsArray().Count);
        Assert.Null(ps2["meshRecords"]);
    }

    /// <summary>
    ///     Rule 5.1 on the Xbox (spec 5, both consoles): every vertex of every drawn element lies inside its own stored box;
    ///     the mirrored element keeps a determinant -1 transform. Controls on the same vertices: without the mirror element
    ///     1 lands at x 50 to 66 (box -66 to -50); (R v + p) / 4 puts element 2's (64, 0) vertex at (4, 24).
    /// </summary>
    [Fact]
    public void Read_PlacesXboxElementsBy_R_Of_V_Plus_P_OverFour()
    {
        var document = Read(Fixture.Files(), Fixture.DataFilePath).Document;

        Assert.Equal(1f, World(document, NodeIndex(document, "element:0")).GetDeterminant(), 5);
        Assert.Equal(-1f, World(document, NodeIndex(document, "element:1")).GetDeterminant(), 5);
        Assert.Equal(1f, World(document, NodeIndex(document, "element:2")).GetDeterminant(), 5);
        AssertInsideBox(document, "element:0", new Vector3(10, 20, 3), new Vector3(26, 36, 3));
        AssertInsideBox(document, "element:1", new Vector3(-66, 10, 2), new Vector3(-50, 26, 2));
        AssertInsideBox(document, "element:2", new Vector3(-24, 4, 1), new Vector3(-8, 20, 1));

        // ⛔ Controls.
        Assert.All(Primitive(document, "element:1").Vertices,
            static v => Assert.InRange((v.Position.X * 4 + 200) / 4, 50f, 66f));
        var rival = (new Vector2(0, 64) + new Vector2(16, 32)) / 4;
        Assert.False(rival.X is >= -24 and <= -8);
    }

    /// <summary>
    ///     The strip 0, 1, 2, 3, 3 keeps two triangles per element and drops the stitch; both are emitted facing their +Z
    ///     normals, the second with corners 2 and 3 swapped. The geometry row records 3 drawn, 1 stitch, 2 kept per record
    ///     and 1 agreed, 1 flipped per array. Controls: the strip's own second triangle faces -Z; a triangle-list reading
    ///     keeps one.
    /// </summary>
    [Fact]
    public void Read_KeepsTheStripMinusItsStitchAndOrientsByTheNormals()
    {
        var document = Read(Fixture.Files(), Fixture.DataFilePath).Document;
        var primitive = Primitive(document, "element:0");

        Assert.Equal(2, primitive.Indices.Count / 3);
        for (var i = 0; i < primitive.Indices.Count; i += 3)
        {
            Assert.True(Facing(primitive.Vertices, primitive.Indices[i], primitive.Indices[i + 1],
                primitive.Indices[i + 2]) > 0);
        }

        var geometry = Row(document, BosLevelSceneNativeState.GeometryKind);
        Assert.All(geometry["meshRecords"]!.AsArray(), static row =>
        {
            Assert.Equal((4, 5), (row![2]!.GetValue<int>(), row[4]!.GetValue<int>()));
            Assert.Equal((3, 1, 2), (row[5]!.GetValue<int>(), row[6]!.GetValue<int>(), row[7]!.GetValue<int>()));
        });
        Assert.All(geometry["arrays"]!.AsArray(), static row =>
        {
            Assert.Equal(1, row![5]!.GetValue<int>());
            Assert.Equal(1, row[6]!.GetValue<int>());
        });

        // ⛔ Controls.
        Vector3[] pool = [Vector3.Zero, new(16, 0, 0), new(0, 16, 0), new(16, 16, 0)];
        Assert.True(Vector3.Cross(pool[2] - pool[1], pool[3] - pool[1]).Z < 0);
        Assert.Single(Fixture.Strip.Chunk(3), static triangle => triangle.Length == 3);
    }

    /// <summary>
    ///     Spec 7.4: an Xbox UV addresses the power-of-two texture, so on the 24-wide texture (32 wide in the engine) the
    ///     stored U 12288 is the document u 12288 x 32 / (32767 x 24), about 0.50002, and on the 16-wide one 12288 / 32767,
    ///     about 0.37501; the untextured element keeps the stored value over 32767. Controls: the real-size reading
    ///     (U / 32767) on the 24-wide texture gives 0.37501, which element 0 does not carry; the PS2 reading (U / (16 x 24))
    ///     would give 32.
    /// </summary>
    [Fact]
    public void Read_NormalizesXboxUvsThroughThePowerOfTwoTexture()
    {
        var document = Read(Fixture.Files(), Fixture.DataFilePath).Document;
        const double padded = Fixture.ProbeU * 32.0 / (32767.0 * Fixture.FirstWidth);
        const double real = Fixture.ProbeU / 32767.0;

        var wide = Primitive(document, "element:0").Vertices;
        Assert.Contains(wide, v => Math.Abs(v.TexCoord.X - padded) < 1e-6);
        Assert.DoesNotContain(wide, v => Math.Abs(v.TexCoord.X - real) < 1e-4);
        Assert.All(wide, static v => Assert.InRange(v.TexCoord.Y, 0f, 1f));
        Assert.Contains(Primitive(document, "element:1").Vertices, v => Math.Abs(v.TexCoord.X - real) < 1e-6);
        Assert.Contains(Primitive(document, "element:2").Vertices, v => Math.Abs(v.TexCoord.X - real) < 1e-6);
        Assert.Equal(Untextured, document.Materials[Primitive(document, "element:2").MaterialIndex!.Value].Name);

        // ⛔ Control: the PS2 rule's coordinate for the same word.
        Assert.Equal(32.0, Fixture.ProbeU / (16.0 * Fixture.FirstWidth));
    }

    /// <summary>
    ///     Record B's vertex 2 stores a zero normal: it is recomputed from its incident triangles, (0, 0, 1), and counted
    ///     against the Xbox threshold. Control: the stored normal is (0, 0, 0).
    /// </summary>
    [Fact]
    public void Read_RepairsTheZeroStoredNormal()
    {
        var document = Read(Fixture.Files(), Fixture.DataFilePath).Document;

        Assert.All(Primitive(document, "element:2").Vertices, static v => Assert.Equal(Vector3.UnitZ, v.Normal));
        Assert.Contains("1 zero and 0 short stored normals: 1 recomputed",
            Diagnostic(document, BosLevelSceneDiagnostics.Normals), StringComparison.Ordinal);
        Assert.Equal(0, BosLevelSceneXboxFixture.VertexBlock(2)[4 + 16 * 2 + 10]);
    }

    /// <summary>
    ///     The water quad lies over (100, 200) to (220, 320) at pz / 4 = 30 with a blend material bound to the slot-7 P8
    ///     texture: its image keeps the section as its original (container <c>bmt.bos.xbox-tex</c>), its palette is the
    ///     stored 1,024 bytes read linearly, and its PNG's tRNS is the stored alpha 240. Control: the PS2 rule (the GS
    ///     convention, a x 255 / 128) would write a different alpha for 240.
    /// </summary>
    [Fact]
    public void Read_DrawsTheXboxWaterWithItsP8TextureAndStoredAlpha()
    {
        var codec = new TransparencySpy();
        var document = Read(Fixture.Files(), Fixture.DataFilePath, codec: codec).Document;
        var index = NodeIndex(document, "water:3");
        var world = World(document, index);

        Assert.Equal(new Vector3(100, 200, 30), Vector3.Transform(Vector3.Zero, world));
        Assert.Equal(new Vector3(220, 320, 30), Vector3.Transform(new Vector3(1, 1, 0), world));
        var material = document.Materials[Assert.Single(document.Meshes[document.Nodes[index].MeshIndex!.Value]
            .Primitives).MaterialIndex!.Value];
        Assert.Equal(SceneAlphaMode.Blend, material.AlphaMode);
        var binding = Assert.NotNull(material.Texture);
        var source = document.Images[binding.ImageIndex].Source!;
        Assert.Equal(BosLevelSceneTextures.XboxWaterContainer, source.Container);
        Assert.Equal("xbox-tex/p8", source.Descriptor.PixelFormatCode);
        Assert.NotNull(source.Derivation?.Payload);
        var palette = document.Palettes[source.PaletteIndex!.Value];
        Assert.Equal(Fixture.WaterAlpha, palette.Entries[0].A);
        Assert.Equal(Fixture.WaterAlpha, Assert.Single(codec.WaterTransparency)[0]);

        // ⛔ Control: the GS reading of the same byte.
        Assert.NotEqual(Fixture.WaterAlpha, BosTexture.ScaleAlpha(Fixture.WaterAlpha));
    }

    /// <summary>
    ///     The Xbox diagnostics: each code once; the saturation note (the boost applied to all three images, rule
    ///     <see cref="BosLevelSceneFormat.XboxSaturationRuleId" />, and where the display gamma ramp is drawn, rule
    ///     <see cref="BosLevelSceneFormat.XboxDisplayGammaRuleId" />); the alpha note naming the Xbox range and its
    ///     read-back, the lighting note naming the Xbox's own chain and the Assumed Xbox alpha rule (slice S10); the load
    ///     note naming the Xbox order's GLOBAL_X.CLP, asked for once the world is an Xbox one; no refusal. Control: the PS2
    ///     fixture raises no saturation note, names neither, and never asks for GLOBAL_X.CLP.
    /// </summary>
    [Fact]
    public void Read_RaisesTheXboxDiagnostics()
    {
        var document = Read(Fixture.Files(), Fixture.DataFilePath).Document;
        var codes = document.Diagnostics.Select(static d => d.Code).ToList();

        Assert.Equal(codes.Distinct(StringComparer.Ordinal), codes);
        Assert.StartsWith("3 of 3 image(s): Xbox saturation boost 1.3",
            Diagnostic(document, BosLevelSceneDiagnostics.Saturation), StringComparison.Ordinal);
        Assert.Contains(BosLevelSceneDiagnostics.DisplayGammaNote,
            Diagnostic(document, BosLevelSceneDiagnostics.Saturation), StringComparison.Ordinal);
        Assert.Contains("(Xbox 0..255, a' = 2a - 1) is read back as (a' + 1) >> 1",
            Diagnostic(document, BosLevelSceneDiagnostics.Alpha), StringComparison.Ordinal);
        Assert.Contains("the Xbox's own chain", Diagnostic(document, BosLevelSceneDiagnostics.Lighting),
            StringComparison.Ordinal);
        Assert.Contains(BosLevelSceneDiagnostics.XboxWorldAlphaNote,
            Diagnostic(document, BosLevelSceneDiagnostics.Lighting), StringComparison.Ordinal);
        Assert.Contains("GLOBAL_X.CLP: not found", Diagnostic(document, BosLevelSceneDiagnostics.Load),
            StringComparison.Ordinal);
        Assert.DoesNotContain(BosLevelSceneDiagnostics.RefusedElements, codes);

        // ⛔ Control: the PS2 level.
        var ps2 = Read(BosLevelSceneFixture.Files()).Document;
        Assert.DoesNotContain(ps2.Diagnostics, static d => d.Code == BosLevelSceneDiagnostics.Saturation);
        Assert.DoesNotContain("the Xbox's own chain", Diagnostic(ps2, BosLevelSceneDiagnostics.Lighting),
            StringComparison.Ordinal);
        Assert.DoesNotContain(BosLevelSceneDiagnostics.XboxWorldAlphaNote,
            Diagnostic(ps2, BosLevelSceneDiagnostics.Lighting), StringComparison.Ordinal);
        Assert.DoesNotContain("GLOBAL_X", Diagnostic(ps2, BosLevelSceneDiagnostics.Load), StringComparison.Ordinal);
    }

    /// <summary>
    ///     The coverage declares 24 elements: 2 records, the 12 regions of the Xbox world's census (header, the region at
    ///     0xB8, the kd-tree, the elements, two mesh records, the water record, the cell table, two index buffers and two
    ///     vertex blocks), 4 elements, 2 descriptors and 4 placements; 18 typed (the records, vertex blocks and index buffers
    ///     the drawn elements use among them), 6 native only, none dropped. Control: the PS2 fixture's census has 8
    ///     regions, no Xbox region among them.
    /// </summary>
    [Fact]
    public void Read_ClassifiesEveryXboxCensusElementOnce()
    {
        var coverage = Read(Fixture.Files(), Fixture.DataFilePath).Coverage;

        Assert.Equal((24, 18, 6, 0), (coverage.TotalCount, coverage.TypedCount, coverage.NativeOnlyCount,
            coverage.DroppedCount));
        var regions = coverage.Elements.Where(static e => e.Identity.StartsWith("world:Xbox", StringComparison.Ordinal))
            .ToList();
        Assert.Equal(6, regions.Count);
        Assert.All(regions,
            e => Assert.Equal(ModelSourceCoverageKind.Typed, coverage.GetClassification(e.Identity).Kind));

        // ⛔ Control: the PS2 level.
        var ps2 = Read(BosLevelSceneFixture.Files()).Coverage;
        Assert.DoesNotContain(ps2.Elements, static e => e.Identity.StartsWith("world:Xbox", StringComparison.Ordinal));
    }

    /// <summary>
    ///     The native rows: the element row names its +0x08 column <c>word08</c> and keeps element 1's determinant -1; the
    ///     passes row says the Xbox stores no render state. Control: the PS2 element row names the column <c>qwords</c>.
    /// </summary>
    [Fact]
    public void Read_KeepsTheXboxNativeRows()
    {
        var document = Read(Fixture.Files(), Fixture.DataFilePath).Document;

        var elements = Row(document, BosLevelSceneNativeState.ElementsKind);
        Assert.Equal("word08", elements["columns"]!.AsArray()[5]!.GetValue<string>());
        Assert.Equal(-1d, elements["elements"]!.AsArray()[Fixture.MirroredElement]![10]!.GetValue<double>());
        Assert.Equal(1L, elements["elements"]!.AsArray()[Fixture.TexturedElement]![5]!.GetValue<long>());
        Assert.Contains("An Xbox mesh record stores no render state",
            Row(document, BosLevelSceneNativeState.PassesKind)["note"]!.GetValue<string>(), StringComparison.Ordinal);

        // ⛔ Control: the PS2 element row.
        var ps2 = Row(Read(BosLevelSceneFixture.Files()).Document, BosLevelSceneNativeState.ElementsKind);
        Assert.Equal("qwords", ps2["columns"]!.AsArray()[5]!.GetValue<string>());
    }

    /// <summary>An inspection read decodes no pixel and builds the same nodes, materials and bindings as a conversion read.</summary>
    [Fact]
    public void Read_InspectionBuildsTheSameXboxDocumentWithoutPixels()
    {
        var conversion = Read(Fixture.Files(), Fixture.DataFilePath).Document;
        var inspection = Read(Fixture.Files(), Fixture.DataFilePath, ModelReadPurpose.Inspection).Document;

        Assert.Equal(conversion.Nodes.Select(static n => n.Name), inspection.Nodes.Select(static n => n.Name));
        Assert.Equal(conversion.Materials.Select(static m => (m.Name, m.Texture?.ImageIndex)),
            inspection.Materials.Select(static m => (m.Name, m.Texture?.ImageIndex)));
        Assert.All(inspection.Images, static image => Assert.Null(image.Source!.Derivation?.Payload));
        Assert.All(conversion.Images, static image => Assert.NotNull(image.Source!.Derivation?.Payload));
    }

    /// <summary>
    ///     A level whose slot-0 world is in no resident clump, as the Xbox disc ships LAB_2b, is refused with the S1
    ///     loader's reason; the console is told from the slot-7 P8 texture. Control: the same files with the world read.
    /// </summary>
    [Fact]
    public void Read_RefusesALevelWhoseDiscShipsNoWorld()
    {
        var error = Assert.Throws<NotSupportedException>(() => Read(Fixture.Files(false), Fixture.DataFilePath));

        Assert.Contains("the Xbox disc ships no world for " + Fixture.Code, error.Message, StringComparison.Ordinal);
        Assert.NotNull(Read(Fixture.Files(), Fixture.DataFilePath).Document);
    }

    /// <summary>
    ///     The fixture's world is what it claims: an Xbox world (every drawable element stores 1 at +0x08), two mesh records,
    ///     a clean census. Control: read as a PS2 world, the elements' 1-qword "packets" do not decode as VIF streams, so
    ///     the platform rule, not the reader's choice, decides.
    /// </summary>
    [Fact]
    public void Fixture_IsAnXboxWorld()
    {
        var (_, cells) = BosWorldTextureFixture.Pack(Fixture.Chunk());
        var bytes = Fixture.World(cells);

        Assert.True(BosWorldFile.TryDetectPlatform(bytes, out var platform, out var error), error);
        Assert.Equal(BosPlatform.Xbox, platform);
        Assert.True(BosWorldFile.TryParse(bytes, BosPlatform.Xbox, "TSX", out var world, out error), error);
        Assert.Equal(2, world.Payloads.MeshRecords.Count);
        Assert.True(world.Census.IsClean, world.Census.Describe());
    }

    private static ScenePrimitive Primitive(ModelDocument document, string name)
    {
        return Assert.Single(document.Meshes[Node(document, name).MeshIndex!.Value].Primitives);
    }

    private static void AssertInsideBox(ModelDocument document, string name, Vector3 min, Vector3 max)
    {
        var world = World(document, NodeIndex(document, name));
        foreach (var vertex in Primitive(document, name).Vertices)
        {
            var placed = Vector3.Transform(vertex.Position, world);
            Assert.InRange(placed.X, min.X - 1e-4f, max.X + 1e-4f);
            Assert.InRange(placed.Y, min.Y - 1e-4f, max.Y + 1e-4f);
            Assert.InRange(placed.Z, min.Z - 1e-4f, max.Z + 1e-4f);
        }
    }

    private static float Facing(IReadOnlyList<SceneVertex> vertices, int a, int b, int c)
    {
        var p = vertices[a].Position;
        return Vector3.Dot(Vector3.Cross(vertices[b].Position - p, vertices[c].Position - p), vertices[a].Normal);
    }

    /// <summary>The production codec, recording the tRNS of every PNG written with one (the water's).</summary>
    private sealed class TransparencySpy : IBosLevelSceneTextureCodec
    {
        public List<byte[]> WaterTransparency { get; } = [];

        public bool TryDecodeWorldTexture(BosWorldTextureChunk chunk, BosWorldTextureDescriptor descriptor,
            out BosWorldTextureImage image, out string error)
        {
            return BosLevelSceneTextureCodec.Instance.TryDecodeWorldTexture(chunk, descriptor, out image, out error);
        }

        public bool TryDecodeTexture(byte[] section, string name, out BosTexture texture, out string error)
        {
            return BosLevelSceneTextureCodec.Instance.TryDecodeTexture(section, name, out texture, out error);
        }

        public bool TryDecodeXboxTexture(byte[] section, string name, out BosXboxTexture texture, out string error)
        {
            return BosLevelSceneTextureCodec.Instance.TryDecodeXboxTexture(section, name, out texture, out error);
        }

        public byte[] EncodeIndexedPng(int width, int height, byte[] indices, byte[] paletteRgb, byte[] transparency)
        {
            if (transparency.Length > 0)
            {
                WaterTransparency.Add(transparency);
            }

            return BosLevelSceneTextureCodec.Instance.EncodeIndexedPng(width, height, indices, paletteRgb,
                transparency);
        }

        public byte[] EncodeTruecolorPng(int width, int height, byte[] pixels, bool alpha)
        {
            return BosLevelSceneTextureCodec.Instance.EncodeTruecolorPng(width, height, pixels, alpha);
        }
    }
}
