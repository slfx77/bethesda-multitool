using System.Numerics;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Modeling.Scene;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Pins the native document preview's lowering (BoS level plan, slice S6) on a three-node +Z-up document: a
///     <c>body</c> triangle at height 0, a <c>lightbulb</c> in the default-off <c>scene.lights</c> set at height 8 and a
///     <c>ceiling</c> in the default-on <c>scene.ceilings</c> set at height 4; and its source-role lowering on a second,
///     +Y-up document (<see cref="RoleDocument" />).
/// </summary>
public sealed class NativeDocumentLoweringTests
{
    private const float Tolerance = 1e-5f;

    /// <summary>The lights set's one member, node 1.</summary>
    private static readonly int[] LightMembers = [1];

    /// <summary>The ceilings set's one member, node 2.</summary>
    private static readonly int[] CeilingMembers = [2];

    private static SceneSourceBasis ZUp { get; } = new(Vector3.UnitZ, Vector3.UnitY, SceneHandedness.RightHanded,
        provenance: SceneValueProvenance.Assumed, evidence: "test basis");

    /// <summary>
    ///     ⚑ The default-off lights set is not drawn and the default-on ceilings set is; the document declares no layer set
    ///     and no basis, and its bounds are the drawn triangles turned (x, y, z) to (x, z, -y): height 4 is the top.
    ///     ⛔ Control: the world view's policy alone (no viewer-hidden set) keeps the lightbulb's mesh, which would raise the
    ///     top to 8.
    /// </summary>
    [Fact]
    public void DefaultOffSetsAreHiddenAndZUpIsTurnedUpright()
    {
        var source = Document(ZUp);

        var result = NativeDocumentLowering.Lower(source, "fixture.scene", TestContext.Current.CancellationToken);

        Assert.Empty(result.Document.LayerSets);
        Assert.Null(result.Document.SourceBasis);
        Assert.Equal(["scene.lights"], result.HiddenLayerSets);
        Assert.Equal((1, 2, 2L), (result.HiddenNodes, result.DrawnNodes, result.Triangles));
        var lightbulb = Assert.Single(result.Document.Nodes, static node => node.Name == "lightbulb");
        Assert.Null(lightbulb.MeshIndex);
        Assert.NotNull(Assert.Single(result.Document.Nodes, static node => node.Name == "ceiling").MeshIndex);
        AssertClose(new Vector3(0, 0, -1), result.Bounds.Minimum);
        AssertClose(new Vector3(1, 4, 0), result.Bounds.Maximum);

        var policy = WorldSceneLayerLowering.Lower(source, cancellationToken: TestContext.Current.CancellationToken);
        Assert.NotNull(Assert.Single(policy.Document.Nodes, static node => node.Name == "lightbulb").MeshIndex);
    }

    /// <summary>
    ///     ⚑ The presenter's pose stage admits the lowered document. ⛔ Control: it refuses the source, which still declares
    ///     its layer sets and its +Z-up basis.
    /// </summary>
    [Fact]
    public void ThePresentersPoseStageAdmitsTheLoweredDocumentOnly()
    {
        var source = Document(ZUp);
        var result = NativeDocumentLowering.Lower(source, "fixture.scene", TestContext.Current.CancellationToken);

        _ = new ScenePoseEvaluator(result.Document, TestContext.Current.CancellationToken);
        Assert.Throws<InvalidDataException>(() => new ScenePoseEvaluator(source, TestContext.Current.CancellationToken));
    }

    /// <summary>
    ///     ⚑ The up rotation is the writer's exact cardinal turn: +Z up maps +Z to +Y and +Y to -Z; -Y up turns half about
    ///     the forward axis; +X up maps +X to +Y; +Y up and an unknown basis (no up and forward pair) are left as they are.
    ///     Every turn is a rotation (determinant 1), never a reflection.
    /// </summary>
    [Fact]
    public void UpRotationIsTheWritersCardinalTurn()
    {
        var zUp = NativeDocumentLowering.UpRotation(ZUp);
        AssertClose(Vector3.UnitY, Vector3.Transform(Vector3.UnitZ, zUp));
        AssertClose(-Vector3.UnitZ, Vector3.Transform(Vector3.UnitY, zUp));
        AssertClose(Vector3.UnitX, Vector3.Transform(Vector3.UnitX, zUp));

        var downUp = NativeDocumentLowering.UpRotation(new SceneSourceBasis(-Vector3.UnitY, Vector3.UnitZ,
            SceneHandedness.RightHanded));
        AssertClose(Vector3.UnitY, Vector3.Transform(-Vector3.UnitY, downUp));
        AssertClose(Vector3.UnitZ, Vector3.Transform(Vector3.UnitZ, downUp));

        var xUp = NativeDocumentLowering.UpRotation(new SceneSourceBasis(Vector3.UnitX, Vector3.UnitZ,
            SceneHandedness.RightHanded));
        AssertClose(Vector3.UnitY, Vector3.Transform(Vector3.UnitX, xUp));

        foreach (var rotation in new[] { zUp, downUp, xUp })
        {
            Assert.Equal(1f, rotation.GetDeterminant(), Tolerance);
        }

        Assert.Equal(Matrix4x4.Identity, NativeDocumentLowering.UpRotation(new SceneSourceBasis(Vector3.UnitY,
            Vector3.UnitZ, SceneHandedness.RightHanded)));
        Assert.Equal(Matrix4x4.Identity, NativeDocumentLowering.UpRotation(SceneSourceBasis.Unknown));
        Assert.Equal(Matrix4x4.Identity, NativeDocumentLowering.UpRotation(null));
    }

    /// <summary>⚑ The preview does not reflect: a left-handed basis is refused.</summary>
    [Fact]
    public void ALeftHandedBasisIsRefused()
    {
        Assert.Throws<NotSupportedException>(() => NativeDocumentLowering.UpRotation(
            new SceneSourceBasis(Vector3.UnitZ, Vector3.UnitY, SceneHandedness.LeftHanded)));
    }

    /// <summary>
    ///     ⚑ A declared unit factor other than one (the BoS level reader's Assumed inch since 2026-10-14) is presented one
    ///     source unit per unit, as a factor of one is: the composed document declares the factor-one fallback, the
    ///     presenter's pose stage admits it, and the bounds are the source's turned upright, unscaled (the camera frames
    ///     them, so a scale would change nothing it shows). ⛔ Controls: the factor applied would halve the top (2, not 4),
    ///     and the same composed document declaring the source's 0.5 is refused by the pose stage, which is why the
    ///     preview declares the fallback; a factor of one keeps its own declaration.
    /// </summary>
    [Fact]
    public void ForeignUnitsArePresentedOneSourceUnitPerUnit()
    {
        var token = TestContext.Current.CancellationToken;

        var result = NativeDocumentLowering.Lower(Document(ZUp, 0.5), "fixture.scene", token);

        var presented = result.Document.Units!;
        Assert.Equal(1d, presented.MetersPerUnit);
        Assert.Equal(SceneValueProvenance.Unknown, presented.Provenance);
        AssertClose(new Vector3(0, 0, -1), result.Bounds.Minimum);
        AssertClose(new Vector3(1, 4, 0), result.Bounds.Maximum);
        _ = new ScenePoseEvaluator(result.Document, token);

        // ⛔ Controls: the halved top, the source's factor declared, and a factor of one kept as declared.
        Assert.True(MathF.Abs(result.Bounds.Maximum.Y - 2f) > Tolerance);
        var doc = result.Document;
        var declared = new ModelDocument(doc.SourceFormat, doc.Name, doc.Scenes, doc.Nodes, doc.Meshes, doc.Materials,
            doc.Images, doc.Samplers, doc.Animations, doc.DefaultSceneIndex, doc.SourceIdentity, doc.ExtrasJson, doc.Skins,
            doc.Diagnostics, new SceneUnits(0.5, SceneValueProvenance.Assumed, "test units"), doc.SourceBasis,
            doc.NativeStates, doc.LayerSets, doc.Palettes, doc.Cameras);
        Assert.Throws<InvalidDataException>(() => new ScenePoseEvaluator(declared, token));
        var unit = new SceneUnits(1d, SceneValueProvenance.Assumed, "test units");
        Assert.Same(unit, NativeDocumentLowering.PresentedUnits(unit));
    }

    /// <summary>
    ///     ⚑ Source node roles are lowered by the GLB writer's draw rule, so the presenter's pose stage admits the document: a
    ///     joint keeps its triangle; a marker (as a BoS placement is) loses its own triangle at height 8 but stays visible, and
    ///     its child's triangle at height 4 is drawn; every node declares at most the transform role. ⛔ Controls: the pose
    ///     stage refuses the source for its roles alone (it declares no layer set and no basis), and keeping the marker's
    ///     triangle would raise the top from 5 to 9 and draw three nodes.
    /// </summary>
    [Fact]
    public void SourceRolesAreLoweredByTheWritersDrawRule()
    {
        var source = RoleDocument();

        var result = NativeDocumentLowering.Lower(source, "fixture.scene", TestContext.Current.CancellationToken);

        Assert.All(result.Document.Nodes,
            static node => Assert.True(node.Role is null or SceneNodeRole.Transform, node.Name));
        var marker = Assert.Single(result.Document.Nodes, static node => node.Name == "marker");
        Assert.Null(marker.MeshIndex);
        Assert.True(marker.Visible);
        Assert.NotNull(Assert.Single(result.Document.Nodes, static node => node.Name == "joint").MeshIndex);
        Assert.NotNull(Assert.Single(result.Document.Nodes, static node => node.Name == "child").MeshIndex);
        Assert.Equal((0, 2, 2L), (result.HiddenNodes, result.DrawnNodes, result.Triangles));
        AssertClose(Vector3.Zero, result.Bounds.Minimum);
        AssertClose(new Vector3(1, 5, 2), result.Bounds.Maximum);
        _ = new ScenePoseEvaluator(result.Document, TestContext.Current.CancellationToken);

        var refusal = Assert.Throws<InvalidDataException>(() =>
            new ScenePoseEvaluator(source, TestContext.Current.CancellationToken));
        Assert.Contains("source-role", refusal.Message, StringComparison.Ordinal);
    }

    /// <summary>The three-node fixture (see the type remarks).</summary>
    private static ModelDocument Document(SceneSourceBasis? basis, double metersPerUnit = 1d)
    {
        var vertices = new[]
        {
            new SceneVertex(Vector3.Zero, Vector3.UnitZ, Vector4.One, Vector2.Zero),
            new SceneVertex(Vector3.UnitX, Vector3.UnitZ, Vector4.One, Vector2.UnitX),
            new SceneVertex(Vector3.UnitY, Vector3.UnitZ, Vector4.One, Vector2.UnitY)
        };
        var mesh = new SceneMesh("tri", [new ScenePrimitive("tri", vertices, [0, 1, 2], materialIndex: 0)]);
        var material = new SceneMaterial("plain", Vector4.One, doubleSided: true, unlit: false);
        var nodes = new List<SceneNode>
        {
            new("body", Matrix4x4.Identity, meshIndex: 0),
            new("lightbulb", Matrix4x4.CreateTranslation(0f, 0f, 8f), meshIndex: 0),
            new("ceiling", Matrix4x4.CreateTranslation(0f, 0f, 4f), meshIndex: 0)
        };
        var layers = SceneLayerKinds.CreateLayerSets(kind => kind switch
        {
            SceneLayerKinds.Lights => LightMembers,
            SceneLayerKinds.Ceilings => CeilingMembers,
            _ => Array.Empty<int>()
        });
        return new ModelDocument("test.native-lowering", "fixture",
            [new SceneDefinition("fixture", Enumerable.Range(0, nodes.Count))], nodes, [mesh],
            materials: [material], units: new SceneUnits(metersPerUnit, SceneValueProvenance.Assumed, "test units"),
            sourceBasis: basis, layerSets: layers);
    }

    /// <summary>
    ///     A +Y-up document with no layer set and no basis: a <c>joint</c> triangle at the origin, a <c>marker</c> triangle at
    ///     height 8 and, under the marker, a <c>child</c> triangle at height 4 and depth 2.
    /// </summary>
    private static ModelDocument RoleDocument()
    {
        var vertices = new[]
        {
            new SceneVertex(Vector3.Zero, Vector3.UnitZ, Vector4.One, Vector2.Zero),
            new SceneVertex(Vector3.UnitX, Vector3.UnitZ, Vector4.One, Vector2.UnitX),
            new SceneVertex(Vector3.UnitY, Vector3.UnitZ, Vector4.One, Vector2.UnitY)
        };
        var mesh = new SceneMesh("tri", [new ScenePrimitive("tri", vertices, [0, 1, 2], materialIndex: 0)]);
        var material = new SceneMaterial("plain", Vector4.One, doubleSided: true, unlit: false);
        var nodes = new List<SceneNode>
        {
            new("joint", Matrix4x4.Identity, meshIndex: 0) { Role = SceneNodeRole.Joint },
            new("marker", Matrix4x4.CreateTranslation(0f, 8f, 0f), [2], meshIndex: 0) { Role = SceneNodeRole.Marker },
            new("child", Matrix4x4.CreateTranslation(0f, -4f, 2f), meshIndex: 0)
        };
        return new ModelDocument("test.native-lowering", "roles", [new SceneDefinition("roles", [0, 1])], nodes, [mesh],
            materials: [material], units: new SceneUnits(1d, SceneValueProvenance.Assumed, "test units"));
    }

    private static void AssertClose(Vector3 expected, Vector3 actual)
    {
        Assert.True(Vector3.Distance(expected, actual) <= Tolerance, $"expected {expected}, got {actual}");
    }
}
