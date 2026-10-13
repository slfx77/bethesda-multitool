using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel.BosLevelSceneTestSupport;
using Objects = BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel.BosLevelSceneObjectFixture;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     Synthetic checks of the placed objects (BoS level plan, slice S9) on <see cref="BosLevelSceneObjectFixture" />:
///     the V-OBJ matrix world = p + s Rz(2 pi (a + 0x4000) / 65536) (v / 16) with its rivals, one shared document per
///     (mesh, texture) pair, the meshless skip, the +0x08 submesh mask, the texture slot and its UV units, the class that
///     stays a marker, the rows, diagnostics and census, and the S4 level whose only drawn-class placement is refused.
///     Since slice S9b a class-0 actor is drawn too (<see cref="BosLevelSceneActorTests" />), so the S4 fixture's 24-byte
///     class-0 record, which both fixtures keep, is a refused placement here, not a marker-only class.
/// </summary>
public sealed class BosLevelSceneObjectTests
{
    private const float Tolerance = 1e-4f;

    /// <summary>
    ///     Two placements of one mesh at different yaw and scale. The crate (angle 0x1000, scale 1, at (100, 200, 10)) turns
    ///     by 0x5000, 112.5 degrees: model (2, 0, 0) lands at (100 + 2 cos, 200 + 2 sin, 10) = (99.234633, 201.847759, 10)
    ///     and (0, 3, 1) at (100 - 3 sin, 200 + 3 cos, 11) = (97.228361, 198.851950, 11). The big crate (angle -0x4000,
    ///     record scale 2, at (-50, 30, 5)) turns by 0: (2, 0, 0) lands at (-46, 30, 5) and (0, 3, 1) at (-50, 36, 7). Both
    ///     place the same composed mesh. Controls on the same vertex: the sign-flipped angle (-a + 0x4000, 67.5 degrees)
    ///     puts (2, 0, 0) at (100.765367, 201.847759, 10), the angle without the quarter turn (22.5 degrees) at
    ///     (101.847759, 200.765367, 10), and ignoring the record scale puts the big crate's at (-48, 30, 5): none is the
    ///     composed position.
    /// </summary>
    [Fact]
    public void TwoPlacementsOfOneMesh_ComposeAtTheirOwnYawAndScale()
    {
        var document = Read(Objects.Files()).Document;

        var crate = Placed(document, Objects.Crate);
        var big = Placed(document, Objects.BigCrate);
        AssertNear(new Vector3(100f, 200f, 10f), crate(Vector3.Zero));
        AssertNear(new Vector3(99.234633f, 201.847759f, 10f), crate(new Vector3(2f, 0f, 0f)));
        AssertNear(new Vector3(97.228361f, 198.851950f, 11f), crate(new Vector3(0f, 3f, 1f)));
        AssertNear(new Vector3(-50f, 30f, 5f), big(Vector3.Zero));
        AssertNear(new Vector3(-46f, 30f, 5f), big(new Vector3(2f, 0f, 0f)));
        AssertNear(new Vector3(-50f, 36f, 7f), big(new Vector3(0f, 3f, 1f)));
        Assert.Equal(Root(document, Objects.Crate).MeshIndex, Root(document, Objects.BigCrate).MeshIndex);
        Assert.Contains(new Vector3(2f, 0f, 0f), Positions(document, Objects.Crate));

        // ⛔ Rivals: the sign flip, no quarter turn, and the record scale ignored.
        var composed = crate(new Vector3(2f, 0f, 0f));
        Assert.True(Vector3.Distance(composed, Rival(-Objects.CrateAngle + 0x4000, 1f, new Vector3(100f, 200f, 10f),
            new Vector3(2f, 0f, 0f))) > 1f);
        Assert.True(Vector3.Distance(composed, Rival(Objects.CrateAngle, 1f, new Vector3(100f, 200f, 10f),
            new Vector3(2f, 0f, 0f))) > 1f);
        Assert.True(Vector3.Distance(big(new Vector3(2f, 0f, 0f)), Rival(Objects.BigCrateAngle + 0x4000, 1f,
            new Vector3(-50f, 30f, 5f), new Vector3(2f, 0f, 0f))) > 1f);
    }

    /// <summary>
    ///     The meshless record (+0x30 = 0) draws nothing: no <c>object:7</c> node, the objects row says Meshless, the
    ///     summary counts it, the refused-placement diagnostic does not name it, and its marker stays. Control: the crate's
    ///     placement 4 is composed.
    /// </summary>
    [Fact]
    public void AMeshlessPlacement_IsSkippedSilentlyAndStaysAMarker()
    {
        var document = Read(Objects.Files()).Document;

        Assert.DoesNotContain(document.Nodes, static node => node.Name == "object:7");
        Assert.NotNull(Node(document, "placement:7"));
        Assert.Equal("Meshless", ObjectRow(document, Objects.Invisible)[5]!.GetValue<string>());
        Assert.Contains("1 placement(s) of records whose +0x30 mesh tag is 0",
            Diagnostic(document, BosLevelSceneObjectDiagnostics.Objects), StringComparison.Ordinal);
        Assert.DoesNotContain("placement 7 ", Diagnostic(document, BosLevelSceneObjectDiagnostics.Refused),
            StringComparison.Ordinal);
        Assert.NotNull(Node(document, "object:4"));
    }

    /// <summary>
    ///     The two-part mesh hides submesh 1 by its +0x08 (0b10): the placed document holds submesh 0 only, whose model x
    ///     stays within 0 to 2. Controls: +0x08 = 0b01 leaves submesh 1 only (model x 10 to 12), and 0 both.
    /// </summary>
    [Fact]
    public void TheHiddenMask_LeavesOutTheRightSubmesh()
    {
        var hidden = Read(Objects.Files()).Document;
        var mesh = hidden.Meshes[Root(hidden, Objects.Hidden).MeshIndex!.Value];
        var primitive = Assert.Single(mesh.Primitives);
        Assert.Equal("submesh:0", primitive.Name);
        Assert.All(primitive.Vertices, static vertex => Assert.InRange(vertex.Position.X, 0f, 2f));

        var other = Read(Objects.Files(0b01)).Document;
        var only = Assert.Single(other.Meshes[Root(other, Objects.Hidden).MeshIndex!.Value].Primitives);
        Assert.Equal("submesh:1", only.Name);
        Assert.All(only.Vertices, static vertex => Assert.InRange(vertex.Position.X, 10f, 12f));

        var none = Read(Objects.Files(0)).Document;
        Assert.Equal(["submesh:0", "submesh:1"],
            none.Meshes[Root(none, Objects.Hidden).MeshIndex!.Value].Primitives.Select(static p => p.Name));
    }

    /// <summary>
    ///     The crate binds its record's +0x34 texture (16 x 16): its material names an image, and the slot UV (16, 32) of
    ///     pool vertex 1 reads (16 / (16 x 16), 32 / (16 x 16)) = (0.0625, 0.125). The two-part mesh names no texture: it
    ///     shares the untextured material and keeps texel units, (1, 2) for that slot. Control: the texel-unit reading of the
    ///     textured crate would be (1, 2).
    /// </summary>
    [Fact]
    public void TheTexture_IsTheFirstTextureSlotAfterTheMesh()
    {
        var document = Read(Objects.Files()).Document;

        var crate = document.Meshes[Root(document, Objects.Crate).MeshIndex!.Value].Primitives[0];
        var material = document.Materials[crate.MaterialIndex!.Value];
        var image = document.Images[Assert.IsType<SceneTextureBinding>(material.Texture).ImageIndex];
        Assert.Equal(BosLevelSceneObjectTextures.Name(Objects.CrateTextureTag), image.Name);
        Assert.Equal(16, image.Source!.Descriptor.Width);
        Assert.Equal(16, image.Source.Descriptor.Height);
        Assert.Equal(SceneAlphaMode.Opaque, material.AlphaMode);
        var corner = Assert.Single(crate.Vertices, static vertex => vertex.Position == new Vector3(2f, 0f, 0f));
        Assert.Equal(new Vector2(0.0625f, 0.125f), corner.TexCoord);
        Assert.NotEqual(new Vector2(1f, 2f), corner.TexCoord);

        var plain = document.Meshes[Root(document, Objects.Hidden).MeshIndex!.Value].Primitives[0];
        Assert.Null(document.Materials[plain.MaterialIndex!.Value].Texture);
        Assert.Equal(new Vector2(1f, 2f),
            Assert.Single(plain.Vertices, static vertex => vertex.Position == new Vector3(2f, 0f, 0f)).TexCoord);
    }

    /// <summary>
    ///     Classes: the class-3 item with +0xC0 = 0 is placed by the class-1 rule (angle 0x4000: a half turn, so model
    ///     (2, 0, 0) lands at (7, 9, 9)); the item with +0xC0 = 2 is not drawn, with the reason; the S4 fixture's 24-byte
    ///     class-0 record is refused as too short for the fields; the class-12 debris set alone stays a marker only,
    ///     counted in the summary, which no longer lists class 0 among the marker-only classes.
    /// </summary>
    [Fact]
    public void TheDrawnClasses_ArePlacedAndOnlyDebrisStaysAMarker()
    {
        var document = Read(Objects.Files()).Document;

        AssertNear(new Vector3(7f, 9f, 9f), Placed(document, Objects.Item)(new Vector3(2f, 0f, 0f)));
        Assert.DoesNotContain(document.Nodes, static node => node.Name is "object:9" or "object:11" or "object:2");
        Assert.Contains("+0xC0 = 2", ObjectRow(document, Objects.LooseItem)[19]!.GetValue<string>(),
            StringComparison.Ordinal);
        Assert.Equal("RecordTooShort", ObjectRow(document, 2)[5]!.GetValue<string>());
        var summary = Diagnostic(document, BosLevelSceneObjectDiagnostics.Objects);
        Assert.StartsWith("5 of 8 placements of class 0, 1, 2, 3 and 13 records placed (class 1 4, class 3 1) " +
                          "through 2 object document(s)", summary, StringComparison.Ordinal);
        Assert.EndsWith("record placements that stay markers only: class 12 1 (debris sets: render function not traced)",
            summary, StringComparison.Ordinal);
        Assert.Contains(BosLevelSceneFormat.ObjectClassesRuleId,
            Diagnostic(document, BosLevelSceneObjectDiagnostics.Classes), StringComparison.Ordinal);
        Assert.DoesNotContain(document.Diagnostics, static row => row.Code == BosLevelSceneObjectDiagnostics.Actors);
    }

    /// <summary>
    ///     The rows, diagnostics and census: the objects row lists the 8 drawn-class placements (the S4 class-0 one
    ///     refused, the Tarp_4016 one carrying its anomaly), the documents row the 2 pairs; the scale, anomaly, texture and geometry diagnostics name their
    ///     rules; the census types the crate's record, mesh and texture sections and keeps the meshless record native.
    /// </summary>
    [Fact]
    public void RowsDiagnosticsAndCensus_DescribeTheObjects()
    {
        var result = Read(Objects.Files(), detail: ModelNativeDetail.Full);
        var document = result.Document;

        var objects = Row(document, BosLevelSceneObjectNativeState.ObjectsKind);
        Assert.Equal(8, objects["total"]!.GetValue<int>());
        Assert.Equal("Tarp_4016", ObjectRow(document, Objects.Tarp)[18]!.GetValue<string>());
        Assert.Equal(2, Row(document, BosLevelSceneObjectNativeState.DocumentsKind)["documents"]!.AsArray().Count);
        Assert.DoesNotContain(document.NativeStates, static row =>
            row.Kind.StartsWith("bmt.bos.level.object", StringComparison.Ordinal) && row.HasRawContent);
        Assert.Contains("2 x1", Diagnostic(document, BosLevelSceneObjectDiagnostics.Scale), StringComparison.Ordinal);
        Assert.Contains("Tarp_4016: 1 placement(s), 1 placed",
            Diagnostic(document, BosLevelSceneObjectDiagnostics.Anomalies), StringComparison.Ordinal);
        Assert.StartsWith("1 of 2 object document(s) textured",
            Diagnostic(document, BosLevelSceneObjectDiagnostics.Textures), StringComparison.Ordinal);
        Assert.Contains(BosLevelSceneFormat.ObjectUvRuleId,
            Diagnostic(document, BosLevelSceneObjectDiagnostics.Textures), StringComparison.Ordinal);
        Assert.StartsWith("2 kept object triangles",
            Diagnostic(document, BosLevelSceneObjectDiagnostics.Geometry), StringComparison.Ordinal);
        Assert.Contains("submesh(es) hidden", Diagnostic(document, BosLevelSceneObjectDiagnostics.Submeshes),
            StringComparison.Ordinal);

        var coverage = result.Coverage;
        Assert.Equal(ModelSourceCoverageKind.Typed, coverage.GetClassification("record:2").Kind);
        Assert.Equal(ModelSourceCoverageKind.NativeOnly, coverage.GetClassification("record:5").Kind);
        Assert.Equal(ModelSourceCoverageKind.NativeOnly, coverage.GetClassification("record:7").Kind);
        Assert.Equal(ModelSourceCoverageKind.Typed, coverage.GetClassification(
            string.Create(CultureInfo.InvariantCulture, $"object-mesh:0x{Objects.CrateMeshTag:X8}")).Kind);
        Assert.Equal(ModelSourceCoverageKind.Typed, coverage.GetClassification(
            string.Create(CultureInfo.InvariantCulture, $"object-texture:0x{Objects.CrateTextureTag:X8}")).Kind);
        var rules = BosLevelSceneFormat.Metadata.AdmissionRules.Select(static rule => rule.Id).ToList();
        Assert.Contains(BosLevelSceneFormat.ObjectMatrixRuleId, rules);
        Assert.Contains(BosLevelSceneFormat.ObjectScaleRuleId, rules);
        Assert.Contains(BosLevelSceneFormat.ObjectUvRuleId, rules);
    }

    /// <summary>
    ///     An inspection read builds the same object nodes and bindings and decodes no texture: the crate's image keeps its
    ///     section as its original and carries no derivation. Control: the conversion read's image carries the PNG.
    /// </summary>
    [Fact]
    public void Inspection_BuildsTheSameObjectsWithoutPixels()
    {
        var conversion = Read(Objects.Files()).Document;
        var inspection = Read(Objects.Files(), purpose: ModelReadPurpose.Inspection).Document;

        Assert.Equal(conversion.Nodes.Select(static n => n.Name), inspection.Nodes.Select(static n => n.Name));
        var name = BosLevelSceneObjectTextures.Name(Objects.CrateTextureTag);
        Assert.Null(Assert.Single(inspection.Images, image => image.Name == name).Source!.Derivation);
        Assert.NotNull(Assert.Single(conversion.Images, image => image.Name == name).Source!.Derivation!.Payload);
    }

    /// <summary>
    ///     The S4 level, whose only record placement keys its 24-byte class-0 record, gains no object node: the document
    ///     keeps the S4 document's 9 nodes, and since slice S9b the placement is one refused object outcome
    ///     (RecordTooShort) in the objects row, with no document, the summary and the refused-placement diagnostic, and no
    ///     actors diagnostic. Control: the object fixture composes object nodes.
    /// </summary>
    [Fact]
    public void TheS4Level_GainsNoObjectNodeAndRefusesItsShortActorRecord()
    {
        var plain = Read(BosLevelSceneFixture.Files()).Document;
        Assert.Equal(9, plain.Nodes.Count);
        Assert.DoesNotContain(plain.Nodes, static node => node.Name.StartsWith("object:", StringComparison.Ordinal));
        Assert.Equal(1, Row(plain, BosLevelSceneObjectNativeState.ObjectsKind)["total"]!.GetValue<int>());
        Assert.Equal("RecordTooShort", ObjectRow(plain, 2)[5]!.GetValue<string>());
        Assert.Empty(Row(plain, BosLevelSceneObjectNativeState.DocumentsKind)["documents"]!.AsArray());
        Assert.StartsWith("0 of 1 placements of class 0, 1, 2, 3 and 13 records placed",
            Diagnostic(plain, BosLevelSceneObjectDiagnostics.Objects), StringComparison.Ordinal);
        Assert.Contains("placement 2 (test_actor): record 1 is 24 bytes",
            Diagnostic(plain, BosLevelSceneObjectDiagnostics.Refused), StringComparison.Ordinal);
        Assert.DoesNotContain(plain.Diagnostics, static row => row.Code == BosLevelSceneObjectDiagnostics.Actors);

        var objects = Read(Objects.Files()).Document;
        Assert.Contains(objects.Nodes, static node => node.Name.StartsWith("object:", StringComparison.Ordinal));
        Assert.Contains(objects.NativeStates, static row => row.Kind == BosLevelSceneObjectNativeState.ObjectsKind);
        Assert.Contains(objects.Diagnostics, static row => row.Code == BosLevelSceneObjectDiagnostics.Objects);
    }

    /// <summary>
    ///     The matrix and the Xbox UV size directly: phi(0) is a quarter turn, phi(-0x4000) none, phi(0x4000) a half turn;
    ///     the transform's rows are s(cos, sin, 0), s(-sin, cos, 0), (0, 0, s) and p. The power-of-two size the Xbox loader
    ///     rounds to: 24 -> 32, 32 -> 32, 1 -> 1. ⛔ A negated angle would give phi(0x1000) = 3 pi / 8, not 5 pi / 8.
    /// </summary>
    [Fact]
    public void TheMatrixAndTheXboxTextureSize_FollowTheEngine()
    {
        Assert.Equal(Math.PI / 2, BosLevelSceneObjectMatrix.Phi(0), 12);
        Assert.Equal(0.0, BosLevelSceneObjectMatrix.Phi(-0x4000), 12);
        Assert.Equal(Math.PI, BosLevelSceneObjectMatrix.Phi(0x4000), 12);
        Assert.Equal(5 * Math.PI / 8, BosLevelSceneObjectMatrix.Phi(0x1000), 12);
        Assert.NotEqual(3 * Math.PI / 8, BosLevelSceneObjectMatrix.Phi(0x1000), 6);

        var m = BosLevelSceneObjectMatrix.Of(0, 2f, new Vector3(1f, 2f, 3f));
        AssertNear(new Vector3(1f, 4f, 3f), Vector3.Transform(Vector3.UnitX, m));
        AssertNear(new Vector3(-1f, 2f, 3f), Vector3.Transform(Vector3.UnitY, m));
        AssertNear(new Vector3(1f, 2f, 5f), Vector3.Transform(Vector3.UnitZ, m));

        Assert.Equal(32, BosLevelSceneObjectTextures.PowerOfTwo(24));
        Assert.Equal(32, BosLevelSceneObjectTextures.PowerOfTwo(32));
        Assert.Equal(1, BosLevelSceneObjectTextures.PowerOfTwo(1));
    }

    /// <summary>The composed transform of placement <paramref name="index" />'s object document, as a position mapper.</summary>
    private static Func<Vector3, Vector3> Placed(ModelDocument document, int index)
    {
        var matrix = World(document, RootIndex(document, index));
        return position => Vector3.Transform(position, matrix);
    }

    /// <summary>The object document root under placement <paramref name="index" />'s helper node.</summary>
    private static SceneNode Root(ModelDocument document, int index)
    {
        return document.Nodes[RootIndex(document, index)];
    }

    /// <summary>The node index of the object document root under placement <paramref name="index" />'s helper node.</summary>
    private static int RootIndex(ModelDocument document, int index)
    {
        var helper = Node(document, "object:" + index.ToString(CultureInfo.InvariantCulture));
        return Assert.Single(helper.Children);
    }

    /// <summary>The model positions of placement <paramref name="index" />'s mesh.</summary>
    private static List<Vector3> Positions(ModelDocument document, int index)
    {
        return document.Meshes[Root(document, index).MeshIndex!.Value].Primitives
            .SelectMany(static primitive => primitive.Vertices).Select(static vertex => vertex.Position).ToList();
    }

    /// <summary>A rival reading's world position: p + s Rz(2 pi units / 65536) v, written out here, not the production code.</summary>
    private static Vector3 Rival(int units, float scale, Vector3 position, Vector3 model)
    {
        var phi = 2.0 * Math.PI * units / 65536.0;
        var (sin, cos) = Math.SinCos(phi);
        return new Vector3((float)(position.X + scale * (cos * model.X - sin * model.Y)),
            (float)(position.Y + scale * (sin * model.X + cos * model.Y)), position.Z + scale * model.Z);
    }

    /// <summary>The objects row entry of placement <paramref name="index" />.</summary>
    private static JsonArray ObjectRow(ModelDocument document, int index)
    {
        return Row(document, BosLevelSceneObjectNativeState.ObjectsKind)["objects"]!.AsArray()
            .Select(static entry => entry!.AsArray())
            .Single(entry => entry[0]!.GetValue<int>() == index);
    }

    private static void AssertNear(Vector3 expected, Vector3 actual)
    {
        Assert.True(Vector3.Distance(expected, actual) <= Tolerance, $"expected {expected}, got {actual}");
    }
}
