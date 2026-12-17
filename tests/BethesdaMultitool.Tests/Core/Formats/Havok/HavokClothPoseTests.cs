// SPDX-License-Identifier: 0BSD
using System.Collections.Immutable;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Havok.Cloth;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Havok;

/// <summary>A cloth's Animate state on posed bones: skinning, copying, and bones set from triangles.</summary>
public sealed class HavokClothPoseTests
{
    private static readonly Vector3[] Corners = [new(0, 0, 0), new(2, 0, 0), new(0, 2, 0)];

    /// <summary>A bone set from a triangle skinned to one body bone sits at its rest transform at rest and moves rigidly with that bone.</summary>
    [Fact]
    public void AClothBoneMovesWithTheBoneItsTriangleIsSkinnedTo()
    {
        var rest = Matrix4x4.CreateRotationX(0.3f) * Matrix4x4.CreateTranslation(0.5f, 0.5f, 0.25f);
        Assert.True(Matrix4x4.Invert(HavokClothPose.Frame(Corners[0], Corners[1], Corners[2]), out var fromFrame));
        var cloth = Cloth([Skin(Matrix4x4.Identity), Copy(), Deform(1, rest * fromFrame)]);
        AssertNear(rest, Place(cloth, Matrix4x4.Identity));
        var moved = Matrix4x4.CreateRotationZ(MathF.PI / 2) * Matrix4x4.CreateTranslation(3, -1, 7);
        AssertNear(rest * moved, Place(cloth, moved));
    }

    /// <summary>An object-space vertex is the weighted sum of its influences, each after its bone-from-skin transform.</summary>
    [Fact]
    public void AnObjectSpaceVertexIsTheWeightedSumOfItsInfluences()
    {
        var skin = new HavokClothSkin("Skin", 0, ["A", "B"],
            [Matrix4x4.CreateTranslation(1, 0, 0), Matrix4x4.Identity],
            [new(0, 0, 2), new(1, 2, 1), new(2, 3, 1)],
            [new(0, new Vector4(Corners[0] * 0.25f, 0.25f)), new(1, new Vector4(Corners[0] * 0.75f, 0.75f)),
                new(0, new Vector4(Corners[1], 1)), new(0, new Vector4(Corners[2], 1))]);
        var cloth = Cloth([skin, Deform(0, Matrix4x4.Identity)]);
        var b = Matrix4x4.CreateTranslation(0, 0, 4);
        var placed = HavokClothPose.Place(cloth, bone => bone == "A" ? Matrix4x4.Identity : b);
        // Vertex 0: a quarter of (0,0,0) + (1,0,0) and three quarters of (0,0,0) + (0,0,4); the others by A alone.
        var expected = (new Vector3(0.25f, 0, 3) + Corners[1] + new Vector3(1, 0, 0) + Corners[2] + new Vector3(1, 0, 0)) / 3;
        AssertNear(expected, placed["Cloth"].Translation);
    }

    /// <summary>A bone-space skin carries each local position by its bone alone.</summary>
    [Fact]
    public void ABoneSpaceSkinCarriesLocalPositionsByTheBoneAlone()
    {
        var cloth = Cloth([Skin(null), Copy(), Deform(1, Matrix4x4.Identity)]);
        var bone = Matrix4x4.CreateRotationZ(MathF.PI / 2);
        var placed = HavokClothPose.Place(cloth, _ => bone);
        AssertNear(Vector3.Transform((Corners[0] + Corners[1] + Corners[2]) / 3, bone), placed["Cloth"].Translation);
    }

    /// <summary>A bone set before its buffer is copied, as Fallout 76's Valorous Alistair outfit does, takes the previous frame's copy.</summary>
    [Fact]
    public void ABoneSetBeforeItsCopyTakesThePreviousFramesCopy()
    {
        var rest = Matrix4x4.CreateTranslation(1, 2, 3);
        Assert.True(Matrix4x4.Invert(HavokClothPose.Frame(Corners[0], Corners[1], Corners[2]), out var fromFrame));
        var cloth = Cloth([Skin(Matrix4x4.Identity), Deform(1, rest * fromFrame), Copy()]);
        var moved = Matrix4x4.CreateTranslation(0, 0, 10);
        AssertNear(rest * moved, Place(cloth, moved));
    }

    /// <summary>A bone set from vertices nothing writes, or skinned to a bone the model lacks, fails.</summary>
    [Fact]
    public void MissingVerticesOrBonesFail()
    {
        Assert.Throws<InvalidDataException>(() => Place(Cloth([Skin(Matrix4x4.Identity), Deform(1, Matrix4x4.Identity)]),
            Matrix4x4.Identity));
        Assert.Throws<InvalidDataException>(() => HavokClothPose.Place(
            Cloth([Skin(Matrix4x4.Identity), Copy(), Deform(1, Matrix4x4.Identity)]), _ => null));
        Assert.Throws<InvalidOperationException>(() => HavokClothPose.Place(
            new HavokCloth("Skirt", [3], [], "whose Animate state simulates"), _ => Matrix4x4.Identity));
    }

    private static HavokCloth Cloth(ImmutableArray<HavokClothOperator> operators) => new("Skirt", [3, 3], operators, null);

    private static HavokClothSkin Skin(Matrix4x4? boneFromSkin) => new("Skin", 0, ["Thigh"],
        boneFromSkin is { } transform ? [transform] : [], [new(0, 0, 1), new(1, 1, 1), new(2, 2, 1)],
        [.. Corners.Select(static corner => new HavokClothInfluence(0, new Vector4(corner, 1)))]);

    private static HavokClothGather Copy() => new("Copy", 0, 1, [new(0, 0), new(1, 1), new(2, 2)]);

    private static HavokClothBoneDeform Deform(int input, Matrix4x4 local) => new("Deform", input,
        [new HavokClothBoneFrame("Cloth", 0, 1, 2, local)]);

    private static Matrix4x4 Place(HavokCloth cloth, Matrix4x4 thigh) =>
        Assert.Single(HavokClothPose.Place(cloth, bone => bone == "Thigh" ? thigh : null)).Value;

    private static void AssertNear(Matrix4x4 expected, Matrix4x4 actual)
    {
        for (var row = 0; row < 4; row++)
        {
            for (var column = 0; column < 4; column++)
            {
                Assert.Equal(expected[row, column], actual[row, column], 4);
            }
        }
    }

    private static void AssertNear(Vector3 expected, Vector3 actual)
    {
        Assert.Equal(expected.X, actual.X, 4);
        Assert.Equal(expected.Y, actual.Y, 4);
        Assert.Equal(expected.Z, actual.Z, 4);
    }
}
