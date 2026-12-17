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
    private readonly ImmutableArray<BethesdaViewerHavokAnimation> _fixedAttachments;

    /// <summary>Retains only validated immutable sources and index maps.</summary>
    private BethesdaViewerHavokAnimation(Havok2010Skeleton skeleton, Havok2010SplineSampler sampler,
        ImmutableArray<int> trackBones, ImmutableArray<int> nodeBones, ImmutableArray<int> floatNodes,
        ImmutableArray<float> nodeScales, int rootNode, int anchorNode, float duration, string sourceDigest,
        Havok2010SplineSample? initialSample = null, OriginalSkyrimPoseDefinition? neutralDefinition = null,
        bool neutralPlaybackSelected = false, string? neutralPlaybackUnavailableReason = null,
        ImmutableArray<BethesdaViewerHavokAnimation> fixedAttachments = default)
    {
        _fixedAttachments = fixedAttachments.IsDefault ? [] : fixedAttachments;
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
        BoundNodeIndices = Enumerable.Range(0, nodeBones.Length).Where(WritesNode).ToImmutableArray();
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
            neutralDefinition: _neutralDefinition, neutralPlaybackSelected: true, fixedAttachments: _fixedAttachments);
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
        CancellationToken cancellationToken = default) =>
        CreateCore(animationFile, skeletonFile, sceneNodes, cancellationToken, null);

    /// <summary>Binds either an explicit named clip or a selected character rig whose no-mapper route was qualified.</summary>
    /// <param name="animationFile">Borrowed parsed source containing one animation binding.</param>
    /// <param name="skeletonFile">Borrowed parsed source containing the selected animation rig.</param>
    /// <param name="sceneNodes">Borrowed parent-first destinations retaining exact source lookup names.</param>
    /// <param name="cancellationToken">Cancels topology validation and compressed sampler preparation.</param>
    /// <param name="characterSkeleton">Exact rig object from the selected character, or null to require the clip's authored skeleton name.</param>
    /// <returns>An immutable binding retaining parsed rig and sampler data, with owned destination maps and no archive or GPU ownership.</returns>
    /// <exception cref="ArgumentNullException">A required source or destination list is null.</exception>
    /// <exception cref="InvalidDataException">The source maps, names, topology or transforms cannot bind uniquely and completely.</exception>
    /// <exception cref="NotSupportedException">The clip requires unsupported motion, blend, scale or float-controller behavior.</exception>
    /// <exception cref="OperationCanceledException">The operation was canceled.</exception>
    /// <remarks>Scans source and destination lanes, follows nearest mapped ancestors, prepares the source sampler
    /// and hashes source payloads. Cost depends on source bytes and bone/node counts, with ancestry walks also
    /// bounded by hierarchy depth; map and world-validation storage is linear in those counts.</remarks>
    private static BethesdaViewerHavokAnimation CreateCore(Havok2010Packfile animationFile,
        Havok2010Packfile skeletonFile, IReadOnlyList<BethesdaViewerNode> sceneNodes,
        CancellationToken cancellationToken, Havok2010Skeleton? characterSkeleton)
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
        var skeletons = skeletonFile.Skeletons.Where(value => characterSkeleton is not null
            ? ReferenceEquals(value, characterSkeleton)
            : string.Equals(value.Name, binding.OriginalSkeletonName, StringComparison.Ordinal)).ToArray();
        if (animations.Length != 1 || skeletons.Length != 1 || string.IsNullOrWhiteSpace(binding.OriginalSkeletonName))
        {
            throw new InvalidDataException("HKX animation and named skeleton must resolve uniquely from their authored binding.");
        }
        var animation = animations[0];
        var skeleton = skeletons[0];
        // Fallout 4's standing idles extract a reference frame that never leaves the origin; it moves nothing.
        var extractsMotion = animation.ExtractedMotion is { } motion &&
            !animationFile.ReferenceFrames.Any(frame => frame.Address == motion && frame.StaysStill);
        if (binding.BlendHint != 0 || extractsMotion)
        {
            throw new NotSupportedException("Native explicit HKX playback requires a normal clip without extracted motion.");
        }
        var count = skeleton.Bones.Length;
        if (count == 0 || skeleton.ParentIndices.Length != count || skeleton.ReferencePose.Length != count ||
            animation.TransformTrackCount is 0 || animation.TransformTrackCount > count)
        {
            throw new InvalidDataException("Explicit full-actor playback requires transform tracks for the bones of the HKX skeleton.");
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
        // Dragons and trolls leave a few bones out of their clips. Such a bone keeps the skeleton's reference pose
        // (generateInternal 0xDC4F69 copies an absent bone's reference lanes unchanged).
        var resting = Enumerable.Range(0, count).Except(tracks).ToImmutableArray();
        tracks = tracks.AddRange(resting);
        var restingPose = resting.Select(bone => skeleton.ReferencePose[bone]).Select(static pose =>
            new Havok2010SplineTransform(new Vector4(pose.Translation, pose.TranslationW), pose.Rotation,
                new Vector4(pose.Scale, pose.ScaleW))).ToImmutableArray();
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
            animation.FloatTrackCount, skeleton.FloatSlots.Length);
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
            Havok2010SplineSampler.Create(animation, cancellationToken).WithResting(restingPose), tracks, nodeBones.ToImmutableArray(),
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
        OriginalSkyrimPoseDefinition? preparedPlayback = null, string? neutralPlaybackUnavailableReason = null) =>
        CreateInitialPoseCore(baseAnimationFile, skeletonFile, sceneNodes, initialPose, initialFloatTracks,
            sourceDigest, cancellationToken, preparedPlayback, neutralPlaybackUnavailableReason, null);

    /// <summary>Binds a prepared private character pose without renaming its animation binding or retargeting its bones.</summary>
    /// <param name="pose">Borrowed complete result from private-character startup preparation, including its source identity.</param>
    /// <param name="sceneNodes">Borrowed composed nodes containing that private rig's exact names and ancestry.</param>
    /// <param name="cancellationToken">Cancels binding and complete pose validation.</param>
    /// <returns>A fixed private binding owning destination maps and sampled-lane storage, without a private playback clock.</returns>
    /// <exception cref="ArgumentException">The prepared source identity is empty.</exception>
    /// <exception cref="InvalidDataException">The private rig is not unique or its prepared lanes and destinations cannot bind.</exception>
    /// <exception cref="NotSupportedException">The selected source requires unsupported native binding behavior.</exception>
    /// <exception cref="OperationCanceledException">The operation was canceled.</exception>
    /// <remarks>The caller must use private-character preparation which refuses authored retargeting mappers.
    /// Sources remain immutable and archive ownership stays with the caller. Binding performs the same
    /// source/topology work as <see cref="CreateCore"/>, then copies and validates each prepared pose lane once.</remarks>
    internal static BethesdaViewerHavokAnimation CreateProjectInitialPose(OriginalSkyrimInitialPose pose,
        IReadOnlyList<BethesdaViewerNode> sceneNodes, CancellationToken cancellationToken = default)
    {
        var skeleton = pose.Skeleton.Skeletons.Length == 1 ? pose.Skeleton.Skeletons[0]
            : throw new InvalidDataException("A private character requires one selected rig.");
        return CreateInitialPoseCore(pose.BaseAnimation, pose.Skeleton, sceneNodes, pose.Transforms, pose.Floats,
            pose.SourceDigest, cancellationToken, null, "Private character inputs remain fixed.", skeleton);
    }

    /// <summary>Validates every prepared source lane before sealing a fixed pose.</summary>
    /// <param name="baseAnimationFile">Borrowed parsed base animation supplying track order and binding metadata.</param>
    /// <param name="skeletonFile">Borrowed parsed rig supplying exact bone and float-slot identities.</param>
    /// <param name="sceneNodes">Borrowed parent-first native destinations.</param>
    /// <param name="initialPose">Complete immutable raw bone samples in skeleton order.</param>
    /// <param name="initialFloatTracks">Complete immutable base float samples in stored track order.</param>
    /// <param name="sourceDigest">Nonempty identity of all additional prepared sources and the pose recipe.</param>
    /// <param name="cancellationToken">Cancels source binding and lane validation.</param>
    /// <param name="preparedPlayback">Optional immutable actor continuation; null for private fixed rigs.</param>
    /// <param name="neutralPlaybackUnavailableReason">Explanation retained when continuation is unavailable.</param>
    /// <param name="characterSkeleton">Exact selected private rig, or null for ordinary authored-name binding.</param>
    /// <returns>A new immutable binding with copied fixed sample lanes and shared immutable source/sampler data.</returns>
    /// <exception cref="ArgumentNullException">A required source or destination list is null.</exception>
    /// <exception cref="ArgumentException">The prepared source identity is empty.</exception>
    /// <exception cref="InvalidDataException">Source binding or prepared transform/float lanes are incomplete or invalid.</exception>
    /// <exception cref="NotSupportedException">The base animation requires unsupported native binding behavior.</exception>
    /// <exception cref="OperationCanceledException">The operation was canceled.</exception>
    /// <remarks>Performs <see cref="CreateCore"/> binding, then linear validation and copying of transform/float
    /// lanes and destination-map reconstruction. Inputs are unchanged; no stream, archive or GPU ownership transfers.</remarks>
    private static BethesdaViewerHavokAnimation CreateInitialPoseCore(Havok2010Packfile baseAnimationFile,
        Havok2010Packfile skeletonFile, IReadOnlyList<BethesdaViewerNode> sceneNodes,
        ImmutableArray<Havok2010SplineTransform> initialPose, ImmutableArray<float> initialFloatTracks,
        string sourceDigest, CancellationToken cancellationToken, OriginalSkyrimPoseDefinition? preparedPlayback,
        string? neutralPlaybackUnavailableReason, Havok2010Skeleton? characterSkeleton)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceDigest);
        var binding = CreateCore(baseAnimationFile, skeletonFile, sceneNodes, cancellationToken, characterSkeleton);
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

    /// <summary>Copies this actor binding with one complete, disjoint, fixed private rig under the exact actor mount.</summary>
    /// <param name="attachment">Borrowed immutable fixed binding with its own complete, disjoint destinations.</param>
    /// <param name="sceneNodes">Borrowed parent-first scene used to validate ownership and mount ancestry.</param>
    /// <param name="mountNode">Exact actor-mapped node under which every private destination must descend.</param>
    /// <returns>A new composite retaining shared immutable source data; neither input binding is changed.</returns>
    /// <exception cref="ArgumentNullException">The attachment is null.</exception>
    /// <exception cref="InvalidDataException">Destinations overlap, are incomplete, or escape the supplied mount.</exception>
    /// <exception cref="NotSupportedException">The attachment has clocks, visibility tracks or nested attachments.</exception>
    /// <remarks>Checks each private destination against existing owners and walks its ancestry to the mount,
    /// then rebuilds destination maps for the returned binding. Work scales with private bone count times
    /// hierarchy depth plus scene-node count times attachment count; additional storage is linear in
    /// node/track/attachment counts. No source payload, archive lease or GPU resource is copied or acquired.</remarks>
    internal BethesdaViewerHavokAnimation WithFixedAttachment(BethesdaViewerHavokAnimation attachment,
        IReadOnlyList<BethesdaViewerNode> sceneNodes, int mountNode)
    {
        ArgumentNullException.ThrowIfNull(attachment);
        if (sceneNodes.Count != NodeCount || attachment.NodeCount != NodeCount ||
            (uint)mountNode >= (uint)NodeCount || nodeBones[mountNode] < 0 ||
            attachment.BoundNodeIndices.Length != attachment.Skeleton.Bones.Length ||
            attachment.BoundNodeIndices.Any(WritesNode))
            throw new InvalidDataException("A private rig must completely and exclusively own its node destinations under an actor mount.");
        if (!attachment.IsInitialPose || attachment._neutralDefinition is not null ||
            !attachment.VisibilityNodeIndices.IsEmpty || !attachment._fixedAttachments.IsEmpty)
            throw new NotSupportedException("Only an independently prepared fixed private rig without visibility tracks is supported.");
        foreach (var node in attachment.BoundNodeIndices)
        {
            var ancestor = node;
            while (ancestor != mountNode)
            {
                var parent = sceneNodes[ancestor].ParentIndex ?? -1;
                if (parent < 0 || parent >= ancestor)
                    throw new InvalidDataException("A private rig destination escapes its parent-first actor mount.");
                ancestor = parent;
            }
        }
        return new(Skeleton, sampler, trackBones, nodeBones, floatNodes, nodeScales, RootNodeIndex,
            AnchorNodeIndex, Duration, SourceDigest + ":fixed:" + attachment.SourceDigest, initialSample,
            _neutralDefinition, _neutralPlaybackSelected, NeutralPosePlaybackUnavailableReason,
            [.. _fixedAttachments, attachment]);
    }

    /// <summary>Whether this binding writes a local transform, including explicitly owned private rigs.</summary>
    /// <param name="nodeIndex">Scene destination index in the half-open range zero through <see cref="NodeCount"/>.</param>
    /// <returns>True when the actor or one retained private rig owns the destination's local transform.</returns>
    /// <exception cref="IndexOutOfRangeException">The index is outside this binding's destination extent.</exception>
    /// <remarks>Reads immutable ownership maps without changing them. The actor lookup is constant-time;
    /// a miss scans at most the retained attachment count and does not read source or scene payloads.</remarks>
    internal bool WritesNode(int nodeIndex) => nodeBones[nodeIndex] >= 0 ||
        _fixedAttachments.Any(attachment => attachment.nodeBones[nodeIndex] >= 0);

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
        ApplyLocals(sample, nodeLocals);
        foreach (var attachment in _fixedAttachments)
            attachment.ApplyLocals(attachment.initialSample!, nodeLocals);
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

    /// <summary>Writes only this rig's transforms; private application must not reset actor visibility.</summary>
    /// <param name="sample">Borrowed complete transform sample already validated for this binding's track extent.</param>
    /// <param name="nodeLocals">Caller-owned output storage covering every scene node; only this rig's mapped entries are written.</param>
    /// <exception cref="InvalidDataException">A sampled transform cannot form a finite supported native basis.</exception>
    /// <remarks>The caller validates sample and output extents. Work is linear in transform-track plus scene-node
    /// count, using constant auxiliary storage. Samples are retained unchanged, NIF uniform scale is preserved,
    /// and this method neither resets visibility nor owns the output buffer.</remarks>
    private void ApplyLocals(Havok2010SplineSample sample, Span<Matrix4x4> nodeLocals)
    {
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
    private static ImmutableArray<int> ResolveMap(ImmutableArray<short> stored, int trackCount, int destinationCount)
    {
        if (trackCount < 0 || (!stored.IsEmpty && stored.Length != trackCount))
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

    /// <summary>
    ///     Allows omitted source carriers and auxiliary roots, requiring the same nearest mapped ancestry on both graphs. A node
    ///     with no mapped node below it may hang elsewhere, as the werewolf's magic node does: the game maps by name alone.
    /// </summary>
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
            if (((parentNode < 0) != (parentBone < 0) ||
                 parentNode >= 0 && nodeBones[parentNode] != parentBone) && HasMappedBelow(nodes, nodeBones, node))
            {
                throw new InvalidDataException($"HKX/NIF named ancestry disagrees at '{nodes[node].LookupName}'.");
            }
        }
    }

    private static bool HasMappedBelow(IReadOnlyList<BethesdaViewerNode> nodes, int[] nodeBones, int ancestor)
    {
        for (var node = ancestor + 1; node < nodes.Count; node++)
        {
            for (var above = nodeBones[node] >= 0 ? nodes[node].ParentIndex ?? -1 : -1; above >= ancestor;
                 above = nodes[above].ParentIndex ?? -1)
            {
                if (above == ancestor)
                {
                    return true;
                }
            }
        }
        return false;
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
