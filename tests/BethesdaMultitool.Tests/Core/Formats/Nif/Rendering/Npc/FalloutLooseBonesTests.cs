// SPDX-License-Identifier: 0BSD
using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>Loose cloth bones follow the posed skeleton bone they share weight with.</summary>
public sealed class FalloutLooseBonesTests
{
    private static readonly Dictionary<string, int> Skeleton = new() { ["HEAD"] = 1, ["Neck"] = 2 };

    /// <summary>Bones on the model's root are loose; a bone below a skeleton bone is not.</summary>
    [Fact]
    public void FindsTheBonesThatReachNoSkeletonBone()
    {
        NifExportExtractor.ExtractedNode[] nodes =
        [
            new(0, "Root", null, null, Matrix4x4.Identity, Matrix4x4.Identity),
            new(1, "HEAD", "HEAD", 0, Matrix4x4.Identity, Matrix4x4.Identity),
            new(2, "Hair_Cloth00", "Hair_Cloth00", 0, Matrix4x4.Identity, Matrix4x4.Identity),
            new(3, "Hair_Cloth01", "Hair_Cloth01", 2, Matrix4x4.Identity, Matrix4x4.Identity),
            new(4, "Hat_Bone", "Hat_Bone", 1, Matrix4x4.Identity, Matrix4x4.Identity)
        ];
        Assert.Equal(["Hair_Cloth00", "Hair_Cloth01"], FalloutLooseBones.Find(nodes, Skeleton).Order(StringComparer.Ordinal));
    }

    /// <summary>
    ///     The head moves 5 up. The first cloth bone shares more weight with the head than with the neck, the second only
    ///     with the first, so both move with the head; a cloth bone sharing with no skeleton bone stays and is reported.
    /// </summary>
    [Fact]
    public void CarriesEachLooseBoneWithItsHeaviestSkeletonBone()
    {
        var skin = new NifExportExtractor.ExtractedSkinBinding
        {
            BoneBlockIndices = [1, 2, 3, 4, 5],
            BoneNames = ["HEAD", "Neck", "Hair_Cloth00", "Hair_Cloth01", "Strap"],
            InverseBindMatrices = [Matrix4x4.Identity, Matrix4x4.Identity, Matrix4x4.Identity, Matrix4x4.Identity, Matrix4x4.Identity],
            PerVertexInfluences =
            [
                [(0, 0.6f), (2, 0.4f)],
                [(1, 0.3f), (2, 0.7f)],
                [(2, 0.5f), (3, 0.5f)],
                [(3, 1f)],
                [(4, 1f)]
            ]
        };
        var rest = new Dictionary<string, Matrix4x4>
        {
            ["HEAD"] = Matrix4x4.CreateTranslation(0, 0, 120),
            ["Neck"] = Matrix4x4.CreateTranslation(0, 0, 110)
        };
        var worlds = new Dictionary<string, Matrix4x4>
        {
            ["HEAD"] = Matrix4x4.CreateTranslation(0, 0, 125),
            ["Neck"] = Matrix4x4.CreateTranslation(0, 0, 110),
            ["Hair_Cloth00"] = Matrix4x4.CreateTranslation(0, -5, 115),
            ["Hair_Cloth01"] = Matrix4x4.CreateTranslation(0, -6, 105),
            ["Strap"] = Matrix4x4.CreateTranslation(3, 0, 100)
        };
        var held = new List<string>();
        var carried = FalloutLooseBones.Carry(worlds, new HashSet<string> { "Hair_Cloth00", "Hair_Cloth01", "Strap" },
            [skin], rest, held);
        Assert.Equal(new Vector3(0, -5, 120), carried["Hair_Cloth00"].Translation);
        Assert.Equal(new Vector3(0, -6, 110), carried["Hair_Cloth01"].Translation);
        Assert.Equal(new Vector3(3, 0, 100), carried["Strap"].Translation);
        Assert.Equal(new Vector3(0, 0, 125), carried["HEAD"].Translation);
        Assert.Equal(["Strap"], held);
    }
}
