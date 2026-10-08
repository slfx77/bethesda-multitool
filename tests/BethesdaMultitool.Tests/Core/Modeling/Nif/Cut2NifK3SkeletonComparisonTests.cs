using System.Numerics;
using System.Text.Json.Nodes;
using BethesdaMultitool.Tests.Core.Modeling.RealAsset;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Export;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>Independent literal-source controls for the skeleton component oracle; no retail fixture is required.</summary>
public sealed class Cut2NifK3SkeletonComparisonTests
{
    /// <summary>
    ///     A non-orthonormal, non-symmetric stored rotation (row-major, column vectors): rows (1, 0.5, 0), (0, 1, 0),
    ///     (0, 0, 1), E = 0.5. Its transpose differs from it, so a missing transpose is visible.
    /// </summary>
    private static readonly float[] Shear = [1f, 0.5f, 0f, 0f, 1f, 0f, 0f, 0f, 1f];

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

    /// <summary>
    ///     A non-orthonormal source keeps its stored components (exact-rest B1): the linear-slot node is accepted, and a
    ///     TRS node that reproduces the same matrix with an invented decomposition is rejected twice, for declaring TRS
    ///     and for not declaring the stored components. Fails on the comparer before B1, which accepted the matrix-only
    ///     node and reported nothing about linear-slot components.
    /// </summary>
    [Fact]
    public void NonorthonormalSource_InventedTrs_IsRejected()
    {
        var expected = Expected();
        expected["nodeGraph"]!["0"]!["rotation"]![0] = 2.0;
        var stored = new SceneLinearTrs(new Vector3(1, 2, 3), Matrix4x4.CreateScale(2, 1, 1), new Vector3(2));
        Assert.Empty(Cut2NifK3SkeletonComparisons.Compare(Document(new SceneNode("root", stored)), expected));
        var invented = new SceneTrs(new Vector3(1, 2, 3), Quaternion.Identity, new Vector3(4, 2, 2));
        Assert.Equal(stored.ToMatrix(), invented.ToMatrix());
        var differences = Cut2NifK3SkeletonComparisons.Compare(Document(new SceneNode("root", invented)), expected);
        Assert.Equal(2, differences.Count);
        Assert.Contains(differences,
            static difference => difference.Contains(": TRS representation", StringComparison.Ordinal));
        Assert.Contains(differences,
            static difference => difference.Contains(": linear-slot presence", StringComparison.Ordinal));
    }

    /// <summary>
    ///     The polar TRS replacement the owner ruled out (O2): the writer-side polar components of the stored slot are
    ///     reported as a TRS representation and a missing linear-slot declaration. Fails before B1: the comparer reported
    ///     the TRS representation only, never the missing stored components.
    /// </summary>
    [Fact]
    public void PolarTrsReplacement_IsRejected()
    {
        var expected = ShearExpected();
        var polar = SceneLinearRestFidelity.WrittenComponents(ShearComponents());

        var differences = Cut2NifK3SkeletonComparisons.Compare(Document(new SceneNode("root", polar)), expected);

        Assert.Contains(differences,
            static difference => difference.Contains(": TRS representation", StringComparison.Ordinal));
        Assert.Contains(differences,
            static difference => difference.Contains(": linear-slot presence", StringComparison.Ordinal));
        Assert.Empty(Cut2NifK3SkeletonComparisons.Compare(Document(new SceneNode("root", ShearComponents())), expected));
    }

    /// <summary>
    ///     A matrix-only demotion keeps the exact composite but drops the channel bases, which only the presence check
    ///     sees. Fails before B1: the comparer accepted a matrix-only node for a non-orthonormal source.
    /// </summary>
    [Fact]
    public void MatrixOnlyDemotion_IsRejected()
    {
        var expected = ShearExpected();
        var demoted = new SceneNode("root", ShearComponents().ToMatrix());

        var differences = Cut2NifK3SkeletonComparisons.Compare(Document(demoted), expected);

        var difference = Assert.Single(differences);
        Assert.Contains(": linear-slot presence", difference, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A slot read without the transpose (R instead of R^T) is reported per slot element. Control: the composite check
    ///     reports it too, so the test pins that the slot check names it. Fails before B1: no ": linear-slot" problem
    ///     existed.
    /// </summary>
    [Fact]
    public void TransposedSlot_IsRejected()
    {
        var expected = ShearExpected();
        var components = ShearComponents();
        var untransposed = new SceneLinearTrs(components.Translation, Matrix4x4.Transpose(components.RotationSlot),
            components.Scale);
        Assert.NotEqual(components.RotationSlot, untransposed.RotationSlot);

        var differences = Cut2NifK3SkeletonComparisons.Compare(Document(new SceneNode("root", untransposed)), expected);

        Assert.Contains(differences,
            static difference => difference.Contains(": linear-slot rotation slot[", StringComparison.Ordinal));
        Assert.Contains(differences,
            static difference => difference.Contains(": linear-slot composite[", StringComparison.Ordinal));
    }

    /// <summary>
    ///     The stored scale folded into the slot (slot 2 R^T with scale 1) composes to the same matrix bit for bit, so no
    ///     composite check can see it, but a rotation clip replacing the slot would then drop the scale. Only the
    ///     component check reports it. Fails before B1: the comparer reported nothing.
    /// </summary>
    [Fact]
    public void ScaleFoldedIntoTheSlot_IsRejected_ThoughTheCompositeIsEqual()
    {
        var expected = ShearExpected();
        var components = ShearComponents();
        var folded = new SceneLinearTrs(components.Translation, ShearSlot(2f), Vector3.One);
        Assert.Equal(components.ToMatrix(), folded.ToMatrix());

        var differences = Cut2NifK3SkeletonComparisons.Compare(Document(new SceneNode("root", folded)), expected);

        Assert.Contains(differences,
            static difference => difference.Contains(": linear-slot scale[", StringComparison.Ordinal));
        Assert.Contains(differences,
            static difference => difference.Contains(": linear-slot rotation slot[", StringComparison.Ordinal));
        Assert.DoesNotContain(differences,
            static difference => difference.Contains(": linear-slot composite[", StringComparison.Ordinal));
        Assert.DoesNotContain(differences,
            static difference => difference.Contains(": linear[", StringComparison.Ordinal));
    }

    /// <summary>
    ///     The form on an orthonormal source is not the cut-1a rule: the source declares TRS components, so a linear-slot
    ///     node with the identical composite is reported. Fails before B1: only the TRS representation was reported.
    /// </summary>
    [Fact]
    public void LinearSlotOnAnOrthonormalSource_IsRejected()
    {
        var expected = Expected();
        var linear = new SceneLinearTrs(new Vector3(1, 2, 3), Matrix4x4.Identity, new Vector3(2));
        Assert.Equal(new SceneTrs(new Vector3(1, 2, 3), Quaternion.Identity, new Vector3(2)).ToMatrix(),
            linear.ToMatrix());

        var differences = Cut2NifK3SkeletonComparisons.Compare(Document(new SceneNode("root", linear)), expected);

        Assert.Contains(differences,
            static difference => difference.Contains(": linear-slot presence", StringComparison.Ordinal));
        Assert.Contains(differences,
            static difference => difference.Contains(": TRS representation", StringComparison.Ordinal));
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

    /// <summary>The literal source of <see cref="Shear" /> at translation (1, 2, 3) and scale 2.</summary>
    private static JsonObject ShearExpected()
    {
        var expected = Expected();
        var rotation = new JsonArray(Shear.Select(static value => (JsonNode?)JsonValue.Create((double)value)).ToArray());
        expected["nodeGraph"]!["0"]!["rotation"] = rotation;
        return expected;
    }

    /// <summary>The stored components of <see cref="ShearExpected" />: the slot is the transpose; uniform scale.</summary>
    private static SceneLinearTrs ShearComponents()
    {
        return new SceneLinearTrs(new Vector3(1, 2, 3), ShearSlot(1f), new Vector3(2));
    }

    /// <summary>The transposed <see cref="Shear" /> times a factor, as a pure linear slot (M44 stays 1).</summary>
    private static Matrix4x4 ShearSlot(float factor)
    {
        return new Matrix4x4(
            factor * Shear[0], factor * Shear[3], factor * Shear[6], 0f,
            factor * Shear[1], factor * Shear[4], factor * Shear[7], 0f,
            factor * Shear[2], factor * Shear[5], factor * Shear[8], 0f,
            0f, 0f, 0f, 1f);
    }
}
