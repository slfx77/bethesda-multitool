using System.Globalization;
using System.Numerics;
using System.Text.Json;
using BethesdaMultitool.Core.Modeling.Scene.Battlespire;
using BethesdaMultitool.Tests.Core.Modeling.Xngine;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Battlespire;

/// <summary>
///     Scene geometry, placement, source retention and pixel-free inspection with independent fixture values. Every
///     expected placement is worked out by hand from GAME.EXE's rule (RE-27, verified), never from the code under test:
///     a native mesh point n of an object with ANGS (X, Y, Z) and POSI P is drawn at R n + 256 P with
///     R = Rz(Z) Rx(X) Ry(-Y), 2,048 units per turn, in a frame the engine displays right-handed, so its proper document
///     image is Q (R n + 256 P) with Q = diag(1, -1, -1), the XnGine reader's half turn about X, and a placement is
///     [Q R Q | 256 Q P] with determinant +1.
/// </summary>
public sealed class Bs6SceneModelReaderTests
{
    /// <summary>
    ///     ANGS (512, 512, 0) under the readings the mixed-axes fixture must reject, each worked out on its own as
    ///     column-vector rows; the truth is [0,0,1; 1,0,0; 0,1,0].
    /// </summary>
    private static readonly (string Reading, double[] Matrix)[] MixedAxesControls =
    [
        ("committed S1: Ry(+Y) in the former frame F = diag(1, -1, 1)",
            [0, 0, 1, 0, -1, 0, 0, 0, 0, -1, 0, 0, 0, 0, 0, 1]),
        ("Y fixed in the F frame (the mirror image)", [0, 0, -1, 0, 1, 0, 0, 0, 0, -1, 0, 0, 0, 0, 0, 1]),
        ("Ry(+Y) in the Q frame", [0, 0, -1, 0, -1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 1]),
        ("Q R F: a reflection in the placement", [0, 0, -1, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 1]),
        ("all three angles negated", [0, 0, -1, 0, 1, 0, 0, 0, 0, -1, 0, 0, 0, 0, 0, 1]),
        ("X applied before Y", [0, 1, 0, 0, 0, 0, -1, 0, -1, 0, 0, 0, 0, 0, 0, 1]),
        ("360 units per turn",
            [-0.8829, 0, 0.4695, 0, 0.2204, -0.8829, 0.4145, 0, 0.4145, 0.4695, 0.7796, 0, 0, 0, 0, 1])
    ];

    /// <summary>
    ///     Repeated placements share one mesh while retaining different transforms and native identities. ANGS (512, 0, 0)
    ///     at POSI (3, 5, 7): R = Rx(90 degrees) = [1,0,0; 0,0,-1; 0,1,0], which commutes with Q, so Q R Q = R, and
    ///     256 Q P = (768, -1280, -1792); the unrotated (-2, 0, 11) lands at 256 Q P = (-512, 0, -2816). Rejects the
    ///     former F frame ([1,0,0; 0,0,1; 0,-1,0] at (768, -1280, 1792)) and option A's right factor Q R F
    ///     ([1,0,0; 0,0,1; 0,1,0], determinant -1).
    /// </summary>
    [Fact]
    public void RepeatedMesh_IsShared_AndQuarterTurnUsesWorldTranslationAndHalfTurnFrame()
    {
        var builder = new Bs6TestLevelBuilder();
        builder.AddMesh("same");
        builder.AddObject(12, 0, (3, 5, 7), (512, 0, 0));
        builder.AddObject(12, 0, (-2, 0, 11), (0, 0, 0));
        var document = Bs6SceneTestSupport.Read(builder.Build(), new Dictionary<string, byte[]>
        {
            ["same.3D"] = Bs6SceneTestSupport.Mesh(), ["WALL.BSI"] = Bs6SceneTestSupport.Sprite()
        });

        Assert.Single(document.Meshes);
        var roots = document.Nodes.Where(static node => node.Name.StartsWith("object:", StringComparison.Ordinal)).ToArray();
        Assert.Equal(2, roots.Length);
        Bs6SceneTestSupport.MatrixMatches(roots[0].LocalTransform,
            [1, 0, 0, 768, 0, 0, -1, -1280, 0, 1, 0, -1792, 0, 0, 0, 1]);
        Assert.Equal(1.0, Bs6SceneTestSupport.LinearDeterminant(roots[0].LocalTransform), 6);
        Assert.Equal(new Vector3(-512, 0, -2816), roots[1].LocalTransform.Translation);
        Assert.Equal(0, document.Nodes[Assert.Single(roots[0].Children)].MeshIndex);
        Assert.Equal(0, document.Nodes[Assert.Single(roots[1].Children)].MeshIndex);
        Assert.Equal(1.0 / 16384, document.Units!.MetersPerUnit);
    }

    /// <summary>
    ///     Two noncommuting quarter turns, ANGS (512, 512, 0): R = Rx(90) Ry(-90) = [0,0,-1; -1,0,0; 0,1,0], so
    ///     Q R Q = [0,0,1; 1,0,0; 0,1,0], determinant +1. Rejects every reading in <see cref="MixedAxesControls" />: the
    ///     committed S1, the Y-fixed mirror image, the raw Y sign, a reflection in the placement, negated angles, X/Y
    ///     reversal and a 360-unit turn.
    /// </summary>
    [Fact]
    public void MixedAxes_HaveIndependentlyWorkedOutOrder()
    {
        var builder = new Bs6TestLevelBuilder();
        builder.AddMesh("same");
        builder.AddObject(1, 0, (0, 0, 0), (512, 512, 0));
        var document = Bs6SceneTestSupport.Read(builder.Build(), new Dictionary<string, byte[]>
        {
            ["same.3D"] = Bs6SceneTestSupport.Mesh()
        });
        var root = Assert.Single(document.Nodes, static node => node.Name == "object:0");
        Bs6SceneTestSupport.MatrixMatches(root.LocalTransform,
            [0, 0, 1, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 1]);
        Assert.Equal(1.0, Bs6SceneTestSupport.LinearDeterminant(root.LocalTransform), 6);
        foreach (var (reading, control) in MixedAxesControls)
        {
            Assert.True(Bs6SceneTestSupport.MaxLaneDifference(root.LocalTransform, control) > 0.5,
                "the placement matches the rejected reading: " + reading);
        }
    }

    /// <summary>
    ///     A CHIRAL mesh (<see cref="Bs6SceneTestSupport.ChiralMesh" />) placed twice and followed point by point into the
    ///     scene: the document must be the engine's proper image, Q (R n + 256 P) for every native point n. ANGS
    ///     (512, 512, 1024) at (3, -5, 7) gives R = [0,0,1; 1,0,0; 0,1,0] and exact points; ANGS (100, 300, 700) at
    ///     (-11, 2, 13) takes the Y sign off the quarter turns. A mirror image cannot pass: it negates the signed volume
    ///     (-134,217,728, kept by every proper map) and, with the faces in their stored order, turns every triangle inward.
    ///     Rejects (distance of the worst point, both placements): the committed S1 over the former reader (3,727 and
    ///     6,963, volume negated), this S1 over the former reader (512 and 512, volume negated), the committed S1 over
    ///     the half-turn reader (3,727 and 6,661), option A's right factor Q R F (512 and 512, volume negated, all faces
    ///     inward), the Y-fixed F frame (3,620 and 7,433) and the raw Y sign (1,024 and 815).
    /// </summary>
    [Fact]
    public void ChiralMesh_IsTheEnginesProperImage_PointByPoint()
    {
        var builder = new Bs6TestLevelBuilder();
        builder.AddMesh("chiral");
        builder.AddObject(1, 0, (3, -5, 7), (512, 512, 1024)).AddObject(2, 0, (-11, 2, 13), (100, 300, 700));
        var document = Bs6SceneTestSupport.Read(builder.Build(), new Dictionary<string, byte[]>
        {
            ["chiral.3D"] = Bs6SceneTestSupport.ChiralMesh(), ["WALL.BSI"] = Bs6SceneTestSupport.Sprite()
        });

        Vector3[][] expected =
        [
            [new(768, 1280, -1792), new(768, 768, -1792), new(768, 1280, -768), new(1024, 1280, -1792)],
            [
                new(-2816, -512, -3328), new(-2881.9124f, -838.9744f, -3716.4422f),
                new(-1997.7373f, -1044.3383f, -3018.7459f), new(-2665.6578f, -366.7539f, -3475.7728f)
            ]
        ];
        Assert.Single(document.Meshes);
        for (var k = 0; k < expected.Length; k++)
        {
            var identity = "object:" + k.ToString(CultureInfo.InvariantCulture);
            var placed = Bs6SceneTestSupport.PlacedPoints(document, identity, 4);
            for (var point = 0; point < placed.Length; point++)
            {
                Assert.True(Vector3.Distance(expected[k][point], placed[point]) <= 0.01f,
                    $"{identity} point {point}: placed {placed[point]}, expected {expected[k][point]}");
            }

            var volume = Bs6SceneTestSupport.SignedVolume(placed);
            Assert.True(Math.Abs(volume / Bs6SceneTestSupport.ChiralSignedVolume - 1) <= 0.00001,
                $"{identity}: signed volume {volume:R}, native {Bs6SceneTestSupport.ChiralSignedVolume:R}");
            var root = Assert.Single(document.Nodes, node => node.Name == identity);
            Assert.Equal(1.0, Bs6SceneTestSupport.LinearDeterminant(root.LocalTransform), 5);
            var inside = (placed[0] + placed[1] + placed[2] + placed[3]) / 4f;
            Assert.Equal((4, 4), Bs6SceneTestSupport.OutwardTriangles(document, identity, inside));
        }
    }

    /// <summary>
    ///     Flat images stay header-only during info; conversion exercises the codec and retains the same billboard. The
    ///     flat at POSI (2, -3, 4) sits at 256 Q P = (512, 768, -1024), not at the former frame's (512, 768, 1024). Each
    ///     flat is drawn as GAME.EXE draws a BS6 FLAT (RE-28, verified): the 2 x 2 sprite at one world unit per texel is
    ///     centered on its position, (-256, 256) to (256, -256), where the former base anchor put it at (-256, 512) to
    ///     (256, 0); its billboard is the camera-plane aim locked about +Y (document frame, rigid, no roll,
    ///     ReverseEngineered) with no legacy presentation, where the former reading declared an Assumed CameraPosition aim
    ///     with an AxialY presentation; and its texture layout is GAME.EXE's
    ///     (<see cref="Bs6SceneTestSupport.FlatQuadLayout" />): u along +X, v down, both triangles counter-clockwise seen
    ///     from +Z, so a horizontally mirrored sprite or the opposite winding fails.
    /// </summary>
    [Fact]
    public void Flats_AreSharedCenteredCameraPlaneBillboards_AndInspectionDoesNotDecodePixels()
    {
        var builder = new Bs6TestLevelBuilder();
        builder.AddFlat(7, "torch", (2, -3, 4)).AddFlat(8, "torch", (8, -3, 4));
        var spy = new XnGineTextureTestSupport.SpyCodec();
        var companions = new Dictionary<string, byte[]> { ["TORCH.BSI"] = Bs6SceneTestSupport.Sprite() };
        var document = Bs6SceneTestSupport.Read(builder.Build(), companions, codec: spy);
        Assert.Equal(0, spy.Calls);
        Assert.Single(document.Meshes);
        Assert.Single(document.Images);
        Assert.Equal(2, document.Nodes.Count(static node => node.Billboard is not null));
        Assert.All(document.Nodes.Where(static node => node.Billboard is not null), static node =>
        {
            var billboard = node.Billboard!;
            Assert.Equal(SceneBillboardAim.CameraPlane, billboard.Aim);
            Assert.Equal(Vector3.UnitY, billboard.LockedAxis);
            Assert.Equal(SceneBillboardAxisFrame.Document, billboard.LockedAxisFrame);
            Assert.Null(billboard.Roll);
            Assert.Equal(SceneValueProvenance.ReverseEngineered, billboard.FacingProvenance);
            Assert.Null(node.Presentation);
        });
        var primitive = Assert.Single(document.Meshes[0].Primitives);
        Assert.Equal(new Vector3(-256, 256, 0), primitive.Vertices[0].Position);
        Assert.Equal(new Vector3(256, -256, 0), primitive.Vertices[2].Position);
        Bs6SceneTestSupport.FlatQuadLayout(primitive);
        Assert.Equal(new Vector3(512, 768, -1024),
            Assert.Single(document.Nodes, static node => node.Name == "flat:0").LocalTransform.Translation);
        Assert.Contains(document.Diagnostics,
            static diagnostic => diagnostic.Code == Bs6SceneDiagnostics.FlatPresentation);
        Assert.NotNull(document.Images[0].Source!.Original);
        Assert.Null(document.Images[0].Source!.StandardPayload);

        var converted = Bs6SceneTestSupport.Read(builder.Build(), companions, ModelReadPurpose.Conversion, spy);
        Assert.Equal(1, spy.BsiDecodes);
        Assert.Equal(1, spy.Encodes);
        Assert.NotNull(converted.Images[0].Source!.StandardPayload);
    }

    /// <summary>An out-of-range placement and native-only light survive with exact source values beside good geometry.</summary>
    [Fact]
    public void UnplacedObjectsAndLights_RemainNative_WithoutInventedGeometry()
    {
        var builder = new Bs6TestLevelBuilder();
        builder.AddMesh("same");
        builder.AddObject(3, 0, (1, 2, 3), (0, 0, 0)).AddObject(4, 99, (4, 5, 6), (7, 8, 9));
        builder.AddLight(5, (10, 11, 12), 42, 100);
        var document = Bs6SceneTestSupport.Read(builder.Build(), new Dictionary<string, byte[]>
        {
            ["same.3D"] = Bs6SceneTestSupport.Mesh()
        });
        Assert.Single(document.Nodes.Where(static node => node.Name.StartsWith("object:", StringComparison.Ordinal)));
        using var objects = JsonDocument.Parse(Assert.Single(document.NativeStates,
            static row => row.Kind == Bs6SceneNativeState.PlacementsKind).PayloadJson);
        var missing = objects.RootElement.GetProperty("placements")[1];
        Assert.Equal(99, missing.GetProperty("idfi").GetInt32());
        Assert.Equal(JsonValueKind.Null, missing.GetProperty("identity").ValueKind);
        using var lights = JsonDocument.Parse(Assert.Single(document.NativeStates,
            static row => row.Kind == Bs6SceneNativeState.LightsKind).PayloadJson);
        var light = lights.RootElement.GetProperty("lights")[0];
        Assert.Equal(42, light.GetProperty("brightness").GetInt32());
        Assert.Equal(100, light.GetProperty("radius").GetInt32());
        Assert.Contains(document.Diagnostics, static diagnostic => diagnostic.Code == Bs6SceneDiagnostics.PlacementOutOfRange);
    }
}
