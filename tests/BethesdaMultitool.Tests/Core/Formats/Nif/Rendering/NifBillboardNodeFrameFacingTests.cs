using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering;

/// <summary>
///     FIRE-1 part C: TES4 rotate-about-up billboards face as Oblivion.exe's NiBillboardNode::RotateToCamera
///     (0x00721B70) does. The goldens G1 to G7 are the design's unicorn emulation of the retail routine
///     (TestOutput/oblivion-fire-billboards-20261026/design/out/d04b_golden_vectors.txt), re-emulated by the binding
///     verifier within 5e-7. Each golden gives the placement and the node's local transform in the engine's
///     column-vector convention (rotation row-major); rows below are System.Numerics rows, the images of local X, Y, Z.
/// </summary>
public sealed class NifBillboardNodeFrameFacingTests
{
    private const float Tolerance = 1e-5f;

    private static readonly float[] Identity3 = [1, 0, 0, 0, 1, 0, 0, 0, 1];
    private static readonly float[] RxPlus90 = [1, 0, 0, 0, 0, -1, 0, 1, 0];
    private static readonly float[] RxMinus90 = [1, 0, 0, 0, 0, 1, 0, -1, 0];
    private static readonly float[] RzMinus90 = [0, 1, 0, -1, 0, 0, 0, 0, 1];
    private static readonly float[] Rz40 = [0.766044f, -0.642788f, 0, 0.642788f, 0.766044f, 0, 0, 0, 1];
    private static readonly float[] Rx30 = [1, 0, 0, 0, 0.866025f, -0.5f, 0, 0.5f, 0.866025f];

    [Fact]
    public void G1_ModeOne_UpMappedPlacement_CameraEastAndAbove()
    {
        AssertGolden(NifBillboardMode.RotateAboutUp, RxPlus90, new Vector3(100, 200, 0), 0.75f,
            Identity3, Vector3.Zero, 1f, new Vector3(400, 200, 50),
            [0, 1, 0, 0, 0, 1, 1, 0, 0], new Vector3(100, 200, 0));
    }

    [Fact]
    public void G2_ModeOne_UpMappedPlacement_CameraSouthWest()
    {
        AssertGolden(NifBillboardMode.RotateAboutUp, RxPlus90, new Vector3(100, 200, 0), 0.75f,
            Identity3, Vector3.Zero, 1f, new Vector3(-200, -100, 20),
            [0.707107f, -0.707107f, 0, 0, 0, 1, -0.707107f, -0.707107f, 0], new Vector3(100, 200, 0));
    }

    [Fact]
    public void G3_ModeOne_PlacementMapsYToWorldX_CameraNorth()
    {
        var rows = AssertGolden(NifBillboardMode.RotateAboutUp, RzMinus90, Vector3.Zero, 1f,
            Identity3, Vector3.Zero, 1f, new Vector3(0, 300, 40),
            [0, -0.132164f, 0.991228f, 1, 0, 0, 0, 0.991228f, 0.132164f], Vector3.Zero);

        // Near miss: the HEAD route (erect to world up, yaw to the camera, the placement discarded) is off by 1.
        Assert.True(MaxDifference(rows, HeadRows(new Vector3(0, 300, 40))) >= 0.99f);
    }

    [Fact]
    public void G4_ModeOne_PlacementMapsYDown_TheRedLightBeamCase()
    {
        var rows = AssertGolden(NifBillboardMode.RotateAboutUp, RxMinus90, Vector3.Zero, 10f,
            Identity3, Vector3.Zero, 1f, new Vector3(300, 0, 0),
            [0, -1, 0, 0, 0, -1, 1, 0, 0], Vector3.Zero);

        // Near miss: the HEAD route stands the card up instead of hanging it down (local Y differs by 2).
        Assert.True(MaxDifference(rows, HeadRows(new Vector3(300, 0, 0))) >= 1.99f);
    }

    [Fact]
    public void G5_ModeOne_NodeOffsetUnderAnUpMappedPlacement()
    {
        var rows = AssertGolden(NifBillboardMode.RotateAboutUp, RxPlus90, Vector3.Zero, 1f,
            Identity3, new Vector3(5, 0, 2), 1f, new Vector3(300, 0, 0),
            [-0.00678f, 0.999977f, 0, 0, 0, 1, 0.999977f, 0.00678f, 0], new Vector3(5, -2, 0));

        // On an up-mapped placement HEAD's rotation equals the engine's (why FireTorchLarge's 521 upright
        // REFRs look the same today), so the rotation alone is no near miss here; the pivot test is.
        Assert.True(MaxDifference(rows, HeadRows(new Vector3(300, 0, 0) - new Vector3(5, -2, 0))) < 1e-4f);
    }

    [Fact]
    public void G6_ModeFive_PlacementRotationIsDiscarded()
    {
        var rows = AssertGolden(NifBillboardMode.BsRotateAboutUp, RzMinus90, new Vector3(10, 20, 30), 1f,
            Identity3, Vector3.Zero, 1f, new Vector3(310, 320, 30),
            [-0.707107f, 0.707107f, 0, 0, 0, 1, 0.707107f, 0.707107f, 0], new Vector3(10, 20, 30));

        // Near miss: RE-25's Fallout 3 mode 5 (local Y toward the camera, Z up, det -1) is off by at least 1.
        Assert.True(MaxDifference(rows, Fallout3ModeFiveRows(new Vector3(300, 300, 0))) >= 0.99f);
    }

    [Fact]
    public void G7_ModeFive_NodeRotationIsDiscardedToo()
    {
        var rows = AssertGolden(NifBillboardMode.BsRotateAboutUp, Rz40, Vector3.Zero, 1f,
            Rx30, Vector3.Zero, 1f, new Vector3(-250, 0, 10),
            [0, -1, 0, 0, 0, 1, -1, 0, 0], Vector3.Zero);

        Assert.True(MaxDifference(rows, Fallout3ModeFiveRows(new Vector3(-250, 0, 10))) >= 0.99f);
    }

    // HEAD's erect route happens to give mode 5's rotation for a +Z front; for a +Y-front card (a ground glow) HEAD
    // keeps the normal horizontal, while mode 5 leaves it on world up.
    [Fact]
    public void ModeFive_PlusYFrontCard_KeepsItsNormalOnWorldUp()
    {
        var camera = new Vector3(300, 300, 0);
        var world = NifBillboardFacing.ResolveNodeFrameWorld(
            NifBillboardMode.BsRotateAboutUp, Matrix4x4.Identity, Matrix4x4.Identity, camera, Vector3.Zero);
        var engineNormal = Vector3.Normalize(Vector3.TransformNormal(Vector3.UnitY, world));
        var headNormal = Vector3.Normalize(Vector3.TransformNormal(Vector3.UnitY,
            NifBillboardFacing.ResolveRotation(NifBillboardMode.BsRotateAboutUp, Vector3.UnitY, camera, -camera)));

        VectorAssert.Equal(Vector3.UnitZ, engineNormal, Tolerance);
        Assert.True(MathF.Abs(headNormal.Z) < 1e-3f);
    }

    // Mode 1 turns the card about its NODE origin: a bounds center 2 units off the node's local Y axis orbits it, so
    // two camera azimuths 90 degrees apart move the faced center by 2 sqrt(2). HEAD pins the bounds center at the
    // placement's transform of it, so it moves by 0 there.
    [Fact]
    public void ModeOne_TurnsAboutTheNodeOrigin_NotTheBoundsCenter()
    {
        var placement = Placement(RxPlus90, Vector3.Zero, 1f);
        var nodeFrame = Matrix4x4.CreateTranslation(5, 0, 2);
        var node = new Vector3(5, -2, 0);
        var center = new Vector3(7, 0, 2);

        var east = NifBillboardFacing.ResolveNodeFrameWorld(
            NifBillboardMode.RotateAboutUp, nodeFrame, placement, node + new Vector3(300, 0, 0), Vector3.Zero);
        var north = NifBillboardFacing.ResolveNodeFrameWorld(
            NifBillboardMode.RotateAboutUp, nodeFrame, placement, node + new Vector3(0, 300, 0), Vector3.Zero);
        var eastCenter = Vector3.Transform(center, east);
        var northCenter = Vector3.Transform(center, north);

        VectorAssert.Equal(new Vector3(5, 0, 0), eastCenter, Tolerance);
        VectorAssert.Equal(new Vector3(3, -2, 0), northCenter, Tolerance);
        Assert.Equal(2f * MathF.Sqrt(2f), Vector3.Distance(eastCenter, northCenter), 4);
        // The node origin itself stays put whatever the camera.
        VectorAssert.Equal(node, Vector3.Transform(nodeFrame.Translation, east), Tolerance);
        VectorAssert.Equal(node, Vector3.Transform(nodeFrame.Translation, north), Tolerance);
    }

    // Verdict C-4: the axis edge needs a non-identity W0, or "keeps W0" cannot be told from "identity".
    [Fact]
    public void ModeOne_CameraOnTheNodesOwnYAxis_KeepsTheNodeRotation()
    {
        var nodeRotation = new Matrix4x4(1, 0, 0, 0, 0, 0, 1, 0, 0, -1, 0, 0, 0, 0, 0, 1); // Rx(+90): local Y up

        var rotation = NifBillboardFacing.ResolveNodeFrameRotation(
            NifBillboardMode.RotateAboutUp, nodeRotation, Vector3.Zero, 1f, new Vector3(0, 0, 500));

        Assert.Equal(nodeRotation, rotation);
        Assert.NotEqual(Matrix4x4.Identity, rotation);
    }

    [Fact]
    public void ModeFive_CameraStraightAbove_ReturnsIdentityEvenForARotatedNode()
    {
        var nodeRotation = Matrix4x4.Transpose(ColumnRotation(Rz40));

        var rotation = NifBillboardFacing.ResolveNodeFrameRotation(
            NifBillboardMode.BsRotateAboutUp, nodeRotation, new Vector3(10, 20, 30), 1f, new Vector3(10, 20, 900));

        Assert.Equal(Matrix4x4.Identity, rotation);
    }

    [Fact]
    public void NodeFrameWorld_KeepsTranslationAndScalesByThePlacementOnly()
    {
        var renderOrigin = new Vector3(1000, 2000, 30);
        var placement = Placement(RxPlus90, new Vector3(100, 200, 0), 0.75f);
        // The node's own scale (2) is already in the baked vertices, so only the placement's 0.75 applies here.
        var nodeFrame = Matrix4x4.CreateScale(2f) * Matrix4x4.CreateTranslation(4, 0, 0);
        var camera = new Vector3(400, 200, 50);

        var world = NifBillboardFacing.ResolveNodeFrameWorld(
            NifBillboardMode.RotateAboutUp, nodeFrame, placement, camera, renderOrigin);
        var nodePosition = Vector3.Transform(nodeFrame.Translation, placement);

        VectorAssert.Equal(nodePosition - renderOrigin, Vector3.Transform(nodeFrame.Translation, world), 1e-3f);
        var offset = Vector3.Transform(nodeFrame.Translation + new Vector3(0, 3, 0), world) -
                     Vector3.Transform(nodeFrame.Translation, world);
        Assert.InRange(offset.Length(), 0.75f * 3f - 1e-3f, 0.75f * 3f + 1e-3f);
    }

    [Fact]
    public void UsesNodeFrame_OnlyTes4RotateAboutUpModes()
    {
        Assert.True(NifBillboardFacing.UsesNodeFrame(NifBillboardMode.RotateAboutUp));
        Assert.True(NifBillboardFacing.UsesNodeFrame(NifBillboardMode.BsRotateAboutUp));
        Assert.False(NifBillboardFacing.UsesNodeFrame(NifBillboardMode.RotateAboutUp2));
        Assert.False(NifBillboardFacing.UsesNodeFrame(NifBillboardMode.AlwaysFaceCamera));
        Assert.False(NifBillboardFacing.UsesNodeFrame(NifBillboardMode.RigidFaceCamera));
        Assert.False(NifBillboardFacing.UsesNodeFrame(NifBillboardMode.AlwaysFaceCenter));
        Assert.False(NifBillboardFacing.UsesNodeFrame(NifBillboardMode.RigidFaceCenter));
        Assert.Throws<ArgumentOutOfRangeException>(() => NifBillboardFacing.ResolveNodeFrameRotation(
            NifBillboardMode.AlwaysFaceCenter, Matrix4x4.Identity, Vector3.Zero, 1f, Vector3.UnitX));
    }

    [Fact]
    public void NodeFrameReach_AddsTheNodeOffsetToTheLargestVertexDistanceFromIt()
    {
        GpuMeshUploader.GpuVertex[] vertices =
        [
            new() { Position = new Vector3(3, 4, 0) },
            new() { Position = new Vector3(5, 4, 0) },
            new() { Position = new Vector3(3, 5, 0) }
        ];

        Assert.Equal(7f, NifBillboardFacing.NodeFrameReach(vertices, Matrix4x4.CreateTranslation(3, 4, 0)), 5);
        // Identity frame: max |v| (here |(5, 4, 0)|).
        Assert.Equal(MathF.Sqrt(41f), NifBillboardFacing.NodeFrameReach(vertices, Matrix4x4.Identity), 5);
    }

    private static float[] AssertGolden(
        NifBillboardMode mode,
        float[] parentRotation,
        Vector3 parentTranslation,
        float parentScale,
        float[] localRotation,
        Vector3 localTranslation,
        float localScale,
        Vector3 camera,
        float[] expectedRows,
        Vector3 expectedNodePosition)
    {
        var placement = Placement(parentRotation, parentTranslation, parentScale);
        var nodeFrame = Placement(localRotation, localTranslation, localScale);

        var world = NifBillboardFacing.ResolveNodeFrameWorld(mode, nodeFrame, placement, camera, Vector3.Zero);

        float[] rows =
        [
            world.M11 / parentScale, world.M12 / parentScale, world.M13 / parentScale,
            world.M21 / parentScale, world.M22 / parentScale, world.M23 / parentScale,
            world.M31 / parentScale, world.M32 / parentScale, world.M33 / parentScale
        ];
        for (var i = 0; i < rows.Length; i++)
        {
            Assert.InRange(rows[i], expectedRows[i] - Tolerance, expectedRows[i] + Tolerance);
        }

        VectorAssert.Equal(expectedNodePosition, Vector3.Transform(nodeFrame.Translation, world), 1e-4f);
        return rows;
    }

    /// <summary>S(scale) * transpose(R) * T(translation): the engine's column-vector transform in row-vector form.</summary>
    private static Matrix4x4 Placement(float[] rotation, Vector3 translation, float scale)
    {
        return Matrix4x4.CreateScale(scale) * Matrix4x4.Transpose(ColumnRotation(rotation)) *
               Matrix4x4.CreateTranslation(translation);
    }

    private static Matrix4x4 ColumnRotation(float[] r)
    {
        return new Matrix4x4(r[0], r[1], r[2], 0, r[3], r[4], r[5], 0, r[6], r[7], r[8], 0, 0, 0, 0, 1);
    }

    /// <summary>HEAD's rotate-about-up rotation for a +Z-front card (FireTorchLarge's): erect, then yaw.</summary>
    private static float[] HeadRows(Vector3 toCamera)
    {
        var head = NifBillboardFacing.ResolveRotation(NifBillboardMode.RotateAboutUp, Vector3.UnitZ, toCamera, -toCamera);
        return [head.M11, head.M12, head.M13, head.M21, head.M22, head.M23, head.M31, head.M32, head.M33];
    }

    /// <summary>RE-25's Fallout 3 mode 5 (the rival): local Y toward the camera, local Z up, det -1.</summary>
    private static float[] Fallout3ModeFiveRows(Vector3 toCamera)
    {
        var y = Vector3.Normalize(new Vector3(toCamera.X, toCamera.Y, 0));
        var x = new Vector3(-y.Y, y.X, 0); // X = -(Y x Z): the mirrored frame
        return [x.X, x.Y, x.Z, y.X, y.Y, y.Z, 0, 0, 1];
    }

    private static float MaxDifference(float[] a, float[] b)
    {
        var max = 0f;
        for (var i = 0; i < a.Length; i++)
        {
            max = MathF.Max(max, MathF.Abs(a[i] - b[i]));
        }

        return max;
    }
}
