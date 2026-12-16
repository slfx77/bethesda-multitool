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

    /// <summary>Native name binding replaces T/Q even when the NIF rest pose differs from the authored animation rig.</summary>
    /// <param name="initialPose">Whether to bind a prepared initial pose or the explicitly selected clip.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReplacesDifferentNativeRestPoseWithoutRetargeting(bool initialPose)
    {
        var (file, skeleton, nodes) = Fixture();
        var quarterTurn = new Matrix4x4(0, 1, 0, 0, -1, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1);
        nodes[1] = Node("root", 0, Matrix4x4.CreateScale(2) * quarterTurn *
            Matrix4x4.CreateTranslation(-50, 20, 5));
        nodes[2] = Node("CHILD", 1, Matrix4x4.CreateScale(1.5f) * Matrix4x4.Transpose(quarterTurn) *
            Matrix4x4.CreateTranslation(9, 3, 0));
        var originalLocals = nodes.Select(node => node.LocalTransform).ToArray();
        var binding = initialPose
            ? BethesdaViewerHavokAnimation.CreateInitialPose(file, skeleton, nodes, InitialPose(skeleton), [1],
                "authored-different-rest", TestContext.Current.CancellationToken)
            : BethesdaViewerHavokAnimation.Create(file, skeleton, nodes, TestContext.Current.CancellationToken);
        var worlds = new Matrix4x4[nodes.Length];
        Evaluator(binding, nodes).EvaluateNodeWorlds(.5f, worlds);
        // These are direct source locals through the unchanged NIF scales/anchor, not rest-relative corrections.
        Assert.Equal(new Vector3(15, 0, 0), worlds[1].Translation);
        Assert.Equal(new Vector3(17, 0, 0), worlds[2].Translation);
        Assert.Equal(new Vector3(17, 0, 12), worlds[3].Translation);
        Assert.Equal(Matrix4x4.CreateScale(3) * Matrix4x4.CreateTranslation(17, 0, 0), worlds[2]);
        Assert.Equal(originalLocals, nodes.Select(node => node.LocalTransform));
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

    /// <summary>A node that nothing hangs on may have another parent in the model than in the animation skeleton; the game goes by its name.</summary>
    [Fact]
    public void ALoneNodeMayHangElsewhere()
    {
        var (file, skeleton, nodes) = Fixture();
        nodes[2] = Node("child", 0, Matrix4x4.Identity);
        var binding = BethesdaViewerHavokAnimation.Create(file, skeleton, nodes, TestContext.Current.CancellationToken);
        var worlds = new Matrix4x4[nodes.Length];
        Evaluator(binding, nodes).EvaluateNodeWorlds(0f, worlds);
        Assert.Equal(nodes[0].LocalTransform.Translation.X + binding.SampleSource(0f).Transforms[2].Translation.X,
            worlds[2].Translation.X);
    }

    /// <summary>A clip that leaves out bones, as the dragons' do, keeps those bones in the skeleton's reference pose.</summary>
    /// <param name="stored">Whether the clip names its bones; without a list its tracks are the first bones in order.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ABoneWithoutATrackKeepsTheReferencePose(bool stored)
    {
        var (file, skeleton, nodes) = Fixture();
        var rig = skeleton.Skeletons[0];
        // The rig gets one more bone than the clip has tracks, before the last one when the clip lists its bones.
        var rest = new Havok2010ReferenceTransform(new Vector3(0, 7, 0), 0, Quaternion.Identity, Vector3.One, 0);
        var at = stored ? 2 : 3;
        skeleton = skeleton with
        {
            Skeletons =
            [
                rig with
                {
                    ParentIndices = rig.ParentIndices.Insert(at, 0),
                    Bones = rig.Bones.Insert(at, new("rigid", false)),
                    ReferencePose = rig.ReferencePose.Insert(at, rest)
                }
            ]
        };
        if (stored)
        {
            file = file with { AnimationBindings = [file.AnimationBindings[0] with { TransformTrackToBoneIndices = [0, 1, 3] }] };
        }
        nodes[3] = Node("rigid", 1, Matrix4x4.CreateTranslation(0, 0, 4));
        var binding = BethesdaViewerHavokAnimation.Create(file, skeleton, nodes, TestContext.Current.CancellationToken);
        var sample = binding.SampleSource(.5f);
        Assert.Equal(4, sample.Transforms.Length);
        Assert.Equal(new Vector4(0, 7, 0, 0), sample.Transforms[3].Translation);
        var locals = nodes.Select(static node => node.LocalTransform).ToArray();
        binding.Evaluate(.5f, locals, new bool[nodes.Length]);
        Assert.Equal(new Vector3(0, 7, 0), locals[3].Translation);
        Assert.Equal(sample.Transforms[2].Translation.X, locals[2].Translation.X);

        // More tracks than bones stay refused.
        var fewer = rig with
        {
            ParentIndices = rig.ParentIndices[..2],
            Bones = rig.Bones[..2],
            ReferencePose = rig.ReferencePose[..2]
        };
        Assert.Throws<InvalidDataException>(() => BethesdaViewerHavokAnimation.Create(file,
            skeleton with { Skeletons = [fewer] }, nodes, TestContext.Current.CancellationToken));
    }

    /// <summary>Malformed or unsupported bindings cannot become apparently valid static playback.</summary>
    [Theory]
    [InlineData("duplicate-map")]
    [InlineData("negative-map")]
    [InlineData("missing-bone")]
    [InlineData("cross-tree-ancestry")]
    [InlineData("duplicate-name")]
    [InlineData("wrong-skeleton")]
    [InlineData("nonfinite-reference")]
    [InlineData("nonfinite-native-anchor")]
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
            case "nonfinite-reference":
                var reference = skeleton.Skeletons[0].ReferencePose.ToArray();
                reference[1] = reference[1] with { Translation = new Vector3(float.NaN, 0, 0) };
                skeleton = skeleton with { Skeletons = [skeleton.Skeletons[0] with { ReferencePose = reference.ToImmutableArray() }] };
                break;
            case "nonfinite-native-anchor":
                nodes[0] = Node(null, null, Matrix4x4.CreateTranslation(float.NaN, 0, 0));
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
        var initialException = Record.Exception(() => BethesdaViewerHavokAnimation.CreateInitialPose(file,
            skeleton, nodes, InitialPose(skeleton), [1], "synthetic-recipe", TestContext.Current.CancellationToken));
        Assert.True(initialException is InvalidDataException or NotSupportedException, initialException?.ToString());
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

    /// <summary>A dense prepared pose follows skeleton indices despite stored-track permutations and absent native bones.</summary>
    /// <param name="permutedTracks">Whether base track order differs from skeleton order.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void InitialPoseUsesSkeletonOrderWithSparseNativeDestinations(bool permutedTracks)
    {
        var (file, skeleton, nodes) = Fixture();
        if (permutedTracks)
        {
            var animation = file.SplineAnimations[0];
            var bytes = animation.Data.ToArray();
            var start = animation.MaskAndQuantizationSize;
            var original = bytes.AsSpan(start, 72).ToArray();
            original.AsSpan(48, 24).CopyTo(bytes.AsSpan(start));
            original.AsSpan(0, 48).CopyTo(bytes.AsSpan(start + 24));
            file = file with
            {
                SplineAnimations = [animation with { Data = bytes.ToImmutableArray() }],
                AnimationBindings = [file.AnimationBindings[0] with { TransformTrackToBoneIndices = [2, 0, 1] }]
            };
        }
        var pose = InitialPose(skeleton)
            .SetItem(0, new(new(30, 2, 0, 11), Quaternion.Identity, new(7, 8, 9, 12)))
            .SetItem(1, new(new(100, 200, 300, 21), Quaternion.Identity, new(4, 5, 6, 22)))
            .SetItem(2, new(new(4, 5, 6, 31), Quaternion.Identity, new(10, 11, 12, 32)));
        var binding = BethesdaViewerHavokAnimation.CreateInitialPose(file, skeleton, nodes, pose, [-1],
            "ordered-recipe", TestContext.Current.CancellationToken);
        Assert.True(binding.IsInitialPose);
        Assert.Equal(new[] { 1, 2 }, binding.BoundNodeIndices);
        Assert.Equal(2, binding.BoneForNode(2));
        Assert.Equal(-1, binding.BoneForNode(3));
        var worlds = new Matrix4x4[nodes.Length];
        Evaluator(binding, nodes).EvaluateNodeWorlds(.5f, worlds);
        Assert.Equal(new Vector3(5, 0, 0), worlds[0].Translation);
        Assert.Equal(new Vector3(35, 2, 0), worlds[1].Translation);
        Assert.Equal(new Vector3(43, 12, 12), worlds[2].Translation);
        Assert.Equal(new Vector3(43, 12, 24), worlds[3].Translation);
        Assert.Equal(new Vector3(3), new Vector3(worlds[2].M11, worlds[2].M22, worlds[2].M33));
        Assert.Equal(new Vector4(1, 0, 0, 0), binding.SampleSource(.5f).Transforms[permutedTracks ? 0 : 2].Translation);
    }

    /// <summary>Static evaluation is independent of elapsed time while source sampling and source identity remain explicit.</summary>
    [Fact]
    public void InitialPoseRetainsOriginalSamplingWithoutAdvancingNativePose()
    {
        var (file, skeleton, nodes) = Fixture(animatedRotation: true);
        var original = BethesdaViewerHavokAnimation.Create(file, skeleton, nodes, TestContext.Current.CancellationToken);
        var pose = InitialPose(skeleton);
        var binding = BethesdaViewerHavokAnimation.CreateInitialPose(file, skeleton, nodes, pose, [0],
            "initial-recipe", TestContext.Current.CancellationToken);
        Assert.False(original.IsInitialPose);
        Assert.Equal(original.Duration, binding.Duration);
        Assert.Equal(original.SourceDigest + ":initial-pose:initial-recipe", binding.SourceDigest);
        Assert.Equal(original.SampleSource(.5f).Transforms.ToArray(), binding.SampleSource(.5f).Transforms);
        Assert.Equal(original.SampleSource(.5f).Floats.ToArray(), binding.SampleSource(.5f).Floats);
        Assert.NotEqual(binding.SampleSource(0).Transforms[2].Rotation, binding.SampleSource(1).Transforms[2].Rotation);
        var first = nodes.Select(node => node.LocalTransform).ToArray();
        var subsequent = first.ToArray();
        var firstVisibility = new bool[nodes.Length];
        var subsequentVisibility = new bool[nodes.Length];
        binding.Evaluate(0, first, firstVisibility);
        foreach (var time in new[] { -.5f, .5f, 1f, 1000f })
        {
            binding.Evaluate(time, subsequent, subsequentVisibility);
            Assert.Equal(first, subsequent);
            Assert.Equal(firstVisibility, subsequentVisibility);
        }
        Assert.False(firstVisibility[2]);
        Assert.True(firstVisibility[3]); // Descendant propagation belongs to the existing viewer evaluator.
        var propagated = new bool[nodes.Length];
        Evaluator(binding, nodes).EvaluateNodeVisibility(1, propagated);
        Assert.False(propagated[3]);
        var clip = new BethesdaViewerAnimationClip("Initial pose", 0, binding.Duration, false, [], [], [], HavokAnimation: binding);
        Assert.True(BethesdaViewerAnimationValidator.TryValidate(clip, nodes.Length, 0, out _));
        var otherRecipe = BethesdaViewerHavokAnimation.CreateInitialPose(file, skeleton, nodes, pose, [0],
            "different-recipe", TestContext.Current.CancellationToken);
        var otherSource = BethesdaViewerHavokAnimation.CreateInitialPose(file with { SourceBytes = [9] }, skeleton,
            nodes, pose, [0], "initial-recipe", TestContext.Current.CancellationToken);
        Assert.NotEqual(binding.SourceDigest, otherRecipe.SourceDigest);
        Assert.NotEqual(binding.SourceDigest, otherSource.SourceDigest);
    }

    /// <summary>The prepared value owns its snapshots and still applies native quaternion normalization and NIF scale.</summary>
    [Fact]
    public void InitialPoseSnapshotsRawInputsBeforeNativeApplication()
    {
        var (file, skeleton, nodes) = Fixture();
        var transforms = InitialPose(skeleton).ToArray();
        transforms[2] = new(new(4, 5, 6, 77), new(0, 0, 2, 2), new(17, 19, 23, 29));
        float[] floats = [-1];
        // Deliberately lend array-backed immutable views: the prepared binding must take its own value snapshot.
        var binding = BethesdaViewerHavokAnimation.CreateInitialPose(file, skeleton, nodes,
            System.Runtime.InteropServices.ImmutableCollectionsMarshal.AsImmutableArray(transforms),
            System.Runtime.InteropServices.ImmutableCollectionsMarshal.AsImmutableArray(floats), "snapshot-recipe",
            TestContext.Current.CancellationToken);
        transforms[2] = default;
        floats[0] = 0;
        nodes[2] = Node("child", 1, Matrix4x4.Identity);
        var locals = new Matrix4x4[nodes.Length];
        var visible = new bool[nodes.Length];
        binding.Evaluate(100, locals, visible);
        Assert.Equal(new Vector3(4, 5, 6), locals[2].Translation);
        var rotated = Vector3.TransformNormal(Vector3.UnitX, locals[2]);
        Assert.InRange(rotated.X, -.000001f, .000001f);
        Assert.InRange(rotated.Y, 1.499999f, 1.500001f);
        Assert.Equal(0f, rotated.Z);
        Assert.True(visible[2]);
        Assert.Equal(default, locals[3]); // Unbound attachment storage is not overwritten.
    }

    /// <summary>Prepared floats use the base clip's stored-track map, without filling unwritten skeleton slots.</summary>
    [Fact]
    public void InitialFloatTracksRespectSparsePermutedSlotMap()
    {
        var (file, skeleton, nodes) = Fixture();
        var animation = file.SplineAnimations[0];
        var bytes = new byte[animation.Data.Length + sizeof(float)];
        animation.Data.AsSpan().CopyTo(bytes);
        bytes[13] = 3; // The existing padding accommodates a second static float mask.
        BitConverter.TryWriteBytes(bytes.AsSpan(animation.Data.Length), .75f);
        file = file with
        {
            SplineAnimations = [animation with { FloatTrackCount = 2, Data = bytes.ToImmutableArray() }],
            AnimationBindings = [file.AnimationBindings[0] with { FloatTrackToFloatSlotIndices = [2, 1] }]
        };
        skeleton = skeleton with
        {
            Skeletons = [skeleton.Skeletons[0] with
            {
                FloatSlots = ["hkFade:unused", "hkVis:child", "hkVis:rigid"],
                ReferenceFloats = [0, 0, 0]
            }]
        };
        var binding = BethesdaViewerHavokAnimation.CreateInitialPose(file, skeleton, nodes, InitialPose(skeleton),
            [0, -1], "float-order-recipe", TestContext.Current.CancellationToken);
        var visible = new bool[nodes.Length];
        binding.Evaluate(.5f, new Matrix4x4[nodes.Length], visible);
        Assert.Equal(new[] { 3, 2 }, binding.VisibilityNodeIndices);
        Assert.Equal(new[] { true, true, true, false }, visible);
        Assert.Equal(new[] { 1f, .75f }, binding.SampleSource(.5f).Floats);
    }

    /// <summary>All prepared lanes, including unmapped bones and ignored native fourth lanes, require complete finite evidence.</summary>
    /// <param name="mutation">The invalid prepared payload to reject before binding publication.</param>
    [Theory]
    [InlineData("default-pose")]
    [InlineData("short-pose")]
    [InlineData("long-pose")]
    [InlineData("default-floats")]
    [InlineData("missing-floats")]
    [InlineData("slot-ordered-floats")]
    [InlineData("translation")]
    [InlineData("translation-w")]
    [InlineData("rotation")]
    [InlineData("zero-rotation")]
    [InlineData("scale")]
    [InlineData("scale-w")]
    [InlineData("float-nan")]
    [InlineData("float-infinity")]
    public void RejectsIncompleteOrNonfiniteInitialPose(string mutation)
    {
        var (file, skeleton, nodes) = Fixture();
        var pose = InitialPose(skeleton);
        ImmutableArray<float> floats = [1];
        var unbound = pose[1];
        switch (mutation)
        {
            case "default-pose": pose = default; break;
            case "short-pose": pose = pose.RemoveAt(1); break;
            case "long-pose": pose = pose.Add(pose[1]); break;
            case "default-floats": floats = default; break;
            case "missing-floats": floats = []; break;
            case "slot-ordered-floats": floats = [0, 1]; break;
            case "translation": pose = pose.SetItem(1, unbound with { Translation = new(float.NaN, 3, 0, 0) }); break;
            case "translation-w": pose = pose.SetItem(1, unbound with { Translation = new(0, 3, 0, float.NaN) }); break;
            case "rotation": pose = pose.SetItem(1, unbound with { Rotation = new(0, float.NaN, 0, 1) }); break;
            case "zero-rotation": pose = pose.SetItem(1, unbound with { Rotation = default }); break;
            case "scale": pose = pose.SetItem(1, unbound with { Scale = new(1, float.PositiveInfinity, 1, 0) }); break;
            case "scale-w": pose = pose.SetItem(1, unbound with { Scale = new(1, 1, 1, float.NaN) }); break;
            case "float-nan": floats = [float.NaN]; break;
            case "float-infinity": floats = [float.PositiveInfinity]; break;
        }
        Assert.Throws<InvalidDataException>(() => BethesdaViewerHavokAnimation.CreateInitialPose(file, skeleton,
            nodes, pose, floats, "invalid-recipe", TestContext.Current.CancellationToken));
    }

    /// <summary>A prepared pose cannot omit the additional source and recipe identity.</summary>
    /// <param name="digest">The missing caller identity.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    public void InitialPoseRequiresRecipeIdentity(string? digest)
    {
        var (file, skeleton, nodes) = Fixture();
        Assert.ThrowsAny<ArgumentException>(() => BethesdaViewerHavokAnimation.CreateInitialPose(file, skeleton,
            nodes, InitialPose(skeleton), [1], digest!, TestContext.Current.CancellationToken));
    }

    /// <summary>Preparation observes cancellation without publishing a partial pose.</summary>
    [Fact]
    public void InitialPoseHonorsCancellation()
    {
        var (file, skeleton, nodes) = Fixture();
        Assert.Throws<OperationCanceledException>(() => BethesdaViewerHavokAnimation.CreateInitialPose(file,
            skeleton, nodes, InitialPose(skeleton), [1], "cancelled-recipe", new CancellationToken(true)));
    }

    /// <summary>Converts authored reference records into dense, independent test input without sampling the clip.</summary>
    private static ImmutableArray<Havok2010SplineTransform> InitialPose(Havok2010Packfile skeleton) =>
        skeleton.Skeletons[0].ReferencePose.Select(transform => new Havok2010SplineTransform(
            new Vector4(transform.Translation, transform.TranslationW), transform.Rotation,
            new Vector4(transform.Scale, transform.ScaleW))).ToImmutableArray();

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
