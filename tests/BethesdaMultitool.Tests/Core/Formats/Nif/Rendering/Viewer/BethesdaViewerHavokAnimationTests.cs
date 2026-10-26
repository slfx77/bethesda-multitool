// SPDX-License-Identifier: 0BSD
using System.Collections.Immutable;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Havok;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Viewer;

/// <summary>Independent hierarchy, vector-scale and written-float checks for explicit native HKX playback.</summary>
public sealed class BethesdaViewerHavokAnimationTests
{
    /// <summary>Complete source tracks remain available while named native locals preserve NIF scale and rigid descendants.</summary>
    /// <param name="explicitPermutation">Whether the authored track map differs from skeleton order.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SamplesCompleteTracksThenAppliesNamedNativeLocals(bool explicitPermutation)
    {
        var (file, skeleton, nodes) = Fixture();
        if (explicitPermutation)
        {
            var source = file.SplineAnimations[0];
            // Reorder complete 24-byte TRS records independently of either skeleton or native-node order.
            var bytes = source.Data.ToArray();
            var payload = source.MaskAndQuantizationSize;
            var original = bytes.AsSpan(payload, 72).ToArray();
            original.AsSpan(48, 24).CopyTo(bytes.AsSpan(payload));
            original.AsSpan(0, 48).CopyTo(bytes.AsSpan(payload + 24));
            file = file with
            {
                SplineAnimations = [source with { Data = bytes.ToImmutableArray() }],
                AnimationBindings = [file.AnimationBindings[0] with { TransformTrackToBoneIndices = [2, 0, 1] }]
            };
        }
        var payloadBinding = BethesdaViewerHavokAnimation.Create(file, skeleton, nodes, TestContext.Current.CancellationToken);
        Assert.Equal(3, payloadBinding.Skeleton.Bones.Length);
        Assert.Equal(new[] { 1, 2 }, payloadBinding.BoundNodeIndices);
        var evaluator = Evaluator(payloadBinding, nodes);
        var worlds = new Matrix4x4[nodes.Length];
        evaluator.EvaluateNodeWorlds(0.5f, worlds);
        Assert.Equal(new Vector3(20, 3, 3), Vector3.Transform(Vector3.One, worlds[2]));
        Assert.Equal(new Vector3(17, 0, 12), worlds[3].Translation);
        Assert.Equal(new Vector3(3), new Vector3(worlds[2].M11, worlds[2].M22, worlds[2].M33));
        var raw = payloadBinding.SampleSource(.5f);
        Assert.Equal(3, raw.Transforms.Length);
        Assert.Equal(new Vector4(1, 2, 3, 0), raw.Transforms[explicitPermutation ? 0 : 2].Scale);
    }

    /// <summary>Auxiliary roots retain their independent sampled hierarchy without moving the named actor root or its anchor.</summary>
    /// <param name="bindAuxiliaryTree">Whether the original native graph has destinations for the separate camera tree.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EvaluatesAuthoredForestWithBoundOrUnboundAuxiliaryTree(bool bindAuxiliaryTree)
    {
        var (file, skeleton, nodes) = Fixture(includeAuxiliaryTree: true);
        if (!bindAuxiliaryTree)
        {
            nodes = nodes[..4];
        }
        var binding = BethesdaViewerHavokAnimation.Create(file, skeleton, nodes, TestContext.Current.CancellationToken);
        Assert.Equal(1, binding.RootNodeIndex);
        Assert.Equal(0, binding.AnchorNodeIndex);
        Assert.Equal(5, binding.Skeleton.Bones.Length);
        var raw = binding.SampleSource(.5f);
        Assert.Equal(5, raw.Transforms.Length);
        Assert.Equal(new Vector4(20, 30, 40, 0), raw.Transforms[3].Translation);
        Assert.Equal(new Vector4(2, 1, 4, 0), raw.Transforms[4].Scale);
        var worlds = new Matrix4x4[nodes.Length];
        Evaluator(binding, nodes).EvaluateNodeWorlds(.5f, worlds);
        Assert.Equal(new Vector3(15, 0, 0), worlds[1].Translation);
        Assert.Equal(new Vector3(17, 0, 12), worlds[3].Translation);
        if (bindAuxiliaryTree)
        {
            Assert.Equal(new[] { 1, 2, 4, 5 }, binding.BoundNodeIndices);
            Assert.Equal(new Vector3(25, 30, 40), worlds[4].Translation);
            Assert.Equal(new Vector3(28, 36, 49), worlds[5].Translation);
        }
        else
        {
            Assert.Equal(new[] { 1, 2 }, binding.BoundNodeIndices);
        }
    }

    /// <summary>Native application normalizes a nonunit sampled quaternion and leaves the NIF scalar and raw HKX scale distinct.</summary>
    [Fact]
    public void NormalizesNativeRotationAndPreservesScaleThroughRigidHierarchy()
    {
        var (file, skeleton, nodes) = Fixture(animatedRotation: true);
        var binding = BethesdaViewerHavokAnimation.Create(file, skeleton, nodes, TestContext.Current.CancellationToken);
        var raw = binding.SampleSource(.5f).Transforms[2];
        Assert.InRange(raw.Rotation.LengthSquared(), .85f, .86f);
        Assert.Equal(new Vector4(1, 2, 3, 0), raw.Scale);
        var worlds = new Matrix4x4[nodes.Length];
        Evaluator(binding, nodes).EvaluateNodeWorlds(.5f, worlds);
        // Linear quaternion components between identity and +90 Z normalize to +45 Z.
        var point = Vector3.Transform(Vector3.UnitX, worlds[2]);
        Assert.InRange(point.X, 17 + 3 / MathF.Sqrt(2) - .0001f, 17 + 3 / MathF.Sqrt(2) + .0001f);
        Assert.InRange(point.Y, 3 / MathF.Sqrt(2) - .0001f, 3 / MathF.Sqrt(2) + .0001f);
        Assert.Equal(new Vector3(17, 0, 12), worlds[3].Translation);
        Assert.InRange(Vector3.TransformNormal(Vector3.UnitX, worlds[2]).Length(), 2.99999f, 3.00001f);
        Assert.Equal(raw, binding.SampleSource(.5f).Transforms[2]);
    }

    /// <summary>Engine visibility uses zero versus nonzero and affects descendants; absent fade slots are not synthesized.</summary>
    [Theory]
    [InlineData(0f, false)]
    [InlineData(1f, true)]
    [InlineData(-1f, true)]
    public void AppliesOnlyWrittenVisibilityAndItsDescendants(float value, bool expected)
    {
        var (file, skeleton, nodes) = Fixture(value);
        var binding = BethesdaViewerHavokAnimation.Create(file, skeleton, nodes, TestContext.Current.CancellationToken);
        var evaluator = Evaluator(binding, nodes);
        var visibility = new bool[nodes.Length];
        evaluator.EvaluateNodeVisibility(0, visibility);
        Assert.True(visibility[0]);
        Assert.True(visibility[1]);
        Assert.Equal(expected, visibility[2]);
        Assert.Equal(expected, visibility[3]);
        Assert.Equal(new[] { 2 }, binding.VisibilityNodeIndices);
        Assert.Equal("hkFade:unused", binding.Skeleton.FloatSlots[0]);
    }

    /// <summary>Malformed or unsupported bindings cannot become apparently valid static playback.</summary>
    [Theory]
    [InlineData("duplicate-map")]
    [InlineData("negative-map")]
    [InlineData("missing-bone")]
    [InlineData("wrong-ancestry")]
    [InlineData("cross-tree-ancestry")]
    [InlineData("duplicate-name")]
    [InlineData("wrong-skeleton")]
    [InlineData("wrong-reference")]
    [InlineData("nonuniform-native")]
    [InlineData("sheared-native")]
    [InlineData("written-fade")]
    [InlineData("additive")]
    public void RejectsUnprovedBinding(string mutation)
    {
        var (file, skeleton, nodes) = Fixture(includeAuxiliaryTree: mutation == "cross-tree-ancestry");
        switch (mutation)
        {
            case "duplicate-map":
                file = file with { AnimationBindings = [file.AnimationBindings[0] with { TransformTrackToBoneIndices = [0, 0, 2] }] };
                break;
            case "negative-map":
                file = file with { AnimationBindings = [file.AnimationBindings[0] with { TransformTrackToBoneIndices = [0, -1, 2] }] };
                break;
            case "missing-bone":
                nodes[2] = Node("different", 1, Matrix4x4.Identity);
                break;
            case "wrong-ancestry":
                nodes[2] = Node("child", 0, Matrix4x4.Identity);
                break;
            case "cross-tree-ancestry":
                // The camera is a separate HKX root, not a child of the actor's named root.
                // Preserve its exact reference world so the ancestry check, not matrix mismatch, must refuse it.
                Assert.True(Matrix4x4.Invert(nodes[1].LocalTransform, out var inverseActorRoot));
                nodes[4] = Node("camera", 1, nodes[4].LocalTransform * inverseActorRoot);
                break;
            case "duplicate-name":
                nodes[3] = Node("child", 2, Matrix4x4.Identity);
                break;
            case "wrong-skeleton":
                file = file with { AnimationBindings = [file.AnimationBindings[0] with { OriginalSkeletonName = "other" }] };
                break;
            case "wrong-reference":
                nodes[2] = Node("child", 1, Matrix4x4.CreateTranslation(9, 3, 0));
                break;
            case "nonuniform-native":
                nodes[2] = Node("child", 1, Matrix4x4.CreateScale(1, 2, 3) * Matrix4x4.CreateTranslation(1, 0, 0));
                break;
            case "sheared-native":
                var shear = Matrix4x4.Identity;
                shear.M21 = .6f;
                shear.M22 = .8f; // equal row lengths, but the rows are not orthogonal
                nodes[2] = Node("child", 1, shear * Matrix4x4.CreateTranslation(1, 0, 0));
                break;
            case "written-fade":
                file = file with { AnimationBindings = [file.AnimationBindings[0] with { FloatTrackToFloatSlotIndices = [0] }] };
                break;
            case "additive":
                file = file with { AnimationBindings = [file.AnimationBindings[0] with { BlendHint = 1 }] };
                break;
        }
        var exception = Record.Exception(() => BethesdaViewerHavokAnimation.Create(file, skeleton, nodes,
            TestContext.Current.CancellationToken));
        Assert.True(exception is InvalidDataException or NotSupportedException, exception?.ToString());
        if (mutation == "cross-tree-ancestry")
        {
            Assert.Contains("named ancestry disagrees", Assert.IsType<InvalidDataException>(exception).Message,
                StringComparison.Ordinal);
        }
    }

    /// <summary>Exact source identities and translation-lock metadata remain attached to the immutable clip.</summary>
    [Fact]
    public void RetainsSourceIdentityAndDoesNotInventTranslationLockApplication()
    {
        var (file, skeleton, nodes) = Fixture();
        var original = BethesdaViewerHavokAnimation.Create(file, skeleton, nodes, TestContext.Current.CancellationToken);
        var changed = BethesdaViewerHavokAnimation.Create(file with { SourceBytes = [9] }, skeleton, nodes,
            TestContext.Current.CancellationToken);
        Assert.NotEqual(original.SourceDigest, changed.SourceDigest);
        Assert.True(original.Skeleton.Bones[2].LockTranslation);
        var worlds = new Matrix4x4[nodes.Length];
        Evaluator(original, nodes).EvaluateNodeWorlds(0, worlds);
        Assert.Equal(17, worlds[2].Translation.X);
        Assert.Throws<OperationCanceledException>(() => BethesdaViewerHavokAnimation.Create(file, skeleton, nodes,
            new CancellationToken(true)));
    }

    /// <summary>Havok storage cannot silently coexist with a competing native keyed track or a foreign graph.</summary>
    [Fact]
    public void ClipAdmissionRequiresItsExactGraphAndWindow()
    {
        var (file, skeleton, nodes) = Fixture();
        var binding = BethesdaViewerHavokAnimation.Create(file, skeleton, nodes, TestContext.Current.CancellationToken);
        var clip = new BethesdaViewerAnimationClip("Explicit", 0, 1, false, [], [], [], HavokAnimation: binding);
        Assert.True(BethesdaViewerAnimationValidator.TryValidate(clip, nodes.Length, 0, out _));
        Assert.False(BethesdaViewerAnimationValidator.TryValidate(clip, nodes.Length + 1, 0, out _));
        Assert.False(BethesdaViewerAnimationValidator.TryValidate(clip with { EndTime = 2 }, nodes.Length, 0, out _));
        var keyed = new BethesdaViewerNodeAnimationTrack(1, 1, 0,
            BethesdaViewerKeyInterpolation.Linear, [], BethesdaViewerKeyInterpolation.Linear,
            [new(0, Vector3.Zero)], BethesdaViewerKeyInterpolation.Linear, []);
        Assert.False(BethesdaViewerAnimationValidator.TryValidate(clip with { NodeTracks = [keyed] },
            nodes.Length, 0, out _));
    }

    /// <summary>Creates the existing viewer evaluator over the exact prepared native graph.</summary>
    private static BethesdaViewerAnimationPoseEvaluator Evaluator(BethesdaViewerHavokAnimation binding,
        BethesdaViewerNode[] nodes) => new(nodes.Select(node => node.LocalTransform).ToArray(),
        nodes.Select(node => node.ParentIndex).ToArray(),
        new BethesdaViewerAnimationClip("Explicit", 0, binding.Duration, false, [], [], [], HavokAnimation: binding));

    /// <summary>Builds independent source channels with an unmapped bone, raw vector scales and one written visibility slot.</summary>
    private static (Havok2010Packfile File, Havok2010Packfile Skeleton, BethesdaViewerNode[] Nodes) Fixture(
        float visibility = 1, bool includeAuxiliaryTree = false, bool animatedRotation = false)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        var trackCount = includeAuxiliaryTree ? 5 : 3;
        for (var index = 0; index < trackCount; index++)
        {
            writer.Write(new byte[] { 0x45, 7, (byte)(animatedRotation && index == 2 ? 0x10 : 0), 7 });
        }
        writer.Write((byte)3);
        writer.Write(new byte[3]);
        var maskSize = checked((int)stream.Position);
        foreach (var value in new float[] { 10, 0, 0, 2, 1, 1, 0, 3, 0, 1, 1, 1, 1, 0, 0 })
        {
            writer.Write(value);
        }
        if (animatedRotation)
        {
            writer.Write((ushort)1); // two controls, degree one, clamped knots [0,0,1,1]
            writer.Write(new byte[] { 1, 0, 0, 1, 1 });
            foreach (var z in new[] { 2047UL, 4094UL })
            {
                var packed = 2047UL | (2047UL << 12) | (z << 24) | (3UL << 36);
                for (var octet = 0; octet < 5; octet++)
                {
                    writer.Write((byte)(packed >> (8 * octet)));
                }
            }
            while (stream.Position % 4 != 0)
            {
                writer.Write((byte)0);
            }
        }
        foreach (var value in new float[] { 1, 2, 3 })
        {
            writer.Write(value);
        }
        if (includeAuxiliaryTree)
        {
            foreach (var value in new float[] { 20, 30, 40, 3, 2, 1, 1, 2, 3, 2, 1, 4 })
            {
                writer.Write(value);
            }
        }
        var floatOffset = checked((uint)stream.Position);
        writer.Write(visibility);
        var animation = new Havok2010SplineAnimation(new(0, 10), 5, 1, trackCount, 1, null, [], 2, 1, 2,
            maskSize, 1, 1, 1, [0], [floatOffset], [], [], stream.ToArray().ToImmutableArray(), 0);
        var binding = new Havok2010AnimationBinding(new(0, 20), "root", animation.Address, [], [1], 0);
        var skeleton = new Havok2010Skeleton(new(0, 30), "root", [-1, 0, 0],
            [new("root", false), new("unmapped", false), new("child", true)],
            [Reference(new(10, 0, 0), new(2, 1, 1)), Reference(new(0, 3, 0), Vector3.One),
             Reference(new(1, 0, 0), new(1, 2, 3))], [0, 0], ["hkFade:unused", "hkVis:child"], []);
        BethesdaViewerNode[] nodes = [Node(null, null, Matrix4x4.CreateTranslation(5, 0, 0)),
            Node("root", 0, Matrix4x4.CreateScale(2) * Matrix4x4.CreateTranslation(10, 0, 0)),
            Node("CHILD", 1, Matrix4x4.CreateScale(1.5f) * Matrix4x4.CreateTranslation(1, 0, 0)),
            Node("rigid", 2, Matrix4x4.CreateTranslation(0, 0, 4))];
        if (includeAuxiliaryTree)
        {
            skeleton = skeleton with
            {
                ParentIndices = [.. skeleton.ParentIndices, -1, 3],
                Bones = [.. skeleton.Bones, new("camera", false), new("camera-child", false)],
                ReferencePose = [.. skeleton.ReferencePose,
                    Reference(new(20, 30, 40), new(3, 2, 1)), Reference(new(1, 2, 3), new(2, 1, 4))]
            };
            nodes = [.. nodes,
                Node("camera", 0, Matrix4x4.CreateScale(3) * Matrix4x4.CreateTranslation(20, 30, 40)),
                Node("camera-child", 4, Matrix4x4.CreateScale(2) * Matrix4x4.CreateTranslation(1, 2, 3))];
        }
        return (Pack([1], [animation], [binding], []), Pack([2], [], [], [skeleton]), nodes);
    }

    /// <summary>Supplies an exact identity-rotation reference TRS.</summary>
    private static Havok2010ReferenceTransform Reference(Vector3 translation, Vector3 scale) =>
        new(translation, 0, Quaternion.Identity, scale, 0);

    /// <summary>Wraps immutable fixture records without invoking the binary reader.</summary>
    private static Havok2010Packfile Pack(ImmutableArray<byte> source,
        ImmutableArray<Havok2010SplineAnimation> animations, ImmutableArray<Havok2010AnimationBinding> bindings,
        ImmutableArray<Havok2010Skeleton> skeletons) =>
        new(source, [], [], [], default, [], [], animations, bindings, skeletons);

    /// <summary>Preserves the original lookup name and local matrix at a native node.</summary>
    private static BethesdaViewerNode Node(string? name, int? parent, Matrix4x4 local) => new()
    {
        Name = name ?? "SceneRoot", LookupName = name, ParentIndex = parent,
        LocalTransform = local, WorldTransform = local, Role = BethesdaViewerNodeRole.Skeleton
    };
}
