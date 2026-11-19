using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.FaceGen.Tri;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Media.Audio.Lip;

namespace BethesdaMultitool.Core.Actors.Dialogue;

/// <summary>
///     Binds an actor's face parts to their speech morphs and evaluates per-part pre-skin poses from the 33 LIP
///     channel weights (Shared docs/m5-lip-clock-binding.md:94-139).
/// </summary>
/// <remarks>
///     <para>
///         Each part's TRI is bound with <see cref="TriNifBinding.Bind" /> to the one geometry-data block whose exact
///         indexed, oriented topology it matches; a block is never chosen by name, order or vertex count, and two
///         matching blocks are reported ambiguous. Each of the 30 facial channels (tracks 0 to 29) resolves on each part
///         under one explicit <see cref="FaceGenMorphNamePolicy" />; a missing channel on one part says nothing about the
///         actor, and every candidate stays visible. Original Skyrim LE also resolves tracks 30 to 32 by their exact
///         TRI names; absent head morphs have no effect. Other rigs retain these tracks for separate head motion.
///     </para>
///     <para>
///         Evaluation applies the mapped channels' weights through <see cref="TriGeometryBinding.Evaluate" />, which
///         always starts from the part's own rest pose, so a frame never depends on an earlier frame. Poses are in each
///         bound block's local frame, before skinning; normals, skinning and the head transforms are outside this
///         component. The rig is immutable after creation and safe to evaluate from several threads.
///     </para>
/// </remarks>
public sealed class ActorSpeechRig
{
    /// <summary>The common facial channels, before the three source-specific head tracks.</summary>
    public const int FacialChannelCount = 30;

    /// <summary>The bound on geometry-data blocks tried when proving a unique topology match.</summary>
    public const int MaximumGeometryCandidates = 64;

    /// <summary>Bounds the authored-carrier path before allocating its part or pose arrays.</summary>
    internal const int MaximumAuthoredParts = 64;
    internal const long MaximumAuthoredSourceBytes = 128L * 1024 * 1024;

    private readonly ActorSpeechPart[] _parts;
    private readonly ActorSpeechPartKind[][] _carriers;
    private readonly ActorSpeechPart[][] _carrierParts;

    /// <summary>Takes ownership of the bound parts and precomputes which parts carry each channel.</summary>
    private ActorSpeechRig(FaceGenMorphNamePolicy policy, ActorSpeechPart[] parts, bool usesBakedNeutral = false)
    {
        Policy = policy;
        UsesBakedNeutral = usesBakedNeutral;
        _parts = parts;
        _carriers = new ActorSpeechPartKind[ChannelCount][];
        _carrierParts = new ActorSpeechPart[ChannelCount][];
        for (var channel = 0; channel < ChannelCount; channel++)
        {
            var carriers = new List<ActorSpeechPart>();
            foreach (var part in parts)
            {
                if (part.Status == ActorSpeechPartStatus.Bound &&
                    part.Channels[channel].Status == ActorSpeechChannelStatus.Mapped)
                {
                    carriers.Add(part);
                }
            }

            _carrierParts[channel] = carriers.ToArray();
            _carriers[channel] = carriers.Select(part => part.Kind).ToArray();
        }
    }

    /// <summary>The number of weights one sample carries: every LIP track, head transforms included.</summary>
    public static int ChannelCount => LipTimeline.Tracks.Count;

    /// <summary>The naming policy every part's channels were resolved under.</summary>
    public FaceGenMorphNamePolicy Policy { get; }

    /// <summary>The strict original Skyrim source branch keeps baked rest and original dismember partitions.</summary>
    internal bool UsesBakedNeutral { get; }

    /// <summary>Every supplied part in the caller's order, bound or not.</summary>
    public IReadOnlyList<ActorSpeechPart> Parts => _parts;

    /// <summary>Binds every supplied part; a part that cannot be bound is kept with its reason and contributes no pose.</summary>
    /// <param name="sources">One source per part kind.</param>
    /// <param name="policy">The explicit morph naming policy.</param>
    /// <param name="cancellationToken">Cancels binding.</param>
    /// <returns>The rig.</returns>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    /// <exception cref="ArgumentException">A source is null or two sources name the same part kind.</exception>
    public static ActorSpeechRig Create(IReadOnlyList<ActorSpeechPartSource> sources, FaceGenMorphNamePolicy policy,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sources);
        ArgumentNullException.ThrowIfNull(policy);
        cancellationToken.ThrowIfCancellationRequested();
        var kinds = new HashSet<ActorSpeechPartKind>();
        var parts = new ActorSpeechPart[sources.Count];
        for (var index = 0; index < sources.Count; index++)
        {
            var source = sources[index] ?? throw new ArgumentException("The part sources cannot contain null.", nameof(sources));
            if (!kinds.Add(source.Kind))
            {
                throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                    $"The part {source.Kind} is supplied more than once."), nameof(sources));
            }

            parts[index] = BindPart(source, policy, cancellationToken);
        }

        return new ActorSpeechRig(policy, parts);
    }

    /// <summary>Binds only the original Skyrim baked face's differential channels. Statistical records remain
    /// inspectable but cannot drive an actor without an explicitly proved shaped V+K domain.</summary>
    /// <remarks>Matched original TESV restores cached current-local V at 0064487D before expression updates;
    /// 00647FD5/0064813D-006481A3 add weight * scale * signed-int16 to that geometry. This binding does not
    /// establish other HDPT carriers, statistical actor transport, skin timing or a native voice clock.</remarks>
    internal static ActorSpeechRig CreateBakedFace(ActorSpeechPartSource source, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        cancellationToken.ThrowIfCancellationRequested();
        if (source.Kind != ActorSpeechPartKind.Head || source.Shape is not null)
        {
            throw new ArgumentException("A baked face binding requires the head source without additional FaceGen displacements.", nameof(source));
        }
        return new ActorSpeechRig(FaceGenMorphNamePolicy.ExactSource,
            [BindPart(source, FaceGenMorphNamePolicy.ExactSource, cancellationToken, bakedNeutral: true)], usesBakedNeutral: true);
    }

    /// <summary>Binds each actual authored child independently, including several carriers without Fallout roles.</summary>
    internal static ActorSpeechRig CreateBakedParts(IReadOnlyList<ActorSpeechPartSource> sources,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sources);
        cancellationToken.ThrowIfCancellationRequested();
        if (sources.Count > MaximumAuthoredParts)
            throw new NotSupportedException("Original Skyrim expression carriers exceed the supported source-count limit.");
        long bytes = 0;
        var nifs = new HashSet<byte[]>(ReferenceEqualityComparer.Instance);
        for (var index = 0; index < sources.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var source = sources[index] ?? throw new ArgumentException("An authored source cannot be null.", nameof(sources));
            if (nifs.Add(source.NifArray)) bytes = ChargeAuthoredBytes(bytes, source.NifBytes.Length);
            bytes = ChargeAuthoredBytes(bytes, source.TriBytes.Length);
        }
        var shapes = new HashSet<int>();
        var parts = new ActorSpeechPart[sources.Count];
        for (var index = 0; index < sources.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var source = sources[index];
            var authored = source.HeadPart ?? throw new ArgumentException("An authored carrier requires its exact HDPT owner.", nameof(sources));
            if (source.Shape is not null || source.Kind is not (ActorSpeechPartKind.Head or ActorSpeechPartKind.AuthoredHeadPart) ||
                source.Kind == ActorSpeechPartKind.Head && authored.Definition.PartType != SkyrimHeadPartType.Face ||
                !ActorSpeechPartPlanner.HasExactOwner(authored, authored.FormId) ||
                authored.Definition.HasNonAsciiEditorId || authored.Definition.HasMalformedMorphReferences ||
                source.ShapeBlockIndex is not { } shape || source.GeometryBlockIndex is not { } data ||
                !shapes.Add(shape) || FindSourceGeometry(source) != (shape, data))
            {
                throw new NotSupportedException("An authored carrier has an ambiguous owner, child or geometry-data identity.");
            }
            parts[index] = BindPart(source, FaceGenMorphNamePolicy.ExactSource, cancellationToken, bakedNeutral: true);
        }
        return new ActorSpeechRig(FaceGenMorphNamePolicy.ExactSource, parts, usesBakedNeutral: true);

        (int Shape, int Data)? FindSourceGeometry(ActorSpeechPartSource source) =>
            ActorSpeechPartSource.FindBakedGeometry(source.NifArray, source.HeadPart!.Definition.EditorId, cancellationToken);
    }

    /// <summary>Admits a new retained source before its defensive copy or decoded arrays are allocated.</summary>
    internal static long ChargeAuthoredBytes(long retainedBytes, int additionalBytes)
    {
        if (retainedBytes < 0 || additionalBytes < 0 || retainedBytes > MaximumAuthoredSourceBytes - additionalBytes)
            throw new NotSupportedException("Original Skyrim expression sources exceed their aggregate retained-byte limit.");
        return retainedBytes + additionalBytes;
    }

    /// <summary>Retains exact carrier identities; a generic kind never authorizes choosing one of several HDPTs.</summary>
    internal IReadOnlyList<ActorSpeechPart> GetCarrierParts(int channel) => _carrierParts[channel];

    /// <summary>Returns the bound parts on which a channel drives a morph, in the caller's part order.</summary>
    /// <param name="channel">A LIP track index, 0 to 32.</param>
    /// <returns>The carrying parts; empty for a head transform track or a channel no bound part maps.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The channel is outside the LIP tracks.</exception>
    public IReadOnlyList<ActorSpeechPartKind> GetCarriers(int channel)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(channel);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(channel, ChannelCount);
        return _carriers[channel];
    }

    /// <summary>Evaluates every bound part's pose for one sample of the 33 channel weights.</summary>
    /// <param name="weights">The weights in LIP track order; at least <see cref="ChannelCount" /> long, all finite.</param>
    /// <param name="cancellationToken">Cancels the evaluation.</param>
    /// <returns>The poses, the copied weights and the channels that were not applied.</returns>
    /// <exception cref="ArgumentException">The sample is too short or holds a non-finite weight.</exception>
    public ActorSpeechFrame Evaluate(ReadOnlySpan<float> weights, CancellationToken cancellationToken = default)
        => EvaluateCore(weights, null, cancellationToken);

    /// <summary>Evaluates a prepared source's frame without treating standalone diagnostic samples as publishable.</summary>
    internal ActorSpeechFrame EvaluateForSource(ReadOnlySpan<float> weights, long sourceGeneration,
        CancellationToken cancellationToken) => EvaluateCore(weights, sourceGeneration, cancellationToken);

    /// <summary>Owns the evaluated arrays and their exact immutable rig/source provenance.</summary>
    private ActorSpeechFrame EvaluateCore(ReadOnlySpan<float> weights, long? sourceGeneration,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (weights.Length < ChannelCount)
        {
            throw new ArgumentException("A sample must hold one weight per LIP track.", nameof(weights));
        }

        var sample = weights[..ChannelCount].ToArray();
        foreach (var weight in sample)
        {
            if (!float.IsFinite(weight))
            {
                throw new ArgumentException("Every channel weight must be finite.", nameof(weights));
            }
        }

        var poses = new Dictionary<ActorSpeechPart, Vector3[]>();
        var morphChannelCount = UsesBakedNeutral ? ChannelCount : FacialChannelCount;
        var selected = new List<TriMorphWeight>(morphChannelCount);
        foreach (var part in _parts)
        {
            if (part.Status != ActorSpeechPartStatus.Bound)
            {
                continue;
            }

            selected.Clear();
            for (var channel = 0; channel < morphChannelCount; channel++)
            {
                var row = part.Channels[channel];
                if (row.Status == ActorSpeechChannelStatus.Mapped && row.Morph is { } morph && sample[channel] != 0f)
                {
                    selected.Add(new TriMorphWeight(morph, sample[channel]));
                }
            }

            poses.Add(part, part.Evaluate(selected.ToArray(), cancellationToken));
        }

        var unapplied = new List<int>();
        for (var channel = 0; channel < FacialChannelCount; channel++)
        {
            if (sample[channel] != 0f && _carriers[channel].Length == 0)
            {
                unapplied.Add(channel);
            }
        }

        return new ActorSpeechFrame(this, sample, poses, unapplied.ToArray(), sourceGeneration);
    }

    /// <summary>Reads the TRI, resolves its channels, then proves the geometry block and fixes the rest pose.</summary>
    private static ActorSpeechPart BindPart(ActorSpeechPartSource source, FaceGenMorphNamePolicy policy,
        CancellationToken cancellationToken, bool bakedNeutral = false)
    {
        var nifSha = Convert.ToHexString(SHA256.HashData(source.NifBytes.Span));
        var triSha = Convert.ToHexString(SHA256.HashData(source.TriBytes.Span));
        TriDocument document;
        try
        {
            document = TriReader.Read(source.TriBytes.Span, cancellationToken);
        }
        catch (Exception exception) when (exception is InvalidDataException or NotSupportedException)
        {
            return Unbound(source, ActorSpeechPartStatus.Unreadable, "The TRI is unreadable: " + exception.Message,
                nifSha, triSha, null, [], [], [], []);
        }

        var channels = ResolveChannels(document, policy, bakedNeutral);
        var undriven = UndrivenMorphs(document, channels);
        var domainLength = document.Header.VertexCount + document.Header.StatisticalVertexCount;
        if (source.Shape is { } shape && shape.Displacements.Length != domainLength)
        {
            return Unbound(source, ActorSpeechPartStatus.ShapeMismatch, string.Create(CultureInfo.InvariantCulture,
                    $"The shape supplies {shape.Displacements.Length} displacements but the TRI's V+K domain is {domainLength}; no shape is substituted."),
                nifSha, triSha, document, [], [], channels, undriven);
        }

        var reference = ReferenceDomain(document, source.Shape);
        NifInfo? nif;
        try
        {
            nif = NifParser.Parse(source.NifArray);
        }
        catch (Exception exception) when (exception is InvalidDataException or NotSupportedException or ArgumentException)
        {
            return Unbound(source, ActorSpeechPartStatus.Unreadable, "The NIF is unreadable: " + exception.Message,
                nifSha, triSha, document, [], [], channels, undriven);
        }

        if (nif is null || nif.IsBigEndian || bakedNeutral && !SkyrimSpeechGeometry.SupportsProfile(nif))
        {
            return Unbound(source, ActorSpeechPartStatus.Unreadable, nif is null
                    ? "The NIF is not a supported NIF."
                    : bakedNeutral ? "The baked face is not a supported original Skyrim LE or SE NIF profile."
                    : "The NIF is big-endian; the binding accepts only little-endian source geometry.",
                nifSha, triSha, document, [], [], channels, undriven);
        }

        if (CollectCandidates(source, nif, out var tried, out var failure) is { } refusal)
        {
            return Unbound(source, refusal, failure!, nifSha, triSha, document, [], tried, channels, undriven);
        }

        var matches = new List<TriGeometryBinding>();
        string? firstRejection = null;
        foreach (var blockIndex in tried)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                matches.Add(bakedNeutral && nif.BsVersion == 100
                    ? SkyrimSpeechGeometry.BindSpecialEdition(source, nif, nifSha, blockIndex, document, reference,
                        cancellationToken)
                    : TriNifBinding.Bind(source.NifArray, source.NifLocator, blockIndex, document, reference,
                        cancellationToken));
            }
            catch (Exception exception) when (exception is InvalidDataException or NotSupportedException)
            {
                firstRejection ??= string.Create(CultureInfo.InvariantCulture, $"block {blockIndex}: {exception.Message}");
            }
        }

        var matching = matches.Select(static match => match.GeometryBlockIndex).ToArray();
        if (matches.Count == 0)
        {
            var reason = source.GeometryBlockIndex is not null
                ? "The explicitly selected block does not carry the TRI's exact topology (" + firstRejection + ")."
                : string.Create(CultureInfo.InvariantCulture,
                    $"None of the {tried.Length} geometry-data blocks carries the TRI's exact indexed topology (first rejection: {firstRejection ?? "none tried"}).");
            return Unbound(source, ActorSpeechPartStatus.NoGeometryMatch, reason, nifSha, triSha, document, [], tried,
                channels, undriven);
        }

        if (matches.Count > 1)
        {
            return Unbound(source, ActorSpeechPartStatus.AmbiguousGeometry, string.Create(CultureInfo.InvariantCulture,
                    $"Geometry-data blocks {string.Join(", ", matching)} all carry the TRI's topology; none is chosen."),
                nifSha, triSha, document, matching, tried, channels, undriven);
        }

        var binding = matches[0];
        Vector3[]? offsets = null;
        if (source.Shape is not null)
        {
            offsets = source.Shape.Displacements.Span[..document.Header.VertexCount].ToArray();
        }

        var rest = binding.Evaluate([], cancellationToken);
        if (offsets is not null)
        {
            for (var vertex = 0; vertex < rest.Length; vertex++)
            {
                rest[vertex] += offsets[vertex];
            }
        }

        var bound = string.Create(CultureInfo.InvariantCulture,
            $"Block {binding.GeometryBlockIndex} is the only one of {tried.Length} tried that carries the TRI's exact topology.");
        return new ActorSpeechPart(source.Kind, ActorSpeechPartStatus.Bound, bound, source.NifLocator, nifSha,
            source.TriLocator, triSha, document, binding, matching, tried, channels, undriven,
            bakedNeutral ? "Original baked NIF neutral; differential expression channels only; statistical actor domain unproved."
                : source.Shape?.Provenance, rest, offsets, source);
    }

    /// <summary>
    ///     Lists the geometry-data blocks to try: the explicit block alone, or every NiTriShapeData and NiTriStripsData
    ///     block in source order, bounded by <see cref="MaximumGeometryCandidates" />.
    /// </summary>
    /// <returns>Null when the blocks can be tried, else the status that refuses the part, with its reason.</returns>
    private static ActorSpeechPartStatus? CollectCandidates(ActorSpeechPartSource source, NifInfo nif, out int[] tried,
        out string? failure)
    {
        if (source.GeometryBlockIndex is { } explicitIndex)
        {
            tried = [explicitIndex];
            if (explicitIndex < nif.Blocks.Count)
            {
                failure = null;
                return null;
            }

            failure = string.Create(CultureInfo.InvariantCulture,
                $"The explicitly selected block {explicitIndex} is outside the NIF's {nif.Blocks.Count} blocks.");
            return ActorSpeechPartStatus.NoGeometryMatch;
        }

        var candidates = new List<int>();
        for (var index = 0; index < nif.Blocks.Count; index++)
        {
            if (nif.Blocks[index].TypeName is "NiTriShapeData" or "NiTriStripsData" ||
                nif.BsVersion == 100 && nif.Blocks[index].TypeName == "BSDynamicTriShape")
            {
                candidates.Add(index);
            }
        }

        tried = candidates.ToArray();
        if (tried.Length <= MaximumGeometryCandidates)
        {
            failure = null;
            return null;
        }

        failure = string.Create(CultureInfo.InvariantCulture,
            $"The NIF holds {tried.Length} geometry-data blocks, more than the {MaximumGeometryCandidates} this rig proves uniqueness over.");
        return ActorSpeechPartStatus.Unreadable;
    }

    /// <summary>Concatenates the TRI's V base and K statistical coordinates, displaced by the actor shape when supplied.</summary>
    private static Vector3[] ReferenceDomain(TriDocument document, ActorSpeechShape? shape)
    {
        Vector3[] reference = [.. document.Vertices.Span, .. document.StatisticalVertices.Span];
        if (shape is not null)
        {
            var displacements = shape.Displacements.Span;
            for (var index = 0; index < reference.Length; index++)
            {
                reference[index] += displacements[index];
            }
        }

        return reference;
    }

    /// <summary>Resolves the 30 facial channels under the policy and marks the three head transform tracks unsupported.</summary>
    private static ActorSpeechChannelBinding[] ResolveChannels(TriDocument document, FaceGenMorphNamePolicy policy,
        bool bakedNeutral = false)
    {
        var rows = new ActorSpeechChannelBinding[ChannelCount];
        for (var channel = 0; channel < rows.Length; channel++)
        {
            var name = LipTimeline.Tracks[channel].Name;
            // Shipped TESV 1.9.32 binds all 17 modifier names at 005A7870. Vanilla TRI files omit the last three;
            // modded differential head morphs still bind. Baked binding requires LE's exact 20.2.0.7/12/83 profile.
            if (channel >= FacialChannelCount && !bakedNeutral)
            {
                rows[channel] = new ActorSpeechChannelBinding(channel, name,
                    ActorSpeechChannelStatus.HeadTransformUnsupported, null, false, [], [],
                    "A head transform track is not a morph channel; this rig carries its weight but does not apply it.");
                continue;
            }

            var resolution = policy.Resolve(document, name);
            var status = resolution.Status switch
            {
                FaceGenMorphNameStatus.Mapped => ActorSpeechChannelStatus.Mapped,
                FaceGenMorphNameStatus.Ambiguous => ActorSpeechChannelStatus.Ambiguous,
                _ => ActorSpeechChannelStatus.Missing
            };
            var unsupportedStatistical = bakedNeutral && resolution.Morph is { Kind: TriMorphKind.Statistical } &&
                status == ActorSpeechChannelStatus.Mapped;
            if (unsupportedStatistical)
            {
                status = ActorSpeechChannelStatus.StatisticalDomainUnsupported;
            }
            TriMorphReference[] candidates = [.. resolution.CanonicalCandidates, .. resolution.CompatibilityCandidates];
            rows[channel] = new ActorSpeechChannelBinding(channel, name, status,
                unsupportedStatistical ? null : resolution.Morph, resolution.UsedEeCompatibility, candidates,
                resolution.Conflicts.ToArray(), unsupportedStatistical
                    ? "The baked actor has no proved statistical V+K reference domain; this channel is not applied."
                    : resolution.Reason);
        }

        return rows;
    }

    /// <summary>Lists every source morph no channel selects, as family:label in source order.</summary>
    private static string[] UndrivenMorphs(TriDocument document, ActorSpeechChannelBinding[] channels)
    {
        var driven = new HashSet<TriMorphReference>();
        foreach (var row in channels)
        {
            if (row.Morph is { } morph)
            {
                driven.Add(morph);
            }
        }

        var result = new List<string>();
        for (var index = 0; index < document.DifferentialMorphs.Count; index++)
        {
            if (!driven.Contains(new TriMorphReference(TriMorphKind.Differential, index)))
            {
                result.Add("differential:" + document.DifferentialMorphs[index].Label.Text);
            }
        }

        for (var index = 0; index < document.StatisticalMorphs.Count; index++)
        {
            if (!driven.Contains(new TriMorphReference(TriMorphKind.Statistical, index)))
            {
                result.Add("statistical:" + document.StatisticalMorphs[index].Label.Text);
            }
        }

        return result.ToArray();
    }

    /// <summary>Builds a part row that contributes no pose.</summary>
    private static ActorSpeechPart Unbound(ActorSpeechPartSource source, ActorSpeechPartStatus status, string reason,
        string nifSha, string triSha, TriDocument? document, int[] matching, int[] tried,
        ActorSpeechChannelBinding[] channels, string[] undriven) =>
        new(source.Kind, status, reason, source.NifLocator, nifSha, source.TriLocator, triSha, document, null, matching,
            tried, channels, undriven, source.Shape?.Provenance, [], null, source);
}
