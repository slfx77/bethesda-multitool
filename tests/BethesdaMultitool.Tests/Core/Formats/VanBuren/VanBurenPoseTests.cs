using System.Numerics;
using BethesdaMultitool.Core.Formats.VanBuren;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.VanBuren.VanBurenTestFigures;

namespace BethesdaMultitool.Tests.Core.Formats.VanBuren;

/// <summary>
///     Van Buren's poses: a Granny skeleton at a clip's first frame, and the meshes that follow it. Every expected
///     value is worked out by hand.
/// </summary>
public sealed class VanBurenPoseTests
{
    /// <summary>
    ///     A bone without a track keeps its place in the skeleton, a curve without knots is the identity and not the
    ///     skeleton's value, and a clip's later track groups count as its first does. The first group's track wins
    ///     where two name one bone.
    /// </summary>
    [Fact]
    public void Tracks_MoveTheBonesTheyName()
    {
        var skeleton = Skeleton(("Root", -1, new Vector3(0, 0.1f, 0)), ("Arm", 0, new Vector3(0.2f, 0, 0)),
            ("Hand", 1, new Vector3(0.3f, 0, 0)), ("Foot", 0, new Vector3(0, 0, 0.4f)));

        var rest = VanBurenPose.At(skeleton, null);
        var posed = VanBurenPose.At(skeleton, Clip(
            [Track("Arm", new Vector3(0, 0.5f, 0), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2))],
            [Track("Foot", null, null), Track("Arm", Vector3.Zero, null), Track("Nobody", Vector3.One, null)]));

        AssertPlace(new Vector3(5, 1, 0), rest, "Hand");
        AssertPlace(new Vector3(0, 6, 0), posed, "Arm");
        // The arm's quarter turn about Z carries the hand's 3 to the right over to 3 upward.
        AssertPlace(new Vector3(0, 9, 0), posed, "Hand");
        AssertPlace(new Vector3(0, 1, 0), posed, "Foot");
        Assert.Null(posed.Bone("Nobody"));
    }

    /// <summary>
    ///     A vertex goes where its bones take it, by its weights; one without weights stays, and so does one on a bone
    ///     that the skeleton lacks. Its weights index the model's own list of names, not the skeleton's bones.
    /// </summary>
    [Fact]
    public void Vertices_FollowTheirBonesByName()
    {
        Vector3[] corners = [Vector3.Zero, new(1, 0, 0), new(0, 1, 0)];
        Vector2[] coordinates = [new(0, 0), new(1, 0), new(0, 1)];
        var model = VanBurenB3DFile.Parse(Model(["Lost", "Up", "Side"], [],
            new Group("Both", "T.tga", corners, coordinates, (1, 0.25f), (2, 0.75f)),
            new Group("Up", "T.tga", corners, coordinates, (1, 1)),
            new Group("Lost", "T.tga", corners, coordinates, (0, 1)),
            new Group("Free", "T.tga", corners, coordinates)), "Test");
        var pose = VanBurenPose.At(Skeleton(("Side", -1, Vector3.Zero), ("Up", -1, new Vector3(0, 0.1f, 0))),
            Clip([Track("Side", new Vector3(0.4f, 0, 0), null), Track("Up", new Vector3(0, 0.5f, 0), null)]));

        var bent = pose.Bend(Assert.Single(model.Meshes), model.Bones);

        Assert.False(bent.Skinned);
        Assert.Equal(model.Meshes[0].Groups, bent.Groups);
        AssertNear(new Vector3(3, 1, 0), bent.Vertices[0].Position);
        AssertNear(new Vector3(1, 4, 0), bent.Vertices[4].Position);
        AssertNear(new Vector3(1, 0, 0), bent.Vertices[7].Position);
        AssertNear(new Vector3(0, 1, 0), bent.Vertices[11].Position);
        Assert.Equal(model.Meshes[0].Vertices.Select(static vertex => vertex.TexCoord),
            bent.Vertices.Select(static vertex => vertex.TexCoord));
    }

    /// <summary>A turned bone turns the normals on it, which stay one long.</summary>
    [Fact]
    public void Normals_TurnWithTheirBone()
    {
        var model = VanBurenB3DFile.Parse(Model(["Bone"], [], new Group("All", "T.tga",
            [Vector3.Zero, new(1, 0, 0), new(0, 1, 0)], [Vector2.Zero, Vector2.UnitX, Vector2.UnitY], (0, 1))),
            "Test");
        var pose = VanBurenPose.At(Skeleton(("Bone", -1, Vector3.Zero)), Clip([
            Track("Bone", null, Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2))
        ]));

        // The test model's normals face +Z, which the quarter turn about Y carries to +X.
        AssertNear(Vector3.UnitX, pose.Bend(model.Meshes[0], model.Bones).Vertices[0].Normal);
        AssertNear(Vector3.UnitX, VanBurenPose.Move(model.Meshes[0], pose.Bone("Bone")!.Value).Vertices[0].Normal);
    }

    /// <summary>A skeleton whose bone stands before its parent is refused: its parent has no place yet.</summary>
    [Fact]
    public void ABoneBeforeItsParent_IsRefused()
    {
        var skeleton = Skeleton(("Hand", 1, Vector3.UnitX), ("Arm", -1, Vector3.UnitY));

        Assert.Throws<InvalidDataException>(() => VanBurenPose.At(skeleton, null));
    }

    private static void AssertPlace(Vector3 expected, VanBurenPose pose, string bone)
    {
        AssertNear(expected, pose.Bone(bone)!.Value.Translation);
    }

    private static void AssertNear(Vector3 expected, Vector3 actual)
    {
        Assert.True(Vector3.Distance(expected, actual) < 1e-4, $"{actual} is not {expected}");
    }
}
