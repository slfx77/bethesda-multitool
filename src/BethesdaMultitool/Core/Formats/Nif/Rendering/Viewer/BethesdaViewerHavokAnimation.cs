// SPDX-License-Identifier: 0BSD
using System.Collections.Immutable;
using System.Numerics;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Havok;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;

/// <summary>
/// An explicitly selected original-Skyrim clip retaining its complete HKX skeleton and applying
/// sampled locals by unique source name to the native actor graph. This is not behavior-graph evaluation.
/// </summary>
internal sealed class BethesdaViewerHavokAnimation
{
    private readonly Havok2010SplineSampler sampler;
    private readonly ImmutableArray<int> trackBones;
    private readonly ImmutableArray<int> nodeBones;
    private readonly ImmutableArray<int> nodeTracks;
    private readonly ImmutableArray<float> nodeScales;
    private readonly ImmutableArray<int> floatNodes;

    /// <summary>Retains only validated immutable sources and index maps.</summary>
    private BethesdaViewerHavokAnimation(Havok2010Skeleton skeleton, Havok2010SplineSampler sampler,
        ImmutableArray<int> trackBones, ImmutableArray<int> nodeBones, ImmutableArray<int> floatNodes,
        ImmutableArray<float> nodeScales, int rootNode, int anchorNode, float duration, string sourceDigest)
    {
        Skeleton = skeleton;
        this.sampler = sampler;
        this.trackBones = trackBones;
        this.nodeBones = nodeBones;
        var boneTracks = new int[trackBones.Length];
        for (var track = 0; track < trackBones.Length; track++)
        {
            boneTracks[trackBones[track]] = track;
        }
        nodeTracks = nodeBones.Select(bone => bone >= 0 ? boneTracks[bone] : -1).ToImmutableArray();
        this.nodeScales = nodeScales;
        this.floatNodes = floatNodes;
        RootNodeIndex = rootNode;
        AnchorNodeIndex = anchorNode;
        Duration = duration;
        SourceDigest = sourceDigest;
        BoundNodeIndices = Enumerable.Range(0, nodeBones.Length).Where(index => nodeBones[index] >= 0).ToImmutableArray();
        VisibilityNodeIndices = floatNodes.Distinct().ToImmutableArray();
    }

    /// <summary>Original topology, reference TRS, translation-lock flags and float-slot definitions.</summary>
    internal Havok2010Skeleton Skeleton { get; }

    /// <summary>SHA-256 identities of the two complete source payloads, in animation/skeleton order.</summary>
    internal string SourceDigest { get; }

    /// <summary>Stored clip duration; looping is a separate explicit playback choice.</summary>
    internal float Duration { get; }

    /// <summary>Exact graph extent against which node and visibility indices were resolved.</summary>
    internal int NodeCount => nodeBones.Length;

    /// <summary>Node receiving the authored named main root; auxiliary HKX roots do not replace it.</summary>
    internal int RootNodeIndex { get; }

    /// <summary>Retained native parent of the named actor root, or minus one; auxiliary roots keep their own native ancestry.</summary>
    internal int AnchorNodeIndex { get; }

    /// <summary>All uniquely named NIF destinations; every source track is still sampled, including unmapped bones.</summary>
    internal ImmutableArray<int> BoundNodeIndices { get; }

    /// <summary>Destinations of written hkVis channels, before descendant propagation.</summary>
    internal ImmutableArray<int> VisibilityNodeIndices { get; }

    /// <summary>Validates source maps, topology and exact named destinations without selecting a default idle.</summary>
    /// <param name="animationFile">One explicitly selected original animation packfile.</param>
    /// <param name="skeletonFile">The caller's explicitly selected, source-bound animation skeleton.</param>
    /// <param name="sceneNodes">Parent-first native actor nodes retaining their original lookup names.</param>
    /// <param name="cancellationToken">Cancels bounded topology and compression preparation.</param>
    /// <returns>An immutable binding with no archive, GPU or export ownership.</returns>
    /// <exception cref="InvalidDataException">A source binding is missing, ambiguous or structurally inconsistent.</exception>
    /// <exception cref="NotSupportedException">The clip requires unimplemented motion, blend or float-controller behavior.</exception>
    internal static BethesdaViewerHavokAnimation Create(Havok2010Packfile animationFile,
        Havok2010Packfile skeletonFile, IReadOnlyList<BethesdaViewerNode> sceneNodes,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(animationFile);
        ArgumentNullException.ThrowIfNull(skeletonFile);
        ArgumentNullException.ThrowIfNull(sceneNodes);
        cancellationToken.ThrowIfCancellationRequested();
        if (animationFile.AnimationBindings.Length != 1)
        {
            throw new InvalidDataException("Select an HKX file with one unambiguous animation binding.");
        }
        var binding = animationFile.AnimationBindings[0];
        var animations = animationFile.SplineAnimations.Where(value => value.Address == binding.Animation).ToArray();
        var skeletons = skeletonFile.Skeletons.Where(value =>
            string.Equals(value.Name, binding.OriginalSkeletonName, StringComparison.Ordinal)).ToArray();
        if (animations.Length != 1 || skeletons.Length != 1 || string.IsNullOrWhiteSpace(binding.OriginalSkeletonName))
        {
            throw new InvalidDataException("HKX animation and named skeleton must resolve uniquely from their authored binding.");
        }
        var animation = animations[0];
        var skeleton = skeletons[0];
        if (binding.BlendHint != 0 || animation.ExtractedMotion is not null)
        {
            throw new NotSupportedException("Native explicit HKX playback requires a normal clip without extracted motion.");
        }
        var count = skeleton.Bones.Length;
        if (count == 0 || skeleton.ParentIndices.Length != count || skeleton.ReferencePose.Length != count ||
            animation.TransformTrackCount != count)
        {
            throw new InvalidDataException("Explicit full-actor playback requires a complete transform track for every HKX bone.");
        }
        // Original BSFixedString hashes ASCII a-z as A-Z and compares intern entries with BSstricmp.
        // Refuse other alphabets instead of substituting .NET's wider Unicode folding rules.
        var names = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var bone = 0; bone < count; bone++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var name = skeleton.Bones[bone].Name;
            if (string.IsNullOrWhiteSpace(name) || !name.All(char.IsAscii) || !names.TryAdd(name, bone) ||
                skeleton.ParentIndices[bone] >= bone || skeleton.ParentIndices[bone] < -1)
            {
                throw new InvalidDataException("HKX bones require unique names and a parent-first forest.");
            }
            _ = ToMatrix(skeleton.ReferencePose[bone].Translation, skeleton.ReferencePose[bone].Rotation,
                skeleton.ReferencePose[bone].Scale);
        }
        if (!string.Equals(skeleton.Bones[0].Name, skeleton.Name, StringComparison.Ordinal))
        {
            throw new InvalidDataException("The selected HKX skeleton root does not match its authored name.");
        }
        var tracks = ResolveMap(binding.TransformTrackToBoneIndices, animation.TransformTrackCount, count);
        var nodesByName = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var nodeBones = Enumerable.Repeat(-1, sceneNodes.Count).ToArray();
        for (var node = 0; node < sceneNodes.Count; node++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var parent = sceneNodes[node].ParentIndex ?? -1;
            if (parent >= node || parent < -1)
            {
                throw new InvalidDataException("Native animation destinations must be parent-first.");
            }
            var name = sceneNodes[node].LookupName;
            if (string.IsNullOrWhiteSpace(name) || !name.All(char.IsAscii))
            {
                continue;
            }
            if (!nodesByName.TryAdd(name, node))
            {
                nodesByName[name] = -1;
                if (names.ContainsKey(name))
                {
                    throw new InvalidDataException($"Native animation destination '{name}' is ambiguous.");
                }
            }
            if (names.TryGetValue(name, out var bone))
            {
                nodeBones[node] = bone;
            }
        }
        if (!nodesByName.TryGetValue(skeleton.Name!, out var rootNode) || rootNode < 0)
        {
            throw new InvalidDataException("The native actor does not contain the selected HKX skeleton root.");
        }
        var anchorNode = sceneNodes[rootNode].ParentIndex ?? -1;
        ValidateNamedTopology(skeleton, sceneNodes, nodeBones, rootNode);
        var nodeScales = sceneNodes.Select((node, index) => nodeBones[index] >= 0
            ? ReadNativeUniformScale(node.LocalTransform) : 1f).ToImmutableArray();
        ValidateReferenceWorlds(skeleton, sceneNodes, nodeBones, nodeScales);
        var floatSlots = ResolveMap(binding.FloatTrackToFloatSlotIndices,
            animation.FloatTrackCount, skeleton.FloatSlots.Length, requireComplete: false);
        var floatNodes = ImmutableArray.CreateBuilder<int>(floatSlots.Length);
        var claimedFloatNodes = new HashSet<int>();
        foreach (var slot in floatSlots)
        {
            var name = skeleton.FloatSlots[slot];
            if (name is null || !name.All(char.IsAscii) || !name.StartsWith("hkVis:", StringComparison.OrdinalIgnoreCase) ||
                name.AsSpan(6).Contains(':'))
            {
                throw new NotSupportedException($"HKX float slot '{name}' requires an unsupported controller.");
            }
            if (!nodesByName.TryGetValue(name[6..], out var node) || node < 0 || !claimedFloatNodes.Add(node))
            {
                throw new InvalidDataException($"HKX visibility destination '{name[6..]}' is missing or ambiguous.");
            }
            floatNodes.Add(node);
        }
        return new BethesdaViewerHavokAnimation(skeleton,
            Havok2010SplineSampler.Create(animation, cancellationToken), tracks, nodeBones.ToImmutableArray(),
            floatNodes.MoveToImmutable(), nodeScales, rootNode, anchorNode, animation.Duration,
            $"{Convert.ToHexStringLower(SHA256.HashData(animationFile.SourceBytes.AsSpan()))}:" +
            Convert.ToHexStringLower(SHA256.HashData(skeletonFile.SourceBytes.AsSpan())));
    }

    /// <summary>Returns a node's HKX bone index, or minus one for a retained native attachment.</summary>
    internal int BoneForNode(int nodeIndex) => nodeBones[nodeIndex];

    /// <summary>Returns all unchanged sampled TRS and float lanes; native application is a separate operation.</summary>
    internal Havok2010SplineSample SampleSource(float time) => sampler.Sample(time);

    /// <summary>Applies sampled local rotation/translation to named NIF nodes, retaining their uniform scale and unwritten slots.</summary>
    internal void Evaluate(float time, Span<Matrix4x4> nodeLocals, Span<bool> nodeVisibility)
    {
        if (nodeLocals.Length < NodeCount || nodeVisibility.Length < NodeCount)
        {
            throw new ArgumentException("HKX pose output storage is too small.");
        }
        var sample = SampleSource(time);
        for (var track = 0; track < trackBones.Length; track++)
        {
            var transform = sample.Transforms[track];
            // Validate complete source TRS without changing or discarding the retained sample lanes.
            _ = ToMatrix(
                new Vector3(transform.Translation.X, transform.Translation.Y, transform.Translation.Z),
                transform.Rotation, new Vector3(transform.Scale.X, transform.Scale.Y, transform.Scale.Z));
        }
        for (var node = 0; node < NodeCount; node++)
        {
            if (nodeTracks[node] >= 0)
            {
                var transform = sample.Transforms[nodeTracks[node]];
                nodeLocals[node] = ApplyNativeTransform(
                    new Vector3(transform.Translation.X, transform.Translation.Y, transform.Translation.Z),
                    transform.Rotation, nodeScales[node]);
            }
        }
        nodeVisibility[..NodeCount].Fill(true);
        for (var track = 0; track < floatNodes.Length; track++)
        {
            // TESV BShkVisibilityController::Sync sets AppCulled exactly when the finite float is zero.
            // Unwritten slots carry the engine's sentinel, not an invented application of referenceFloats.
            var value = sample.Floats[track];
            if (!float.IsFinite(value))
            {
                throw new InvalidDataException("HKX visibility produced a nonfinite value.");
            }
            nodeVisibility[floatNodes[track]] = value != 0f;
        }
    }

    /// <summary>TESV SyncSceneGraphs normalizes sampled rotation, copies translation without unit conversion, and leaves NIF scale untouched.</summary>
    private static Matrix4x4 ApplyNativeTransform(Vector3 translation, Quaternion rotation, float nativeScale)
    {
        if (!float.IsFinite(rotation.LengthSquared()) || rotation.LengthSquared() <= 0f)
        {
            throw new InvalidDataException("HKX rotation cannot form a finite nonzero native basis.");
        }
        return ToMatrix(translation, Quaternion.Normalize(rotation), new Vector3(nativeScale));
    }

    /// <summary>Recovers the scalar carried by a native NiTransform matrix; this profile cannot apply shear or vector scale.</summary>
    private static float ReadNativeUniformScale(Matrix4x4 local)
    {
        RequireFinite(local);
        if (!Matrix4x4.Decompose(local, out var scales, out _, out _))
        {
            throw new InvalidDataException("Native HKX destinations require an original uniform-scale NiTransform.");
        }
        var magnitude = Vector3.Abs(scales);
        // Matrix conversion can move a row length by a few float ulps; this is not reference-pose retargeting.
        var scaleTolerance = 0.000001f * Math.Max(1f, magnitude.X);
        if (Math.Abs(magnitude.X - magnitude.Y) > scaleTolerance ||
            Math.Abs(magnitude.X - magnitude.Z) > scaleTolerance)
        {
            throw new NotSupportedException("Native original-Skyrim HKX application requires uniform NIF local scale.");
        }
        return local.GetDeterminant() < 0 ? -magnitude.X : magnitude.X;
    }

    /// <summary>Preserves sampled vector scale and raw quaternion components at the matrix boundary.</summary>
    private static Matrix4x4 ToMatrix(Vector3 translation, Quaternion rotation, Vector3 scale)
    {
        if (!float.IsFinite(rotation.LengthSquared()) || rotation.LengthSquared() <= 0f)
        {
            throw new InvalidDataException("HKX rotation cannot form a finite nonzero matrix basis.");
        }
        var matrix = Matrix4x4.CreateScale(scale) * Matrix4x4.CreateFromQuaternion(rotation);
        matrix.Translation = translation;
        RequireFinite(matrix);
        return matrix;
    }

    /// <summary>Rejects invalid transformed coordinates before any pose is published.</summary>
    private static void RequireFinite(Matrix4x4 value)
    {
        if (!float.IsFinite(value.M11) || !float.IsFinite(value.M12) || !float.IsFinite(value.M13) ||
            !float.IsFinite(value.M21) || !float.IsFinite(value.M22) || !float.IsFinite(value.M23) ||
            !float.IsFinite(value.M31) || !float.IsFinite(value.M32) || !float.IsFinite(value.M33) ||
            !float.IsFinite(value.M41) || !float.IsFinite(value.M42) || !float.IsFinite(value.M43) ||
            value.M14 != 0f || value.M24 != 0f || value.M34 != 0f || value.M44 != 1f)
        {
            throw new InvalidDataException("HKX transform produced a nonfinite or non-affine matrix.");
        }
    }

    /// <summary>Expands only the witnessed empty-map identity convention and refuses conflicting explicit destinations.</summary>
    private static ImmutableArray<int> ResolveMap(ImmutableArray<short> stored, int trackCount,
        int destinationCount, bool requireComplete = true)
    {
        if (trackCount < 0 || (!stored.IsEmpty && stored.Length != trackCount) ||
            (requireComplete && trackCount != destinationCount))
        {
            throw new InvalidDataException("HKX binding map extent does not match its source tracks.");
        }
        var result = ImmutableArray.CreateBuilder<int>(trackCount);
        var claimed = new HashSet<int>();
        for (var track = 0; track < trackCount; track++)
        {
            // Proven TESV clip-generator semantics: an empty stored map means HKX ordinal identity.
            var destination = stored.IsEmpty ? track : stored[track];
            if ((uint)destination >= (uint)destinationCount || !claimed.Add(destination))
            {
                throw new InvalidDataException("HKX binding map contains an invalid or duplicate destination.");
            }
            result.Add(destination);
        }
        return result.MoveToImmutable();
    }

    /// <summary>Allows omitted source carriers and auxiliary roots, requiring the same nearest mapped ancestry on both graphs.</summary>
    private static void ValidateNamedTopology(Havok2010Skeleton skeleton,
        IReadOnlyList<BethesdaViewerNode> nodes, int[] nodeBones, int rootNode)
    {
        var boneNodes = Enumerable.Repeat(-1, skeleton.Bones.Length).ToArray();
        for (var node = 0; node < nodes.Count; node++)
        {
            if (nodeBones[node] >= 0)
            {
                boneNodes[nodeBones[node]] = node;
            }
        }
        for (var node = 0; node < nodes.Count; node++)
        {
            var bone = nodeBones[node];
            if (bone < 0 || node == rootNode)
            {
                continue;
            }
            var parentNode = nodes[node].ParentIndex ?? -1;
            while (parentNode >= 0 && nodeBones[parentNode] < 0)
            {
                parentNode = nodes[parentNode].ParentIndex ?? -1;
            }
            var parentBone = skeleton.ParentIndices[bone];
            while (parentBone >= 0 && boneNodes[parentBone] < 0)
            {
                parentBone = skeleton.ParentIndices[parentBone];
            }
            if ((parentNode < 0) != (parentBone < 0) ||
                (parentNode >= 0 && nodeBones[parentNode] != parentBone))
            {
                throw new InvalidDataException($"HKX/NIF named ancestry disagrees at '{nodes[node].LookupName}'.");
            }
        }
    }

    /// <summary>Refuses retargeting; a small source-unit comparison allowance only covers stored TRS/matrix conversion noise.</summary>
    private static void ValidateReferenceWorlds(Havok2010Skeleton skeleton,
        IReadOnlyList<BethesdaViewerNode> nodes, int[] nodeBones, ImmutableArray<float> nodeScales)
    {
        const float compatibilityTolerance = 0.0001f;
        var appliedWorlds = new Matrix4x4[nodes.Count];
        var nodeWorlds = new Matrix4x4[nodes.Count];
        for (var node = 0; node < nodes.Count; node++)
        {
            var parent = nodes[node].ParentIndex ?? -1;
            nodeWorlds[node] = parent >= 0 ? nodes[node].LocalTransform * nodeWorlds[parent] : nodes[node].LocalTransform;
            RequireFinite(nodeWorlds[node]);
            var appliedLocal = nodes[node].LocalTransform;
            if (nodeBones[node] >= 0)
            {
                var reference = skeleton.ReferencePose[nodeBones[node]];
                appliedLocal = ApplyNativeTransform(reference.Translation, reference.Rotation, nodeScales[node]);
            }
            appliedWorlds[node] = parent >= 0 ? appliedLocal * appliedWorlds[parent] : appliedLocal;
            RequireFinite(appliedWorlds[node]);
            if (nodeBones[node] < 0)
            {
                continue;
            }
            var difference = MaximumDifference(appliedWorlds[node], nodeWorlds[node]);
            if (!float.IsFinite(difference) || difference > compatibilityTolerance)
            {
                throw new InvalidDataException($"HKX/NIF reference worlds disagree at '{nodes[node].LookupName}': " +
                    $"maximum component difference {difference:R}; no-retarget admission limit {compatibilityTolerance:R}.");
            }
        }
    }

    /// <summary>Measures the largest unchanged reference-matrix component disagreement.</summary>
    private static float MaximumDifference(Matrix4x4 left, Matrix4x4 right)
    {
        var a = Vector4.Abs(new Vector4(left.M11 - right.M11, left.M12 - right.M12, left.M13 - right.M13, left.M14 - right.M14));
        var b = Vector4.Abs(new Vector4(left.M21 - right.M21, left.M22 - right.M22, left.M23 - right.M23, left.M24 - right.M24));
        var c = Vector4.Abs(new Vector4(left.M31 - right.M31, left.M32 - right.M32, left.M33 - right.M33, left.M34 - right.M34));
        var d = Vector4.Abs(new Vector4(left.M41 - right.M41, left.M42 - right.M42, left.M43 - right.M43, left.M44 - right.M44));
        var maximum = Vector4.Max(Vector4.Max(a, b), Vector4.Max(c, d));
        return Math.Max(Math.Max(maximum.X, maximum.Y), Math.Max(maximum.Z, maximum.W));
    }
}
