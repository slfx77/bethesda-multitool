using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Modeling.Nif;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Nif.NifModelCameraFixtures;
using static BethesdaMultitool.Tests.Core.Modeling.Nif.NifModelTestSupport;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>
///     Cut 2, NiCamera through the reader (<see cref="NifModelCameraReader" />): the camera frame against the engine's
///     camera vectors (computed here from the stored floats alone, after TestOutput/cut2-nif-cameras-20261002/re/read-a.md
///     and read-b.md: view direction, up and right are columns 0, 1 and 2 of the world rotation), the lens against the
///     engine's projection, every stored field in the native row, the refusals, the dropped lens shift and the
///     field-of-view controller. Every test carries a control that fails.
/// </summary>
public sealed class NifModelCameraReaderTests
{
    /// <summary>The largest component difference a float32 quaternion and a float32 node chain leave in a unit axis.</summary>
    private const double AxisTolerance = 1e-6;

    /// <summary>
    ///     The exporter's camera basis (602 of 627 retail cameras) becomes the identity local rotation after the basis change,
    ///     on every cut-1a key in both byte orders, and the camera is Typed. Control: the stored rotation itself, which a
    ///     reader that skipped P would carry, is a quarter turn away from the identity.
    /// </summary>
    [Theory]
    [InlineData(false, 21u)]
    [InlineData(false, 34u)]
    [InlineData(true, 14u)]
    [InlineData(true, 26u)]
    [InlineData(true, 32u)]
    [InlineData(true, 34u)]
    public void ExporterBasis_BecomesTheIdentityLocalFrame(bool bigEndian, uint bs)
    {
        var result = Read(CameraFile(new NifTestCameraBlock(), bigEndian: bigEndian, bs: bs));
        var document = result.Document;
        SceneValidation.ValidateStructure(document);

        var camera = Assert.Single(document.Cameras);
        Assert.NotNull(camera.Perspective);
        var node = document.Nodes[1];
        Assert.Equal(0, node.CameraIndex);
        var trs = Assert.IsType<SceneTrs>(node.LocalTrs);
        Assert.True(Angle(trs.Rotation) <= 1e-7, $"rotation {trs.Rotation} is not the identity");
        Assert.Equal(Matrix4x4.Identity, node.LocalTransform);
        Assert.Equal(ModelSourceCoverageKind.Typed, result.Coverage.GetClassification("block:1").Kind);

        var authored = NifModelTransform.Resolve(Vector3.Zero, NifTestCameraBlock.ExporterBasis, 1f);
        Assert.True(Math.Abs(Angle(authored.Trs!.Value.Rotation) - Math.PI / 2) <= 1e-6,
            $"control: the stored rotation is {Angle(authored.Trs.Value.Rotation)} rad from the identity, not a quarter turn");
    }

    /// <summary>
    ///     The pin: a camera with a frame that is not the exporter basis, under a parent that is not the identity, looks
    ///     along the engine's view direction with the engine's up and right once converted: the document camera's -Z, +Y
    ///     and +X in world space equal columns 0, 1 and 2 of the stored rotations composed in double. Control: the same
    ///     document with the camera node's authored matrix restored (a reader that skipped P) misses the view direction.
    /// </summary>
    [Theory]
    [InlineData(0, false)]
    [InlineData(0, true)]
    [InlineData(1, false)]
    [InlineData(1, true)]
    public void CameraFrame_LandsTheGltfAxesOnTheEngineVectors(int frame, bool rootTurned)
    {
        var rotation = frame == 0 ? GeneralRotation : YForwardBasis;
        var root = rootTurned ? QuarterTurnAboutZ : null;
        var document = Read(CameraFile(new NifTestCameraBlock { Rotation = rotation, Translation = (1f, 2f, 3f) }, root))
            .Document;
        SceneValidation.ValidateStructure(document);
        var engine = EngineVectors(root, rotation);

        var axes = DocumentAxes(document, 1);
        Assert.True(Deviation(engine.Direction, axes.Forward) <= AxisTolerance,
            $"-Z {axes.Forward} vs the engine direction {engine.Direction}");
        Assert.True(Deviation(engine.Up, axes.Up) <= AxisTolerance, $"+Y {axes.Up} vs the engine up {engine.Up}");
        Assert.True(Deviation(engine.Right, axes.Right) <= AxisTolerance,
            $"+X {axes.Right} vs the engine right {engine.Right}");

        var authored = NifModelTransform.Resolve(new Vector3(1f, 2f, 3f), rotation, 1f).Matrix;
        var skipped = DocumentAxes(document, 1, index => index == 1 ? authored : document.Nodes[index].LocalTransform);
        Assert.True(Deviation(engine.Direction, skipped.Forward) > 0.5,
            $"control: without P the camera's -Z {skipped.Forward} still matches {engine.Direction}");
    }

    /// <summary>
    ///     The lens follows the engine's projection (NiDX9Renderer::Do_SetCameraData: _11 = 2/(R-L), _22 = 2/(T-B), the
    ///     extents at unit distance): the glTF projection scales 1/(aspect tan(yfov/2)) and 1/tan(yfov/2) equal them, near
    ///     and far are the stored distances, also when Near is 2. Control: the near-plane reading of the extents (scale
    ///     N/T) misses the engine's scale on the Near 2 camera.
    /// </summary>
    [Theory]
    [InlineData(1f)]
    [InlineData(2f)]
    public void Perspective_LensFollowsTheEngineProjection(float near)
    {
        var frustum = NifTestCameraBlock.VatsFrustum.ToArray();
        frustum[4] = near;
        var document = Read(CameraFile(new NifTestCameraBlock { Frustum = frustum })).Document;
        var lens = Assert.IsType<ScenePerspectiveCamera>(Assert.Single(document.Cameras).Perspective);
        double left = frustum[0], right = frustum[1], top = frustum[2], bottom = frustum[3];

        var tangent = Math.Tan(lens.VerticalFieldOfViewRadians / 2);
        var aspect = Assert.IsType<double>(lens.AspectRatio);
        Assert.True(Math.Abs(1 / tangent - 2 / (top - bottom)) <= 1e-12 * (2 / (top - bottom)));
        Assert.True(Math.Abs(1 / (aspect * tangent) - 2 / (right - left)) <= 1e-12 * (2 / (right - left)));
        Assert.Equal((double)near, lens.NearPlane);
        Assert.Equal(5000d, lens.FarPlane);
        Assert.Null(Assert.Single(document.Cameras).Orthographic);

        var nearPlaneScale = near / ((top - bottom) / 2);
        if (near != 1f)
        {
            Assert.True(Math.Abs(nearPlaneScale - 2 / (top - bottom)) > 0.5,
                "control: the near-plane reading agrees with the engine, so the case cannot discriminate");
        }
    }

    /// <summary>
    ///     A non-zero orthographic byte (the engine tests it against zero) maps to the orthographic lens, xmag = (R-L)/2,
    ///     ymag = (T-B)/2, with the stored near and far, and no perspective lens. Control: byte 0 gives a perspective lens.
    /// </summary>
    [Theory]
    [InlineData((byte)1)]
    [InlineData((byte)2)]
    public void Orthographic_MapsToTheOrthographicLens(byte orthographic)
    {
        float[] frustum = [-40f, 60f, 25f, -15f, 0f, 1000f];
        var document = Read(CameraFile(new NifTestCameraBlock { Frustum = frustum, Orthographic = orthographic })).Document;
        SceneValidation.ValidateStructure(document);
        var camera = Assert.Single(document.Cameras);
        Assert.Null(camera.Perspective);
        var lens = Assert.IsType<SceneOrthographicCamera>(camera.Orthographic);
        Assert.Equal(50d, lens.XMagnitude);
        Assert.Equal(20d, lens.YMagnitude);
        Assert.Equal(0d, lens.NearPlane);
        Assert.Equal(1000d, lens.FarPlane);
        Assert.Equal(orthographic, (byte)CameraRow(document, 0)["orthographicByte"]!.GetValue<int>());

        var control = Read(CameraFile(new NifTestCameraBlock { Frustum = [-0.5f, 0.5f, 0.375f, -0.375f, 1f, 1000f] }))
            .Document;
        Assert.NotNull(Assert.Single(control.Cameras).Perspective);
        Assert.Null(control.Cameras[0].Orthographic);
    }

    /// <summary>
    ///     A mutated frustum field changes both the native row and the lens: Top raised from the VATS value to 0.75 moves
    ///     the row's stored top to exactly that float and the vertical field of view to 2 atan(0.75). Control: the
    ///     unmutated file's row and lens differ from the mutated ones.
    /// </summary>
    [Fact]
    public void MutatedFrustumField_ChangesTheRowAndTheLens()
    {
        var mutated = NifTestCameraBlock.VatsFrustum.ToArray();
        mutated[2] = 0.75f;
        mutated[3] = -0.75f;
        var original = Read(CameraFile(new NifTestCameraBlock())).Document;
        var changed = Read(CameraFile(new NifTestCameraBlock { Frustum = mutated })).Document;

        var row = CameraRow(changed, 0);
        Assert.Equal(BitConverter.SingleToUInt32Bits(0.75f),
            BitConverter.SingleToUInt32Bits((float)row["frustum"]!["top"]!.GetValue<double>()));
        Assert.Equal(2 * Math.Atan(0.75), changed.Cameras[0].Perspective!.VerticalFieldOfViewRadians);

        var before = CameraRow(original, 0);
        Assert.NotEqual(before["frustum"]!["top"]!.GetValue<double>(), row["frustum"]!["top"]!.GetValue<double>());
        Assert.NotEqual(original.Cameras[0].Perspective!.VerticalFieldOfViewRadians,
            changed.Cameras[0].Perspective!.VerticalFieldOfViewRadians);
        Assert.Equal(BitConverter.SingleToUInt32Bits(NifTestCameraBlock.VatsFrustum[2]),
            BitConverter.SingleToUInt32Bits((float)before["frustum"]!["top"]!.GetValue<double>()));
    }

    /// <summary>
    ///     An off-center frustum keeps its extents (tan(yfov/2) = (T-B)/2, aspect (R-L)/(T-B)) and reports the dropped
    ///     shift ((R+L)/(R-L), (T+B)/(T-B)) = (0.5, 0.25) in a lens-shift diagnostic and the row. Control: the symmetric
    ///     camera has no such diagnostic and a zero shift.
    /// </summary>
    [Fact]
    public void AsymmetricFrustum_ReportsTheDroppedShift()
    {
        var document = Read(CameraFile(new NifTestCameraBlock { Frustum = [-0.2f, 0.6f, 0.5f, -0.3f, 1f, 100f] }))
            .Document;
        SceneValidation.ValidateStructure(document);
        var lens = document.Cameras[0].Perspective!;
        Assert.True(Math.Abs(Math.Tan(lens.VerticalFieldOfViewRadians / 2) -
                             ((double)0.5f - -0.3f) / 2) <= 1e-15);
        Assert.Equal(((double)0.6f - -0.2f) / ((double)0.5f - -0.3f), lens.AspectRatio);
        var shift = Assert.Single(document.Diagnostics, d => d.Code == NifModelCameraReader.LensShiftDiagnostic);
        var expectedX = ((double)0.6f + -0.2f) / ((double)0.6f - -0.2f);
        var expectedY = ((double)0.5f + -0.3f) / ((double)0.5f - -0.3f);
        Assert.Contains(expectedX.ToString("R", CultureInfo.InvariantCulture),
            DiagnosticText(shift), StringComparison.Ordinal);
        Assert.Contains("Degraded", DiagnosticText(shift), StringComparison.Ordinal);
        var row = CameraRow(document, 0)["lens"]!;
        Assert.False(row["symmetric"]!.GetValue<bool>());
        Assert.Equal(expectedX, row["shift"]![0]!.GetValue<double>());
        Assert.Equal(expectedY, row["shift"]![1]!.GetValue<double>());
        Assert.True(Math.Abs(expectedX - 0.5) <= 1e-7 && Math.Abs(expectedY - 0.25) <= 1e-7);

        var control = Read(CameraFile(new NifTestCameraBlock())).Document;
        Assert.DoesNotContain(control.Diagnostics, d => d.Code == NifModelCameraReader.LensShiftDiagnostic);
        Assert.True(CameraRow(control, 0)["lens"]!["symmetric"]!.GetValue<bool>());
        Assert.Equal(0d, CameraRow(control, 0)["lens"]!["shift"]![0]!.GetValue<double>());
    }

    /// <summary>
    ///     A non-zero screen-polygon or screen-texture count (each followed by its link IDs, as the engine reads them) is
    ///     refused: no camera, the block NativeOnly with the screen reason, a refusal diagnostic naming the count, the node
    ///     still placed with no camera index. Control: the same file with zero counts types the camera.
    /// </summary>
    [Theory]
    [InlineData(1, 0)]
    [InlineData(0, 2)]
    public void NonZeroScreenCount_IsRefused(int polygons, int textures)
    {
        var refused = new NifTestCameraBlock
        {
            ScreenPolygons = Enumerable.Repeat(-1, polygons).ToArray(),
            ScreenTextures = Enumerable.Repeat(-1, textures).ToArray()
        };
        var result = Read(CameraFile(refused));
        var document = result.Document;
        SceneValidation.ValidateStructure(document);

        Assert.Empty(document.Cameras);
        Assert.Null(document.Nodes[1].CameraIndex);
        Assert.Empty(Rows(document, NifModelCameraReader.Kind));
        var row = result.Coverage.GetClassification("block:1");
        Assert.Equal(ModelSourceCoverageKind.NativeOnly, row.Kind);
        Assert.Equal(NifModelCoverage.CameraScreenLinksReason, row.Reason);
        var diagnostic = Assert.Single(document.Diagnostics, d => d.Code == NifModelCameraReader.RefusedDiagnostic);
        Assert.Contains(polygons != 0 ? $"Num Screen Polygons is {polygons}" : $"Num Screen Textures is {textures}",
            DiagnosticText(diagnostic), StringComparison.Ordinal);

        var control = Read(CameraFile(new NifTestCameraBlock()));
        Assert.Single(control.Document.Cameras);
        Assert.Equal(ModelSourceCoverageKind.Typed, control.Coverage.GetClassification("block:1").Kind);
    }

    /// <summary>
    ///     A camera whose node rotation a clip drives (an NiTransformController with rotation keys) is refused with the
    ///     animated-frame reason. Control: a controller that drives only the translation (rotation and scale #INV_FLT#, so
    ///     the rotation track is NotDriven) leaves the camera typed beside its clip.
    /// </summary>
    [Fact]
    public void RotationDrivenCamera_IsRefused()
    {
        var result = Read(WithTransformController(new NifTestCameraBlock(), true));
        Assert.Empty(result.Document.Cameras);
        Assert.Equal(NifModelCoverage.CameraAnimatedFrameReason, result.Coverage.GetClassification("block:1").Reason);
        Assert.Contains(result.Document.Animations.SelectMany(clip => clip.TransformTracks),
            track => track.NodeIndex == 1 && track.Property == SceneTransformProperty.Rotation);

        var control = Read(WithTransformController(new NifTestCameraBlock(), false));
        SceneValidation.ValidateStructure(control.Document);
        Assert.Single(control.Document.Cameras);
        Assert.Equal(ModelSourceCoverageKind.Typed, control.Coverage.GetClassification("block:1").Kind);
        Assert.Contains(control.Document.Animations.SelectMany(clip => clip.TransformTracks),
            track => track.NodeIndex == 1 && track.Property == SceneTransformProperty.Translation &&
                     track.State == SceneAnimationChannelState.Keyed);
    }

    /// <summary>
    ///     Every stored camera field reaches the camera row bit for bit (camera flags, the six frustum floats, the
    ///     orthographic byte, the viewport, LOD Adjust, the Scene link, both counts), and the fields without a counterpart
    ///     are reported once (Metadata). Control: the default camera reports none of them.
    /// </summary>
    [Fact]
    public void StoredFields_ReachTheCameraRow()
    {
        float[] frustum = [-0.61f, 0.63f, 0.47f, -0.45f, 2.5f, 7000f];
        float[] viewport = [0.25f, 0.75f, 0.9f, 0.1f];
        var camera = new NifTestCameraBlock
        {
            CameraFlags = 7, Frustum = frustum, Viewport = viewport, LodAdjust = 2.5f, Scene = 0
        };
        var document = Read(CameraFile(camera, name: "Camera01")).Document;
        SceneValidation.ValidateStructure(document);
        var row = CameraRow(document, 0);

        Assert.Equal(0, row["camera"]!.GetValue<int>());
        Assert.Equal(1, row["block"]!.GetValue<int>());
        Assert.Equal("Camera01", row["name"]!.GetValue<string>());
        Assert.Equal("Camera01", document.Cameras[0].Name);
        Assert.Equal(7, row["cameraFlags"]!.GetValue<int>());
        string[] frustumNames = ["left", "right", "top", "bottom", "near", "far"];
        for (var i = 0; i < 6; i++)
        {
            Assert.Equal(BitConverter.SingleToUInt32Bits(frustum[i]),
                BitConverter.SingleToUInt32Bits((float)row["frustum"]![frustumNames[i]]!.GetValue<double>()));
        }

        string[] viewportNames = ["left", "right", "top", "bottom"];
        for (var i = 0; i < 4; i++)
        {
            Assert.Equal(BitConverter.SingleToUInt32Bits(viewport[i]),
                BitConverter.SingleToUInt32Bits((float)row["viewport"]![viewportNames[i]]!.GetValue<double>()));
        }

        Assert.Equal(2.5f, (float)row["lodAdjust"]!.GetValue<double>());
        Assert.Equal(0, row["scene"]!.GetValue<int>());
        Assert.Equal(0, row["numScreenPolygons"]!.GetValue<int>());
        Assert.Equal(0, row["numScreenTextures"]!.GetValue<int>());
        Assert.Equal(0, row["orthographicByte"]!.GetValue<int>());
        Assert.Equal([1], row["occurrences"]!.AsArray().Select(n => n!.GetValue<int>()));
        var native = Assert.Single(document.Diagnostics, d => d.Code == NifModelCameraReader.NativeFieldsDiagnostic);
        Assert.Contains("viewport", DiagnosticText(native), StringComparison.Ordinal);
        Assert.Contains("LOD Adjust 2.5", DiagnosticText(native), StringComparison.Ordinal);
        Assert.Contains("Scene link to block 0", DiagnosticText(native), StringComparison.Ordinal);

        var control = Read(CameraFile(new NifTestCameraBlock())).Document;
        Assert.DoesNotContain(control.Diagnostics, d => d.Code == NifModelCameraReader.NativeFieldsDiagnostic);
    }

    /// <summary>
    ///     The camera node declares the basis change as its rest-pose provenance (ReverseEngineered, not invented, the
    ///     engine citations, located at the NiCamera block). Control: the root node, which carries no camera, declares none.
    /// </summary>
    [Fact]
    public void CameraNode_DeclaresTheBasisChange()
    {
        var document = Read(CameraFile(new NifTestCameraBlock())).Document;
        var provenance = Assert.IsType<SceneRestPoseProvenance>(document.Nodes[1].RestPoseProvenance);
        Assert.Equal(SceneValueProvenance.ReverseEngineered, provenance.Provenance);
        Assert.False(provenance.IsInvented);
        Assert.Contains("0xA71920", provenance.Evidence, StringComparison.Ordinal);
        Assert.Contains("0xA70BA0", provenance.Evidence, StringComparison.Ordinal);
        Assert.Equal("block:1", provenance.Source!.ElementIdentity);
        Assert.Equal(SceneNodeRole.Helper, document.Nodes[1].Role);

        Assert.Null(document.Nodes[0].RestPoseProvenance);
        Assert.Null(document.Nodes[0].CameraIndex);
    }

    /// <summary>
    ///     A camera that is also a footer root (as <c>vatscameras/stationary.nif</c> lists it) is one camera placed by both
    ///     occurrences, each with the converted frame. Control: the file without the second root has one occurrence.
    /// </summary>
    [Fact]
    public void CameraAlsoAFooterRoot_PlacesOneCameraOnBothOccurrences()
    {
        var document = Read(CameraFile(new NifTestCameraBlock(), cameraIsRoot: true)).Document;
        SceneValidation.ValidateStructure(document);
        Assert.Single(document.Cameras);
        Assert.Equal([0, 2], document.Scenes[0].RootNodeIndices);
        Assert.Equal(0, document.Nodes[1].CameraIndex);
        Assert.Equal(0, document.Nodes[2].CameraIndex);
        Assert.Equal(document.Nodes[1].LocalTransform, document.Nodes[2].LocalTransform);
        Assert.Equal([1, 2], CameraRow(document, 0)["occurrences"]!.AsArray().Select(n => n!.GetValue<int>()));

        var control = Read(CameraFile(new NifTestCameraBlock())).Document;
        Assert.Equal([1], CameraRow(control, 0)["occurrences"]!.AsArray().Select(n => n!.GetValue<int>()));
    }

    /// <summary>
    ///     A BSFrustumFOVController on a typed camera: the camera stays typed with its stored frustum, the controller, its
    ///     interpolator and its key data keep the camera field-of-view reason, the camera row lists the controller with its
    ///     key facts, and a field-of-view diagnostic names the dropped animation and the engine rule. Control: when a
    ///     sequence also names the interpolator, it and its key data are no longer reached only from the controller and
    ///     keep the animation stage's reasons instead.
    /// </summary>
    [Fact]
    public void FieldOfViewController_IsReportedAndKeptNative()
    {
        var result = Read(WithFieldOfView(new NifTestCameraBlock()));
        var document = result.Document;
        SceneValidation.ValidateStructure(document);
        Assert.Single(document.Cameras);
        foreach (var block in new[] { 2, 3, 4 })
        {
            var row = result.Coverage.GetClassification($"block:{block}");
            Assert.Equal(ModelSourceCoverageKind.NativeOnly, row.Kind);
            Assert.Equal(NifModelCoverage.CameraFovReason, row.Reason);
        }

        var controller = Assert.Single(CameraRow(document, 0)["fovControllers"]!.AsArray())!.AsObject();
        Assert.Equal(2, controller["block"]!.GetValue<int>());
        Assert.Equal(3, controller["interpolator"]!.GetValue<int>());
        Assert.Equal(4, controller["data"]!.GetValue<int>());
        Assert.Equal(2, controller["numKeys"]!.GetValue<int>());
        Assert.Equal(1, controller["keyType"]!.GetValue<int>());
        var diagnostic = Assert.Single(document.Diagnostics, d => d.Code == NifModelCameraReader.FieldOfViewDiagnostic);
        Assert.Contains("BSFrustumFOVController block 2", DiagnosticText(diagnostic), StringComparison.Ordinal);
        Assert.Contains("camera 0", DiagnosticText(diagnostic), StringComparison.Ordinal);
        Assert.Contains("Top = 0.75 v", DiagnosticText(diagnostic), StringComparison.Ordinal);
        Assert.DoesNotContain(document.Diagnostics, d => d.Code == NifModelAnimationDiagnostics.NativeBlocksDiagnostic);

        var control = Read(WithFieldOfView(new NifTestCameraBlock(), sequence: true));
        Assert.Equal(NifModelCoverage.CameraFovReason, control.Coverage.GetClassification("block:2").Reason);
        Assert.NotEqual(NifModelCoverage.CameraFovReason, control.Coverage.GetClassification("block:3").Reason);
        Assert.Equal(NifModelAnimationCoverage.PropertyUnreachedReason,
            control.Coverage.GetClassification("block:4").Reason);
    }

    /// <summary>
    ///     The reach rule itself: the interpolator and key data a BSFrustumFOVController alone reaches are {3, 4}; a sequence
    ///     that also reaches them empties the set, and the controller-reached property row stays for a block no controller
    ///     reaches (control).
    /// </summary>
    [Fact]
    public void CameraFovReach_MarksBlocksReachedOnlyFromTheController()
    {
        var (state, _) = NifModelAnimationTargetTestSupport.ReadGraph(WithFieldOfView(new NifTestCameraBlock()));
        Assert.Equal([3, 4], NifModelAnimationCoverage.CameraFovReach(state, TestContext.Current.CancellationToken)
            .Order());

        var (control, _) = NifModelAnimationTargetTestSupport.ReadGraph(
            WithFieldOfView(new NifTestCameraBlock(), sequence: true));
        Assert.Empty(NifModelAnimationCoverage.CameraFovReach(control, TestContext.Current.CancellationToken));
        Assert.Empty(NifModelAnimationCoverage.ParticleReach(state, TestContext.Current.CancellationToken));
    }

    /// <summary>
    ///     A BSFrustumFOVController whose target is not a camera is reported as such (the engine's
    ///     InterpTargetIsCorrectType requires an NiCamera) and keeps the field-of-view reason. Control: on the camera the
    ///     diagnostic names the camera instead.
    /// </summary>
    [Fact]
    public void FieldOfViewController_OnANonCamera_IsReportedAsSuch()
    {
        var document = Read(WithFieldOfView(new NifTestCameraBlock(), target: 0)).Document;
        var diagnostic = Assert.Single(document.Diagnostics, d => d.Code == NifModelCameraReader.FieldOfViewDiagnostic);
        Assert.Contains("which is not an NiCamera", DiagnosticText(diagnostic), StringComparison.Ordinal);
        Assert.Empty(CameraRow(document, 0)["fovControllers"]!.AsArray());

        var control = Read(WithFieldOfView(new NifTestCameraBlock())).Document;
        Assert.DoesNotContain("which is not an NiCamera",
            DiagnosticText(Assert.Single(control.Diagnostics, d => d.Code == NifModelCameraReader.FieldOfViewDiagnostic)),
            StringComparison.Ordinal);
    }

    /// <summary>The rotation angle of a unit quaternion, in radians.</summary>
    private static double Angle(Quaternion rotation)
    {
        return 2 * Math.Acos(Math.Min(1.0, Math.Abs((double)rotation.W)));
    }
}
