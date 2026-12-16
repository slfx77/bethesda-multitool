using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering;

/// <summary>
///     The rigid turning nodes of Skyrim (modes 2 and 4): the node takes the camera's right and up, its Z points to the
///     camera, and everything under it turns as one piece about the node.
/// </summary>
public sealed class NifBillboardRigidFacingTests
{
    private static readonly Vector3 Node = new(-2.5f, 7f, 3.4f);

    /// <summary>The glow in a shade's eye lies 1.2 behind its node, from wherever one looks.</summary>
    [Theory]
    [InlineData(0f, 300f, 0f)]
    [InlineData(250f, 160f, 40f)]
    [InlineData(-40f, -90f, 120f)]
    public void A_card_behind_its_node_stays_behind_it(float x, float y, float z)
    {
        var camera = new Vector3(x, y, z);
        var toCamera = Vector3.Normalize(camera - Node);

        var world = Turn(NifBillboardMode.RigidFaceCenter, Matrix4x4.CreateTranslation(Node), camera, -toCamera);

        Near(Node, Vector3.Transform(Node, world));
        Near(Node - toCamera * 1.2f, Vector3.Transform(Node + new Vector3(0f, 0f, -1.2f), world));
        var up = Vector3.TransformNormal(Vector3.UnitY, world);
        Assert.True(up.Z > 0f);
        Assert.Equal(0f, Vector3.Dot(up, toCamera), 1e-4f);
        Assert.Equal(0f, Vector3.TransformNormal(Vector3.UnitX, world).Z, 1e-4f);
    }

    /// <summary>The node hangs on a head that moves and turns: only its place counts, and its size.</summary>
    [Fact]
    public void The_turn_of_the_bone_does_not_matter()
    {
        var bone = Matrix4x4.CreateScale(2f) * Matrix4x4.CreateFromYawPitchRoll(0.7f, -0.4f, 1.1f) *
                   Matrix4x4.CreateTranslation(10f, -20f, 110f);
        var frame = Matrix4x4.CreateTranslation(Node) * bone;
        var place = Vector3.Transform(Node, bone);
        var camera = new Vector3(200f, 300f, 130f);
        var toCamera = Vector3.Normalize(camera - place);

        var world = Turn(NifBillboardMode.RigidFaceCenter, frame, camera, -toCamera);

        var card = Vector3.Transform(Node + new Vector3(0f, 0f, -1.2f), bone);
        Near(place - toCamera * 2.4f, Vector3.Transform(card, world));
        Near(place, Vector3.Transform(place, world));
    }

    /// <summary>Mode 2 looks the way the camera looks back, also at the side of the picture; mode 4 looks at the eye.</summary>
    [Fact]
    public void Mode_two_follows_the_direction_and_mode_four_the_eye()
    {
        var camera = new Vector3(100f, 100f, 0f);
        var frame = Matrix4x4.Identity;

        var plane = Vector3.TransformNormal(Vector3.UnitZ, Turn(NifBillboardMode.RigidFaceCamera, frame, camera, -Vector3.UnitY));
        var eye = Vector3.TransformNormal(Vector3.UnitZ, Turn(NifBillboardMode.RigidFaceCenter, frame, camera, -Vector3.UnitY));

        Near(Vector3.UnitY, plane);
        Near(Vector3.Normalize(camera), eye);
    }

    [Fact]
    public void The_placement_moves_and_sizes_the_whole_piece()
    {
        var placement = Matrix4x4.CreateScale(3f) * Matrix4x4.CreateRotationZ(0.8f) * Matrix4x4.CreateTranslation(50f, 60f, 70f);
        var origin = new Vector3(40f, 40f, 40f);
        var place = Vector3.Transform(Node, placement);
        var camera = place + new Vector3(0f, 500f, 0f);

        var world = NifBillboardFacing.ResolveNodeWorld(
            NifBillboardMode.RigidFaceCenter, Matrix4x4.CreateTranslation(Node), placement, camera, -Vector3.UnitY, origin);

        Near(place - origin, Vector3.Transform(Node, world));
        Near(place - origin + new Vector3(0f, -3.6f, 0f), Vector3.Transform(Node + new Vector3(0f, 0f, -1.2f), world));
    }

    [Fact]
    public void The_modes_of_Oblivion_keep_their_own_way()
    {
        var frame = Matrix4x4.CreateRotationX(0.5f) * Matrix4x4.CreateTranslation(Node);
        var camera = new Vector3(120f, -80f, 30f);

        foreach (var mode in new[] { NifBillboardMode.RotateAboutUp, NifBillboardMode.BsRotateAboutUp })
        {
            Assert.Equal(
                NifBillboardFacing.ResolveNodeFrameWorld(mode, frame, Matrix4x4.Identity, camera, Vector3.Zero),
                Turn(mode, frame, camera, Vector3.UnitX));
        }
    }

    private static Matrix4x4 Turn(NifBillboardMode mode, Matrix4x4 frame, Vector3 camera, Vector3 forward) =>
        NifBillboardFacing.ResolveNodeWorld(mode, frame, Matrix4x4.Identity, camera, forward, Vector3.Zero);

    private static void Near(Vector3 expected, Vector3 actual) =>
        Assert.True(Vector3.Distance(expected, actual) < 1e-3f, $"{expected} and {actual}");
}
