// SPDX-License-Identifier: 0BSD
using System.Collections.Immutable;
using System.Numerics;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Havok;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;

/// <summary>
/// An explicitly selected original-Skyrim clip or prepared initial pose retaining its complete HKX
/// skeleton and applying locals by unique source name to the native actor graph. This does not advance a behavior graph.
/// </summary>
internal sealed class BethesdaViewerHavokAnimation
{
    private readonly Havok2010SplineSampler sampler;
    private readonly ImmutableArray<int> trackBones;
    private readonly ImmutableArray<int> nodeBones;
    private readonly ImmutableArray<int> nodeTracks;
    private readonly ImmutableArray<float> nodeScales;
    private readonly ImmutableArray<int> floatNodes;
    private readonly Havok2010SplineSample? initialSample;
    private readonly OriginalSkyrimPoseDefinition? _neutralDefinition;
    private readonly bool _neutralPlaybackSelected;

    /// <summary>Retains only validated immutable sources and index maps.</summary>
    private BethesdaViewerHavokAnimation(Havok2010Skeleton skeleton, Havok2010SplineSampler sampler,
        ImmutableArray<int> trackBones, ImmutableArray<int> nodeBones, ImmutableArray<int> floatNodes,
        ImmutableArray<float> nodeScales, int rootNode, int anchorNode, float duration, string sourceDigest,
        Havok2010SplineSample? initialSample = null, OriginalSkyrimPoseDefinition? neutralDefinition = null,
        bool neutralPlaybackSelected = false, string? neutralPlaybackUnavailableReason = null)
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
        this.initialSample = initialSample;
        _neutralDefinition = neutralDefinition;
        _neutralPlaybackSelected = neutralPlaybackSelected;
        NeutralPosePlaybackUnavailableReason = neutralPlaybackUnavailableReason;
        RootNodeIndex = rootNode;
        AnchorNodeIndex = anchorNode;
        Duration = duration;
        SourceDigest = sourceDigest;
        BoundNodeIndices = Enumerable.Range(0, nodeBones.Length).Where(index => nodeBones[index] >= 0).ToImmutableArray();
        VisibilityNodeIndices = floatNodes.Distinct().ToImmutableArray();
    }

    /// <summary>Original topology, reference TRS, translation-lock flags and float-slot definitions.</summary>
    internal Havok2010Skeleton Skeleton { get; }

    /// <summary>Animation/skeleton payload SHA-256 identities, followed by the caller's recipe identity for an initial pose.</summary>
    internal string SourceDigest { get; }

    /// <summary>Whether native evaluation applies one prepared initial pose without advancing the source clip or behavior graph.</summary>
    internal bool IsInitialPose => initialSample is not null;

    /// <summary>Whether this binding requires explicitly ordered neutral-generator updates rather than random-time source sampling.</summary>
    internal bool IsNeutralPosePlayback => _neutralPlaybackSelected;

    /// <summary>Source-specific reason a valid still pose cannot be advanced.</summary>
    internal string? NeutralPosePlaybackUnavailableReason { get; }

    /// <summary>First unhandled event boundary, positive infinity for qualified frozen continuation, or NaN when unavailable.</summary>
    internal float NeutralPosePlaybackEndExclusive => _neutralDefinition?.EndExclusive ?? float.NaN;

    /// <summary>Authored leaf-period timeline horizon, independent of the unhandled-event bound.</summary>
    internal float NeutralPosePlaybackDuration => _neutralDefinition?.PresentationDuration ?? float.NaN;

    /// <summary>Authored graph and clip identities used by the selected neutral generator composition.</summary>
    internal IReadOnlyList<string> NeutralPoseSelectionTrace => _neutralDefinition?.SelectionTrace ?? [];

    /// <summary>Explicitly unmodeled behavior, modifiers and AI responses; timed playback does not close those obligations.</summary>
    internal IReadOnlyList<string> NeutralPoseExclusions => _neutralDefinition?.Exclusions ?? [];

    /// <summary>Selects a separate timed binding without mutating the static portrait or original clip route.</summary>
    internal BethesdaViewerHavokAnimation SelectNeutralPosePlayback()
    {
        if (!IsInitialPose || _neutralDefinition is null || !float.IsFinite(_neutralDefinition.PresentationDuration) ||
            _neutralDefinition.PresentationDuration <= 0)
            throw new NotSupportedException("This initial actor pose has no bounded qualified neutral playback definition. " + NeutralPosePlaybackUnavailableReason);
        return new(Skeleton, sampler, trackBones, nodeBones, floatNodes, nodeScales, RootNodeIndex,
            AnchorNodeIndex, _neutralDefinition.PresentationDuration, SourceDigest + ":neutral-updates-v2",
            neutralDefinition: _neutralDefinition, neutralPlaybackSelected: true);
    }

    /// <summary>Creates clocks only for an explicitly selected timed binding, never on the immutable scene definition.</summary>
    internal OriginalSkyrimPosePlayback? CreateNeutralPosePlayback() => _neutralPlaybackSelected
        ? _neutralDefinition!.CreatePlayback() : null;

    /// <summary>Stored base-clip duration, retained as source metadata even for a fixed initial pose; looping remains a separate choice.</summary>
    internal float Duration { get; }

    /// <summary>Exact graph extent against which node and visibility indices were resolved.</summary>
    internal int NodeCount => nodeBones.Length;

    /// <summary>Node receiving the authored named main root; auxiliary HKX roots do not replace it.</summary>
    internal int RootNodeIndex { get; }

    /// <summary>Retained native parent of the named actor root, or minus one; auxiliary roots keep their own native ancestry.</summary>
    internal int AnchorNodeIndex { get; }

    /// <summary>All uniquely named NIF destinations; the retained sample also includes bones without native destinations.</summary>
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
        ValidateBoundWorlds(skeleton, sceneNodes, nodeBones, nodeScales);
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

    /// <summary>Prepares one immutable bone-local pose using a fully validated normal base clip's native binding.</summary>
    /// <param name="baseAnimationFile">The complete normal base animation supplying authored transform and float maps.</param>
    /// <param name="skeletonFile">The caller's explicitly selected, source-bound animation skeleton.</param>
    /// <param name="sceneNodes">Parent-first native actor nodes retaining their original lookup names and uniform scales.</param>
    /// <param name="initialPose">Complete prepared transforms in skeleton bone order, including unmapped bones and raw fourth lanes.</param>
    /// <param name="initialFloatTracks">Initial base float samples in stored track order, not skeleton float-slot order.</param>
    /// <param name="sourceDigest">Nonempty caller identity covering the prepared pose's additional sources and recipe.</param>
    /// <param name="cancellationToken">Cancels source binding and complete pose validation.</param>
    /// <param name="preparedPlayback">Optional immutable source-qualified continuation; selection remains explicit.</param>
    /// <param name="neutralPlaybackUnavailableReason">The source-specific reason timed preparation was refused while retaining a valid still pose.</param>
    /// <returns>A fixed initial-pose binding; source sampling remains available independently.</returns>
    /// <exception cref="ArgumentException">The prepared pose source identity is empty.</exception>
    /// <exception cref="InvalidDataException">The prepared pose is incomplete or contains invalid transform or float lanes.</exception>
    /// <exception cref="NotSupportedException">The base clip requires unsupported native binding behavior.</exception>
    /// <remarks>
    /// This captures a fresh initial generator result. It does not model elapsed-time updates, events,
    /// transitions or cached generator history. Native application still normalizes rotation, copies
    /// translation and retains NIF uniform scale. The full raw prepared lanes are retained unchanged.
    /// </remarks>
    internal static BethesdaViewerHavokAnimation CreateInitialPose(Havok2010Packfile baseAnimationFile,
        Havok2010Packfile skeletonFile, IReadOnlyList<BethesdaViewerNode> sceneNodes,
        ImmutableArray<Havok2010SplineTransform> initialPose, ImmutableArray<float> initialFloatTracks,
        string sourceDigest, CancellationToken cancellationToken = default,
        OriginalSkyrimPoseDefinition? preparedPlayback = null, string? neutralPlaybackUnavailableReason = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceDigest);
        var binding = Create(baseAnimationFile, skeletonFile, sceneNodes, cancellationToken);
        if (initialPose.IsDefault || initialPose.Length != binding.Skeleton.Bones.Length ||
            initialFloatTracks.IsDefault || initialFloatTracks.Length != binding.floatNodes.Length)
        {
            throw new InvalidDataException("An initial HKX pose requires every skeleton bone and exactly the base clip's written float tracks.");
        }
        var transforms = ImmutableArray.CreateBuilder<Havok2010SplineTransform>(binding.trackBones.Length);
        foreach (var bone in binding.trackBones)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var transform = initialPose[bone];
            if (!float.IsFinite(transform.Translation.W) || !float.IsFinite(transform.Scale.W))
            {
                throw new InvalidDataException("An initial HKX transform contains a nonfinite fourth lane.");
            }
            _ = ToMatrix(new Vector3(transform.Translation.X, transform.Translation.Y, transform.Translation.Z),
                transform.Rotation, new Vector3(transform.Scale.X, transform.Scale.Y, transform.Scale.Z));
            transforms.Add(transform);
        }
        var floats = ImmutableArray.CreateBuilder<float>(initialFloatTracks.Length);
        foreach (var value in initialFloatTracks)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!float.IsFinite(value))
            {
                throw new InvalidDataException("An initial HKX float track contains a nonfinite value.");
            }
            floats.Add(value);
        }
        return new BethesdaViewerHavokAnimation(binding.Skeleton, binding.sampler, binding.trackBones,
            binding.nodeBones, binding.floatNodes, binding.nodeScales, binding.RootNodeIndex,
            binding.AnchorNodeIndex, binding.Duration, $"{binding.SourceDigest}:initial-pose:{sourceDigest}",
            new Havok2010SplineSample(transforms.MoveToImmutable(), floats.MoveToImmutable()), preparedPlayback,
            neutralPlaybackUnavailableReason: neutralPlaybackUnavailableReason);
    }

    /// <summary>Returns a node's HKX bone index, or minus one for a retained native attachment.</summary>
    internal int BoneForNode(int nodeIndex) => nodeBones[nodeIndex];

    /// <summary>Samples the unchanged base clip for explicit or static bindings; selected composed playback refuses random-time substitution.</summary>
    internal Havok2010SplineSample SampleSource(float time) => _neutralPlaybackSelected
        ? throw new NotSupportedException("Composed neutral motion requires explicit source-update history; the base clip is not its output.")
        : sampler.Sample(time);

    /// <summary>Applies local rotation/translation to named NIF nodes, retaining their uniform scale; initial-pose mode ignores elapsed time.</summary>
    internal void Evaluate(float time, Span<Matrix4x4> nodeLocals, Span<bool> nodeVisibility)
    {
        if (nodeLocals.Length < NodeCount || nodeVisibility.Length < NodeCount)
        {
            throw new ArgumentException("HKX pose output storage is too small.");
        }
        if (_neutralPlaybackSelected)
            throw new InvalidOperationException("Neutral playback requires the owning evaluator's explicit update history.");
        ApplySample(initialSample ?? SampleSource(time), nodeLocals, nodeVisibility);
    }

    /// <summary>Applies one complete composed sample to both geometry and visibility using the established native binding.</summary>
    internal void ApplySample(Havok2010SplineSample sample, Span<Matrix4x4> nodeLocals, Span<bool> nodeVisibility)
    {
        if (nodeLocals.Length < NodeCount || nodeVisibility.Length < NodeCount ||
            sample.Transforms.Length != trackBones.Length || sample.Floats.Length != floatNodes.Length)
            throw new InvalidDataException("A composed HKX sample must retain its complete source tracks and native destinations.");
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

    /// <summary>Rejects nonfinite native or applied worlds without imposing equality between independently authored rest poses.</summary>
    private static void ValidateBoundWorlds(Havok2010Skeleton skeleton,
        IReadOnlyList<BethesdaViewerNode> nodes, int[] nodeBones, ImmutableArray<float> nodeScales)
    {
        // TESV SetTargetImpl -> CreateBoneMapping resolves names without comparing reference transforms.
        // SyncSceneGraphs then replaces local T/Q directly, retaining the NIF scalar. The authored male
        // behavior rig can therefore drive female geometry (Lydia) without a reference-delta correction.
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
        }
    }
}
