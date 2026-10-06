using System.Numerics;
using System.Text.Json.Nodes;
using BethesdaMultitool.Tests.Core.Modeling.RealAsset;
using Slfx77.Multitool.Core.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>Independent literal-source controls for the skeleton component oracle; no retail fixture is required.</summary>
public sealed class Cut2NifK3SkeletonComparisonTests
{
    /// <summary>A compensated decomposition preserves rest geometry but changes an animation rotation override.</summary>
    [Fact]
    public void EquivalentRestMatrix_DifferentComponents_IsRejected()
    {
        var expected = Expected();
        var original = new SceneTrs(new Vector3(1, 2, 3), Quaternion.Identity, new Vector3(2));
        var alternate = new SceneTrs(original.Translation, new Quaternion(0, 0, 1, 0), new Vector3(-2, -2, 2));
        Assert.Equal(original.ToMatrix(), alternate.ToMatrix());
        Assert.Empty(Cut2NifK3SkeletonComparisons.Compare(Document(new SceneNode("root", original)), expected));
        var differences = Cut2NifK3SkeletonComparisons.Compare(Document(new SceneNode("root", alternate)), expected);
        Assert.DoesNotContain(differences, static difference => difference.Contains(": linear[", StringComparison.Ordinal));
        Assert.Contains(differences, static difference => difference.Contains(": TRS scale[", StringComparison.Ordinal));
        Assert.Contains(differences, static difference => difference.Contains(": TRS orientation[", StringComparison.Ordinal));
        Assert.NotEqual((original with { Rotation = Quaternion.Identity }).ToMatrix(),
            (alternate with { Rotation = Quaternion.Identity }).ToMatrix());
    }

    /// <summary>Copying only a matrix cannot silently discard independently established source TRS components.</summary>
    [Fact]
    public void AuthoredTrs_RemovedComponents_IsRejected()
    {
        var expected = Expected();
        var original = new SceneTrs(new Vector3(1, 2, 3), Quaternion.Identity, new Vector3(2));
        var differences = Cut2NifK3SkeletonComparisons.Compare(
            Document(new SceneNode("root", original.ToMatrix())), expected);
        Assert.Single(differences);
        Assert.Contains(": TRS representation", differences[0], StringComparison.Ordinal);
    }

    /// <summary>A reflected source rotation requires the original uniform scale negated on all three axes.</summary>
    [Fact]
    public void ReflectedSource_UsesUniformNegatedScaleAndSignEquivalentQuaternion()
    {
        var expected = Expected();
        expected["nodeGraph"]!["0"]!["rotation"]![0] = -1.0;
        var components = new SceneTrs(new Vector3(1, 2, 3), new Quaternion(1, 0, 0, 0), new Vector3(-2));
        Assert.Empty(Cut2NifK3SkeletonComparisons.Compare(Document(new SceneNode("root", components)), expected));
        var signEquivalent = components with { Rotation = new Quaternion(-1, 0, 0, 0) };
        Assert.Empty(Cut2NifK3SkeletonComparisons.Compare(Document(new SceneNode("root", signEquivalent)), expected));
    }

    /// <summary>A nonorthonormal source keeps a matrix even when a different decomposition can reproduce it.</summary>
    [Fact]
    public void NonorthonormalSource_InventedTrs_IsRejected()
    {
        var expected = Expected();
        expected["nodeGraph"]!["0"]!["rotation"]![0] = 2.0;
        var invented = new SceneTrs(new Vector3(1, 2, 3), Quaternion.Identity, new Vector3(4, 2, 2));
        Assert.Empty(Cut2NifK3SkeletonComparisons.Compare(
            Document(new SceneNode("root", invented.ToMatrix())), expected));
        var differences = Cut2NifK3SkeletonComparisons.Compare(Document(new SceneNode("root", invented)), expected);
        Assert.Single(differences);
        Assert.Contains(": TRS representation", differences[0], StringComparison.Ordinal);
    }

    private static ModelDocument Document(SceneNode node)
    {
        return new ModelDocument("nif", "literal skeleton", [new SceneDefinition("scene", [0])], [node], []);
    }

    private static JsonObject Expected()
    {
        return JsonNode.Parse("""
            {"footerRoots":[0],"nodeGraph":{"0":{"name":"root","children":[],
            "translation":[1,2,3],"scale":2,"rotation":[1,0,0,0,1,0,0,0,1]}}}
            """)!.AsObject();
    }
}
