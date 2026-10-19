using System.Buffers.Binary;
using System.Numerics;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Export;
using Slfx77.Multitool.Core.Models.Inspection;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.BrotherhoodOfSteel;

/// <summary>
///     Synthetic vectors for the two Brotherhood of Steel object mesh readers (BoS level plan, slice S8): the documents
///     (one node per submesh, positions stored / 16, the hidden submesh in the default-off layer set, orientation by the
///     stored normals), the probes against each other, the game option, and <c>mesh info|convert --entry</c> reaching a
///     section of a <c>.CLP</c> through the model workflow.
/// </summary>
public sealed class BosMeshModelReaderTests : IDisposable
{
    private const uint MeshTag = 0x2DB0C18B;
    private const uint BlobTag = 0x12345678;
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "bmt-bos-mesh-" + Guid.NewGuid().ToString("N"));

    public BosMeshModelReaderTests()
    {
        Directory.CreateDirectory(_directory);
    }

    public void Dispose()
    {
        Directory.Delete(_directory, true);
    }

    [Fact]
    public void ReadPs2_OneNodePerSubmeshPositionsOver16AndTheHiddenSubmeshInTheOffLayer()
    {
        var section = Ps2Section(hidden: 0b10);

        var result = Read(new BosPs2MeshModelReader(), section, "#2DB0C18B");
        var document = result.Document;
        SceneValidation.ValidateStructure(document);

        Assert.Equal("bmt.bos.mesh.ps2", document.SourceFormat);
        Assert.Equal("#2DB0C18B", document.Name);
        Assert.Equal(["#2DB0C18B", "submesh:0", "submesh:1"], document.Nodes.Select(static node => node.Name));
        Assert.Equal([1, 2], document.Nodes[0].Children);
        Assert.Equal(2, document.Meshes.Count);
        var material = Assert.Single(document.Materials);
        Assert.True(material.DoubleSided);
        Assert.Null(material.Texture);

        // Stored integers / 16: (32, 0, 0) is (2, 0, 0). ⛔ The stored values themselves are not in the document.
        var positions = document.Meshes[0].Primitives[0].Vertices.Select(static vertex => vertex.Position).ToList();
        Assert.Contains(new Vector3(2, 0, 0), positions);
        Assert.Contains(new Vector3(0, 3, 1), positions);
        Assert.DoesNotContain(new Vector3(32, 0, 0), positions);

        // Submesh 1 is hidden by default: a member of the default-off layer set, and only of that one.
        var layer = Assert.Single(document.LayerSets);
        Assert.Equal((BosMeshModelDocument.HiddenLayerId, false), (layer.Id, layer.DefaultOn));
        Assert.Equal([2], layer.Members);

        Assert.Equal(SceneHandedness.Unknown, document.SourceBasis!.Handedness);
        // The world unit, one inch, Assumed (2026-10-14), as the level scene reader declares it.
        Assert.Equal(SceneValueProvenance.Assumed, document.Units!.Provenance);
        Assert.Equal(0.0254, document.Units.MetersPerUnit);
        Assert.Equal(["bmt.bos.mesh.ps2.header", "bmt.bos.mesh.ps2.submesh", "bmt.bos.mesh.ps2.submesh"],
            document.NativeStates.Select(static row => row.Kind));
        foreach (var code in new[] { BosMeshModelDiagnostics.Frame, BosMeshModelDiagnostics.Orientation,
                     BosMeshModelDiagnostics.HiddenSubmeshes })
        {
            Assert.Equal(SceneDiagnosticSeverity.Information,
                Assert.Single(document.Diagnostics, diagnostic => diagnostic.Code == code).Severity);
        }

        Assert.Equal(SceneDiagnosticSeverity.Warning, Assert.Single(document.Diagnostics,
            static diagnostic => diagnostic.Code == BosMeshModelDiagnostics.Untextured).Severity);
        Assert.Equal(SceneDiagnosticSeverity.Warning, Assert.Single(document.Diagnostics,
            static diagnostic => diagnostic.Code == BosMeshModelDiagnostics.Skin).Severity);

        var coverage = result.Coverage;
        Assert.Equal(["header", "header-tables", "submesh:0", "skin:0", "submesh:1", "skin:1"],
            coverage.Elements.Select(static element => element.Identity));
        Assert.Equal(ModelSourceCoverageKind.NativeOnly,
            coverage.Classifications.Single(static row => row.ElementIdentity == "skin:0").Kind);
    }

    [Fact]
    public void ReadPs2_OrientsATriangleByItsStoredNormals()
    {
        // (0, 0, 0), (0, 48, 16), (32, 0, 0) wind clockwise seen from +Z, where the stored normals point.
        int[][] clockwise = [[0, 0, 0], [0, 48, 16], [32, 0, 0]];
        var builder = new BosVifPacketBuilder();
        BosPs2MeshFixture.ObjectBatch(builder, clockwise, BosPs2MeshFixture.OpenRun(0));
        var section = BosPs2MeshFixture.Section([builder.Build()]);

        var primitive = Read(new BosPs2MeshModelReader(), section, "cw.vif").Document.Meshes[0].Primitives[0];

        // ⛔ Strip order is (0, 1, 2); the rule swaps corners 2 and 3, so the emitted triangle agrees with +Z.
        var v = primitive.Vertices;
        var i = primitive.Indices;
        Assert.Equal(new Vector3(2, 0, 0), v[i[1]].Position);
        Assert.Equal(new Vector3(0, 3, 1), v[i[2]].Position);
        var normal = Vector3.Cross(v[i[1]].Position - v[i[0]].Position, v[i[2]].Position - v[i[0]].Position);
        Assert.True(normal.Z > 0);
    }

    [Fact]
    public void ReadXbox_DrawsAHiddenSegmentAloneAndJoinsBatchTwoToItsSegment()
    {
        // N = 2, T = (0, 3, 6, 6, 9, 9); batch 1: segment 0 = indices 0..2, segment 1 = 3..5; batch 2: segment 0 =
        // 6..8, segment 1 empty.
        ushort[] strip = [0, 1, 2, 3, 4, 5, 6, 7, 8];
        var section = XboxSection(strip, [0, 3, 6, 6, 9, 9], hidden: 0b10, vertexCount: 9);

        var result = Read(new BosXboxMeshModelReader(), section, "#2DB0C18B");
        var document = result.Document;
        SceneValidation.ValidateStructure(document);

        Assert.Equal("bmt.bos.mesh.xbox", document.SourceFormat);
        Assert.Equal(["#2DB0C18B", "submesh:0", "submesh:1"], document.Nodes.Select(static node => node.Name));

        // Segment 0 keeps its batch-1 triangle and its batch-2 triangle; the hidden segment 1 is drawn alone.
        Assert.Equal(6, document.Meshes[0].Primitives[0].Indices.Count);
        Assert.Equal(3, document.Meshes[1].Primitives[0].Indices.Count);
        Assert.Equal([2], Assert.Single(document.LayerSets).Members);

        // ⛔ The one-strip reading of the whole buffer would draw seven triangles, among them (1, 2, 3) and (5, 6, 7)
        // across the segment and batch boundaries; the document holds three.
        Assert.Equal(21, BosXboxMesh.ToTriangleList(strip).Length);
        Assert.Equal(3, document.Meshes.Sum(static mesh => mesh.Primitives[0].Indices.Count) / 3);
        Assert.Contains(document.Diagnostics, static d => d.Code == BosMeshModelDiagnostics.SecondBatch);
        Assert.Contains(result.Coverage.Elements, static element => element.Identity == "index-buffer");
    }

    [Fact]
    public void Probes_EachClaimsItsConsolesSectionAndNotTheOthers()
    {
        var ps2 = Ps2Section(0);
        var xbox = XboxSection([0, 1, 2, 3], [0, 4, 4, 4], 0, 4);

        Assert.Equal((ModelProbeKind.Supported, ModelProbeConfidence.Confirmed),
            Classify(BosMeshModelProbe.ProbePs2(ps2, ps2.Length, true)));
        Assert.Equal((ModelProbeKind.Supported, ModelProbeConfidence.Confirmed),
            Classify(BosMeshModelProbe.ProbeXbox(xbox, xbox.Length, true)));

        // ⛔ Controls: each probe refuses the other console's section and an arbitrary block.
        Assert.Equal(ModelProbeKind.NotAModel, BosMeshModelProbe.ProbePs2(xbox, xbox.Length, true).Kind);
        Assert.Equal(ModelProbeKind.NotAModel, BosMeshModelProbe.ProbeXbox(ps2, ps2.Length, true).Kind);
        var noise = Enumerable.Range(0, 1024).Select(static i => (byte)(i * 37 + 11)).ToArray();
        Assert.Equal(ModelProbeKind.NotAModel, BosMeshModelProbe.ProbePs2(noise, noise.Length, true).Kind);
        Assert.Equal(ModelProbeKind.NotAModel, BosMeshModelProbe.ProbeXbox(noise, noise.Length, true).Kind);

        // A prefix of a longer section is Tentative: the read decides.
        Assert.Equal((ModelProbeKind.Supported, ModelProbeConfidence.Tentative),
            Classify(BosMeshModelProbe.ProbePs2(ps2.AsSpan(0, ps2.Length - 16), ps2.Length, false)));
    }

    [Fact]
    public void Read_RefusesAnotherGame()
    {
        var options = new Dictionary<string, string> { [BethesdaModelRegistration.GameOption] = "fnv" };
        Assert.Throws<ArgumentException>(() => Read(new BosPs2MeshModelReader(), Ps2Section(0), "#2DB0C18B", options));
    }

    [Fact]
    public async Task MeshInfoAndConvert_ReachAClumpSectionThroughEntry()
    {
        var clump = Path.Combine(_directory, "BAR.CLP");
        await File.WriteAllBytesAsync(clump, BosClumpFixture.Build(BosClumpFile.ResidentPageLength,
        [
            new BosClumpFixture.Entry(BlobTag, Enumerable.Repeat((byte)0x5A, 96).ToArray()),
            new BosClumpFixture.Entry(MeshTag, Ps2Section(0))
        ]), TestContext.Current.CancellationToken);

        var info = await BethesdaModelWorkflow.InfoAsync(clump, "#2DB0C18B", null, null, memory: AmpleMemory(),
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(ModelInfoStatus.Completed, info.Status);
        Assert.Equal("bmt.bos.mesh.ps2", info.Document!.Format);
        Assert.Equal(2L, info.Document.Faces);

        // ⛔ The other section is not a model.
        var blob = await BethesdaModelWorkflow.InfoAsync(clump, "#12345678", null, null, memory: AmpleMemory(),
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(ModelInfoStatus.NotAModel, blob.Status);

        var output = Path.Combine(_directory, "out");
        var converted = await BethesdaModelWorkflow.ConvertAsync(clump, "#2DB0C18B", output,
            new ModelConvertOptions("glb"), null, null, null, AmpleMemory(), TestContext.Current.CancellationToken);
        var item = Assert.Single(converted.Items);
        Assert.Equal(ModelItemOutcome.Converted, item.Outcome);
        var glb = await File.ReadAllBytesAsync(Assert.IsType<string>(item.Item.OutputPath),
            TestContext.Current.CancellationToken);
        Assert.Equal("glTF"u8.ToArray(), glb.Take(4).ToArray());
    }

    /// <summary>A two-submesh PS2 section, one triangle each, the first at the origin and the second 10 units along x.</summary>
    private static byte[] Ps2Section(ulong hidden)
    {
        return BosPs2MeshFixture.Section([Span(BosPs2MeshFixture.Triangle(0)), Span(BosPs2MeshFixture.Triangle(160))],
            hidden: hidden);
    }

    private static byte[] Span(IReadOnlyList<int[]> positions)
    {
        var builder = new BosVifPacketBuilder();
        BosPs2MeshFixture.ObjectBatch(builder, positions, BosPs2MeshFixture.OpenRun(1));
        return builder.Build();
    }

    /// <summary>
    ///     An Xbox section of the 16-byte world layout (spec 15.3): the header, the segment table T0 .. T(2N+1) at
    ///     <c>+0xAC</c> (N from its length), the index buffer at <c>0xF0</c>, then the length-prefixed vertex buffer; the
    ///     vertices sit on two rows (x = 100 (i / 2), y = 0 or 200) with +Z normals, so consecutive indices make triangles.
    /// </summary>
    private static byte[] XboxSection(ushort[] strip, int[] segments, ulong hidden, int vertexCount)
    {
        const int indexBuffer = BosXboxMesh.HeaderLength;
        var vertexBuffer = indexBuffer + 2 * strip.Length;
        var section = new byte[vertexBuffer + 4 + 16 * vertexCount];
        section.AsSpan(BosXboxMesh.BonePaletteOffset, 2 * BosXboxMesh.BonePaletteLength).Fill(BosXboxMesh.BonePaletteUnused);
        BinaryPrimitives.WriteUInt64LittleEndian(section.AsSpan(BosXboxMesh.HiddenMaskOffset), hidden);
        section[BosXboxMesh.SegmentCountOffset] = (byte)(segments.Length / 2 - 1);
        BinaryPrimitives.WriteInt32LittleEndian(section.AsSpan(BosXboxMesh.VertexBufferPointerOffset), vertexBuffer);
        BinaryPrimitives.WriteInt32LittleEndian(section.AsSpan(BosXboxMesh.IndexBufferPointerOffset), indexBuffer);
        BinaryPrimitives.WriteInt32LittleEndian(section.AsSpan(BosXboxMesh.VertexCountOffset), vertexCount);
        for (var i = 0; i < segments.Length; i++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(section.AsSpan(BosXboxMesh.SegmentTableOffset + 4 * i), segments[i]);
        }

        for (var i = 0; i < strip.Length; i++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(section.AsSpan(indexBuffer + 2 * i), strip[i]);
        }

        BinaryPrimitives.WriteInt32LittleEndian(section.AsSpan(vertexBuffer), 16 * vertexCount);
        for (var i = 0; i < vertexCount; i++)
        {
            var at = vertexBuffer + 4 + 16 * i;
            BinaryPrimitives.WriteInt16LittleEndian(section.AsSpan(at), (short)(100 * (i / 2)));
            BinaryPrimitives.WriteInt16LittleEndian(section.AsSpan(at + 2), (short)(200 * (i % 2)));
            BinaryPrimitives.WriteInt16LittleEndian(section.AsSpan(at + 10), 32767);
        }

        return section;
    }

    private static ModelReadResult Read(IModelSourceReader reader, byte[] bytes, string path,
        IReadOnlyDictionary<string, string>? options = null)
    {
        var source = new InMemoryAssetSource("memory");
        var item = new ModelSourceItem(source, source.Add(path, bytes));
        using var input = new MemoryStream(bytes, false);
        var context = new ModelReadContext(item, input, BethesdaModelRegistration.CreateCache(), ModelNativeDetail.Metadata,
            options);
        return reader.Read(item, context, CancellationToken.None);
    }

    private static (ModelProbeKind, ModelProbeConfidence) Classify(ModelProbeResult result)
    {
        return (result.Kind, result.Confidence);
    }

    private static ModelMemoryGate AmpleMemory()
    {
        return new ModelMemoryGate(() => new ModelMemorySample(64L * 1024 * 1024 * 1024));
    }
}
