using System.Numerics;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Core.Modeling.Starfield;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Nif.NifModelTestSupport;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>
///     Cut-2 package K10 Starfield scene graphs through the full reader: a BSGeometry's LOD slot 0 names an external
///     <c>.mesh</c>, resolved through the read's companion resolver under the renderer's path rule and decoded by the
///     one <c>.mesh</c> decoder and builder the lone reader uses, so the typed primitive is the lone reader's; every
///     other outcome (no mesh, a mesh that does not resolve, decode or match the slot's counts, inline BSMeshData)
///     leaves the shape NativeOnly with its reason. Fixtures are hand-laid from nif.xml
///     (<see cref="NifK10StarfieldFixtures" />); each test names the wrong reading it refuses.
/// </summary>
public sealed class NifK10SceneReaderTests
{
    /// <summary>
    ///     The shape's primitive is exactly the lone <c>.mesh</c> reader's primary primitive for the same bytes:
    ///     vertices (correctly rounded positions, Dec4 normals, UV0, white vertex color), triangles, tangents with glTF
    ///     handedness, the second UV set and the source streams (colors, bone and weight slots) in the same order and
    ///     bytes. The root's translation reaches the document, the shape is Typed and its native row records the slot
    ///     and the resolution. Control: the same scene with no companion holding the mesh is not typed (see
    ///     <see cref="AMeshThatDoesNotResolveStaysNative" />), so the primitive cannot come from the NIF alone.
    /// </summary>
    [Fact]
    public void SlotZeroMeshIsTheLoneReadersPrimitive()
    {
        var mesh = NifK10StarfieldFixtures.Quad(true);
        var result = ReadWithMeshes(NifK10StarfieldFixtures.Scene(), (NifK10StarfieldFixtures.MeshVirtualPath, mesh));
        var document = result.Document;
        SceneValidation.ValidateStructure(document);
        Assert.Equal(new Vector3(1f, 2f, 3f),
            Assert.Single(document.Nodes, node => node.Name == "Root").LocalTransform.Translation);
        var primitive = PrimitiveOf(document, "Shape");
        var lone = StarfieldMeshModelTestSupport.Primary(StarfieldMeshModelTestSupport.Read(mesh).Document);

        Assert.Equal(lone.Vertices, primitive.Vertices);
        Assert.Equal(lone.Indices, primitive.Indices);
        Assert.Equal(lone.Tangents!.Values, primitive.Tangents!.Values);
        Assert.Equal(lone.NormalMode, primitive.NormalMode);
        Assert.Equal(SceneNormalProvenanceKind.Authored, primitive.NormalProvenance!.Kind);
        Assert.Equal(lone.AdditionalTextureCoordinates.Count, primitive.AdditionalTextureCoordinates.Count);
        for (var set = 0; set < lone.AdditionalTextureCoordinates.Count; set++)
        {
            Assert.Equal(lone.AdditionalTextureCoordinates[set].Values, primitive.AdditionalTextureCoordinates[set].Values);
        }

        Assert.Equal(lone.Attributes.Select(stream => stream.Name), primitive.Attributes.Select(stream => stream.Name));
        for (var stream = 0; stream < lone.Attributes.Count; stream++)
        {
            Assert.Equal(lone.Attributes[stream].CopyContent(), primitive.Attributes[stream].CopyContent());
        }

        Assert.Contains(primitive.Attributes, stream => stream.Name == "starfield.weight.1");
        Assert.Equal(ModelSourceCoverageKind.Typed, Kind(result, NifK10StarfieldFixtures.ShapeBlock));
        var payload = PayloadOf(document, primitive);
        Assert.Equal("external .mesh", payload["source"]!.GetValue<string>());
        Assert.Equal(@"geometries\0123456789abcdef0123\fedcba9876543210fedc.mesh",
            payload["mesh"]!["resolution"]!["lookupPath"]!.GetValue<string>());
        Assert.Equal("resolved", payload["mesh"]!["resolution"]!["outcome"]!.GetValue<string>());
        Assert.Equal(4, payload["mesh"]!["vertexCount"]!.GetValue<int>());
        Assert.Equal(2, payload["mesh"]!["weightsPerVertex"]!.GetValue<int>());
        Assert.Equal(4, payload["lods"]!.AsArray().Count);
        Assert.Equal(NifK10StarfieldFixtures.MeshPath, payload["lods"]![0]!["meshPath"]!.GetValue<string>());
    }

    /// <summary>
    ///     A slot-0 mesh no companion holds leaves the shape NativeOnly with the unresolved reason and a diagnostic;
    ///     its node is placed without a mesh. The read with no explicit resolver (Shared's default, over the NIF's own
    ///     source) does the same. Control: <see cref="SlotZeroMeshIsTheLoneReadersPrimitive" /> types the same scene
    ///     with the mesh.
    /// </summary>
    [Fact]
    public void AMeshThatDoesNotResolveStaysNative()
    {
        var scene = NifK10StarfieldFixtures.Scene();
        foreach (var result in new[] { ReadWithMeshes(scene), Read(scene) })
        {
            SceneValidation.ValidateStructure(result.Document);
            Assert.Empty(result.Document.Meshes);
            Assert.Null(Assert.Single(result.Document.Nodes, node => node.Name == "Shape").MeshIndex);
            AssertNative(result, NifK10StarfieldFixtures.ShapeBlock, NifStarfieldGeometryData.MeshUnresolvedReason);
            Assert.Contains(result.Document.Diagnostics, row => row.Code == NifStarfieldGeometryData.MeshDiagnostic);
        }
    }

    /// <summary>
    ///     The path rule (BMT's renderer's): '/' read as '\', trimmed, a leading '\' removed, 'geometries\' prefixed
    ///     unless present (any case) and '.mesh' appended unless present (any case). Retail stores the bare hash pair
    ///     (964,697 slots) and the rooted FaceGen form (16,591).
    /// </summary>
    [Theory]
    [InlineData(@"0123\abcd", @"geometries\0123\abcd.mesh")]
    [InlineData(@"Geometries\0123\abcd.mesh", @"Geometries\0123\abcd.mesh")]
    [InlineData("/geometries/0123/abcd", @"geometries\0123\abcd.mesh")]
    [InlineData(" 0123/abcd.MESH ", @"geometries\0123\abcd.MESH")]
    [InlineData(@"meshes\x", @"geometries\meshes\x.mesh")]
    public void MeshPathFollowsTheRendererRule(string authored, string expected)
    {
        Assert.Equal(expected, NifStarfieldGeometryData.MeshPath(authored));
    }

    /// <summary>
    ///     The rooted FaceGen form resolves to the same file as the bare hash pair, and types the same primitive.
    ///     Control: a slot naming another hash pair does not resolve against the same companions.
    /// </summary>
    [Fact]
    public void RootedAndBarePathsNameTheSameMesh()
    {
        var mesh = NifK10StarfieldFixtures.Quad();
        var rooted = ReadWithMeshes(
            NifK10StarfieldFixtures.Scene(slotPaths: [NifK10StarfieldFixtures.RootedMeshPath, null, null, null]),
            (NifK10StarfieldFixtures.MeshVirtualPath, mesh));
        Assert.Equal(ModelSourceCoverageKind.Typed, Kind(rooted, NifK10StarfieldFixtures.ShapeBlock));
        var bare = ReadWithMeshes(NifK10StarfieldFixtures.Scene(), (NifK10StarfieldFixtures.MeshVirtualPath, mesh));
        Assert.Equal(PrimitiveOf(bare.Document, "Shape").Vertices, PrimitiveOf(rooted.Document, "Shape").Vertices);

        var other = ReadWithMeshes(
            NifK10StarfieldFixtures.Scene(slotPaths: [NifK10StarfieldFixtures.LodPath, null, null, null]),
            (NifK10StarfieldFixtures.MeshVirtualPath, mesh));
        AssertNative(other, NifK10StarfieldFixtures.ShapeBlock, NifStarfieldGeometryData.MeshUnresolvedReason);
    }

    /// <summary>
    ///     Slot 0's Indices Size and Num Verts must equal the mesh's (they do on every retail slot): a slot declaring 5
    ///     vertices over the 4-vertex quad is NativeOnly with the counts reason. Control: the declared 6 and 4 type it
    ///     (<see cref="SlotZeroMeshIsTheLoneReadersPrimitive" />).
    /// </summary>
    [Fact]
    public void SlotCountsMustMatchTheMesh()
    {
        var result = ReadWithMeshes(NifK10StarfieldFixtures.Scene(declared: (6u, 5u)),
            (NifK10StarfieldFixtures.MeshVirtualPath, NifK10StarfieldFixtures.Quad()));
        AssertNative(result, NifK10StarfieldFixtures.ShapeBlock, NifStarfieldGeometryData.MeshCountsReason);
        Assert.Contains(result.Document.Diagnostics, row => row.Code == NifStarfieldGeometryData.MeshDiagnostic &&
                                                            DiagnosticText(row).Contains("Num Verts 5",
                                                                StringComparison.Ordinal));
    }

    /// <summary>
    ///     A mesh the <c>.mesh</c> rules refuse (tangent W code 1, which the lone reader refuses as corrupt input) or
    ///     that does not decode at all leaves the shape NativeOnly with the undecoded reason: the NIF itself is not
    ///     corrupt. Controls: the lone reader throws on the same tangent-code-1 bytes, and the code-3 quad types.
    /// </summary>
    [Fact]
    public void AMeshTheMeshRulesRefuseStaysNative()
    {
        var refused = StarfieldMeshTestBuilder.Quad();
        refused.Tangents = [.. Enumerable.Repeat(StarfieldMeshTestBuilder.PackDec4(1023, 512, 512, 1), 4)];
        var bytes = refused.Build();
        Assert.Throws<InvalidDataException>(() => StarfieldMeshModelTestSupport.Read(bytes));
        AssertNative(ReadWithMeshes(NifK10StarfieldFixtures.Scene(), (NifK10StarfieldFixtures.MeshVirtualPath, bytes)),
            NifK10StarfieldFixtures.ShapeBlock, NifStarfieldGeometryData.MeshUndecodedReason);
        AssertNative(ReadWithMeshes(NifK10StarfieldFixtures.Scene(),
                (NifK10StarfieldFixtures.MeshVirtualPath, "not a mesh"u8.ToArray())),
            NifK10StarfieldFixtures.ShapeBlock, NifStarfieldGeometryData.MeshUndecodedReason);

        Assert.Equal(ModelSourceCoverageKind.Typed, Kind(ReadWithMeshes(NifK10StarfieldFixtures.Scene(),
            (NifK10StarfieldFixtures.MeshVirtualPath, NifK10StarfieldFixtures.Quad())), NifK10StarfieldFixtures.ShapeBlock));
    }

    /// <summary>
    ///     With NiAVObject Flags bit 512 set the slot stores inline BSMeshData (nif.xml's BSMeshArray arg), which
    ///     decodes and tiles but is not read: the shape is NativeOnly with the inline reason. Control: bit 512 clear
    ///     with a Mesh Path types the same quad.
    /// </summary>
    [Fact]
    public void InlineMeshDataStaysNative()
    {
        var result = Read(NifK10StarfieldFixtures.InlineScene());
        SceneValidation.ValidateStructure(result.Document);
        Assert.Empty(result.Document.Meshes);
        AssertNative(result, NifK10StarfieldFixtures.ShapeBlock, NifStarfieldGeometryData.InlineMeshReason);

        Assert.Equal(ModelSourceCoverageKind.Typed, Kind(ReadWithMeshes(NifK10StarfieldFixtures.Scene(),
            (NifK10StarfieldFixtures.MeshVirtualPath, NifK10StarfieldFixtures.Quad())), NifK10StarfieldFixtures.ShapeBlock));
    }

    /// <summary>
    ///     A shape whose slot 0 holds no mesh (Has Mesh 0 everywhere) is NativeOnly with the empty-geometry reason, and
    ///     its node is placed without a mesh.
    /// </summary>
    [Fact]
    public void NoSlotZeroMeshIsEmptyGeometry()
    {
        var result = ReadWithMeshes(NifK10StarfieldFixtures.Scene(slotPaths: [null, null, null, null]),
            (NifK10StarfieldFixtures.MeshVirtualPath, NifK10StarfieldFixtures.Quad()));
        AssertNative(result, NifK10StarfieldFixtures.ShapeBlock, NifModelCoverage.EmptyGeometryReason);
        Assert.Null(Assert.Single(result.Document.Nodes, node => node.Name == "Shape").MeshIndex);
    }

    /// <summary>
    ///     Slot 0 is drawn; slot 1's mesh is not read (no companion holds it, and the shape is still typed) and stays
    ///     in the native 'lods' fact with its lookup path, with one LOD diagnostic. Control: a shape with slot 0 alone
    ///     raises no LOD diagnostic.
    /// </summary>
    [Fact]
    public void LaterLodSlotsStayNative()
    {
        string?[] slots = [NifK10StarfieldFixtures.MeshPath, NifK10StarfieldFixtures.LodPath, null, null];
        var result = ReadWithMeshes(NifK10StarfieldFixtures.Scene(slotPaths: slots),
            (NifK10StarfieldFixtures.MeshVirtualPath, NifK10StarfieldFixtures.Quad()));
        Assert.Equal(ModelSourceCoverageKind.Typed, Kind(result, NifK10StarfieldFixtures.ShapeBlock));
        Assert.Contains(result.Document.Diagnostics, row => row.Code == NifStarfieldGeometryData.LodSlotDiagnostic);
        var lods = PayloadOf(result.Document, PrimitiveOf(result.Document, "Shape"))["lods"]!.AsArray();
        Assert.Equal(NifK10StarfieldFixtures.LodPath, lods[1]!["meshPath"]!.GetValue<string>());
        Assert.Equal(@"geometries\1111111111aaaaaaaaaa\2222222222bbbbbbbbbb.mesh", lods[1]!["lookupPath"]!.GetValue<string>());
        Assert.Equal(0, lods[2]!["hasMesh"]!.GetValue<int>());

        var single = ReadWithMeshes(NifK10StarfieldFixtures.Scene(),
            (NifK10StarfieldFixtures.MeshVirtualPath, NifK10StarfieldFixtures.Quad()));
        Assert.DoesNotContain(single.Document.Diagnostics, row => row.Code == NifStarfieldGeometryData.LodSlotDiagnostic);
    }

    /// <summary>
    ///     A BSGeometry is drawn like other geometry: its node is a Transform node, under an NiNode or a
    ///     BSFaceGenNiNode root (the 1,552 retail FaceGen heads, whose root stores one more ushort).
    /// </summary>
    [Theory]
    [InlineData("NiNode")]
    [InlineData("BSFaceGenNiNode")]
    public void ShapeNodeIsATransformUnderEitherRoot(string rootType)
    {
        var result = ReadWithMeshes(NifK10StarfieldFixtures.Scene(rootType: rootType),
            (NifK10StarfieldFixtures.MeshVirtualPath, NifK10StarfieldFixtures.Quad()));
        SceneValidation.ValidateStructure(result.Document);
        Assert.Equal(SceneNodeRole.Transform, Assert.Single(result.Document.Nodes, node => node.Name == "Shape").Role);
        Assert.Equal(ModelSourceCoverageKind.Typed, Kind(result, NifK10StarfieldFixtures.ShapeBlock));
    }

    /// <summary>
    ///     A BSWeakReferenceNode (every retail BS 172 file is one) is placed as a node; its references are summarized
    ///     in one diagnostic and not drawn. The node's Form ID (from BS 173) and unknown structs (from BS 175) are read
    ///     at their keys. Control: a scene without one raises no weak-reference diagnostic.
    /// </summary>
    [Theory]
    [InlineData(172u)]
    [InlineData(173u)]
    [InlineData(175u)]
    public void WeakReferencesArePlacedNotDrawn(uint bs)
    {
        var result = Read(NifK10StarfieldFixtures.WeakReferenceScene(bs));
        SceneValidation.ValidateStructure(result.Document);
        Assert.Equal("Refs", Assert.Single(result.Document.Nodes).Name);
        Assert.Empty(result.Document.Meshes);
        var diagnostic = Assert.Single(result.Document.Diagnostics,
            row => row.Code == NifStarfieldSceneFacts.WeakReferenceDiagnostic);
        var text = DiagnosticText(diagnostic);
        Assert.Contains("1 BSWeakReferenceNode block(s)", text, StringComparison.Ordinal);
        Assert.Contains("1 reference(s) (2 transform(s), 0 material override(s))", text, StringComparison.Ordinal);
        Assert.Contains("0 water reference(s)", text, StringComparison.Ordinal);

        Assert.DoesNotContain(ReadWithMeshes(NifK10StarfieldFixtures.Scene(),
                (NifK10StarfieldFixtures.MeshVirtualPath, NifK10StarfieldFixtures.Quad())).Document.Diagnostics,
            row => row.Code == NifStarfieldSceneFacts.WeakReferenceDiagnostic);
    }

    /// <summary>Reads a fixture with BMT's companion resolver over an in-memory file system holding the given
    /// files.</summary>
    internal static ModelReadResult ReadWithMeshes(byte[] bytes, params (string Path, byte[] Bytes)[] files)
    {
        var companions = Companions(files);
        try
        {
            return ReadWith(bytes, companions.ResolveAsync);
        }
        finally
        {
            companions.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }

    /// <summary>Asserts one block's classification is NativeOnly with the reason.</summary>
    internal static void AssertNative(ModelReadResult result, int block, string reason)
    {
        var row = Assert.Single(result.Coverage.Classifications,
            classification => classification.ElementIdentity == $"block:{block}");
        Assert.Equal(ModelSourceCoverageKind.NativeOnly, row.Kind);
        Assert.Equal(reason, row.Reason);
    }

    /// <summary>One block's classification kind.</summary>
    internal static ModelSourceCoverageKind Kind(ModelReadResult result, int block)
    {
        return Assert.Single(result.Coverage.Classifications, row => row.ElementIdentity == $"block:{block}").Kind;
    }

    /// <summary>The native row payload of the mesh holding the primitive.</summary>
    internal static JsonObject PayloadOf(ModelDocument document, ScenePrimitive primitive)
    {
        var meshIndex = document.Meshes.Select((candidate, index) => (candidate, index))
            .Single(pair => pair.candidate.Primitives.Contains(primitive)).index;
        return PrimitivePayload(document, meshIndex);
    }
}
