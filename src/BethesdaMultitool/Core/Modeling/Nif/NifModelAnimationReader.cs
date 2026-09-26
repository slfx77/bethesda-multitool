using System.Text;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>
///     Cut-1b slices 4 and 6 (plan section 1.6, owner rulings D6, D7 and D11, RE-22): assembles the slice 1, 2, 3 and 5
///     components into Shared clips. One clip per NiControllerSequence, and for a <c>.nif</c> one <c>(controllers)</c>
///     clip for the free-running NiTransformControllers. A component that tests call directly: NifModelReader does not call
///     it until the switch-over (slice 10), so every shipped output is unchanged.
/// </summary>
/// <remarks>
///     <para>Sequence clips (slice 4):</para>
///     <list type="bullet">
///         <item>
///             Order: each NiControllerManager's Controller Sequences list (managers in block order) for a <c>.nif</c>,
///             the footer root order for a <c>.kf</c>. A sequence listed twice is read once, at its first listing; a
///             <c>.nif</c> sequence no manager lists is not read (slice 8 classifies it).
///         </item>
///         <item>Name: the Latin-1 text of the stored Name bytes (empty for the NULL string).</item>
///         <item>
///             Tracks: every controlled block whose Controller Type is exactly the bytes <c>NiTransformController</c>
///             (the engine's own test) maps through slice 2 (<see cref="NifModelInterpolatorChannels" />). Its target binds
///             through slice 3 (<see cref="NifModelTargetNames" />: palette first, then node names, exact bytes), and a
///             target block with several occurrences gives one track per occurrence at that occurrence's node index,
///             occurrence-major, then translation, rotation, scale. A refused channel stays native with its reason and
///             the clip keeps the other tracks; a target that does not bind keeps its interpolator native with the slice-3
///             reason. Every mapped channel becomes a track, NotDriven and Constant included.
///         </item>
///         <item>
///             Clock: slice 2's sequence clock (RE-22 rule 2), on the clip; tracks carry no clock and are not gated on
///             their controller's active bit. An inactive NiControllerManager, or an inactive
///             NiMultiTargetTransformController on its target's controller chain, keeps every sequence it drives native.
///         </item>
///         <item>Events: slice 5 on the sequence's NiTextKeyExtraData, in file order.</item>
///         <item>
///             Source policy: slice 2 (<see cref="NifModelSourcePolicyMapping" />): the controlled block's Priority per
///             track, the Weight and Accum Root Name per clip, provenance Authored. The accumulation root is bound to a
///             node only when its name binds to exactly one occurrence.
///         </item>
///         <item><c>DurationSeconds</c> stays null; the timing says the times are float seconds and invents no rate.</item>
///         <item>
///             D11: the sequence fields (weight, accumulation root, manager ref, text-key ref, each controlled block's
///             priority and five strings) are copied into the clip's extras (<see cref="NifModelAnimationExtras" />) and
///             recorded as a NativeOnly decision on the sequence block (<see cref="NifModelAnimationReasons.SequenceNativeFields" />).
///         </item>
///         <item>
///             RE-21 (settled; it supersedes D7's 'native until RE-21'): NiTransformController controlled blocks that
///             bind one target block collapse to the lowest controlled-block index when their content is identical (the
///             same interpolator block, or interpolators whose mapped channels are bit-identical with none blocked). Each
///             dropped block stays native with <see cref="NifModelAnimationReasons.Collapsed" />, which records the kept
///             index and the multiplicity. Differing content or differing priorities keep the WHOLE sequence native
///             (<see cref="NifModelAnimationReasons.RepeatedDifferingContent" />,
///             <see cref="NifModelAnimationReasons.RepeatedDifferingPriority" />). Bindings whose name does not resolve
///             produce no track and are not grouped. A final guard still refuses tracks that would repeat a (node,
///             property) (<see cref="NifModelAnimationReasons.RepeatedTarget" />), so no clip reaches Shared validation
///             with a repeat and no duplicate is dropped without a recorded decision.
///         </item>
///         <item>
///             A sequence that is admitted becomes a clip even when every one of its channels stays native: the clip then
///             carries its clock, events and policies, and each missing channel is a recorded decision.
///         </item>
///     </list>
///     <para>The <c>(controllers)</c> clip (slice 6, D6, RE-22 rules 1 and 3):</para>
///     <list type="bullet">
///         <item>
///             The NiTransformControllers in block order that are free-running (flags 0x20 clear and no controlled block
///             references them) and active (flags 0x08 set), after the sequences, named exactly
///             <see cref="ControllersClipName" />, bound to their Target block's occurrences.
///         </item>
///         <item>
///             No clip clock; each track carries slice 2's free-running controller clock. A refused clock (inactive,
///             sentinel with a curve, one-sided sentinel, stop before start, cycle 3) keeps the controller native with its
///             reason; the double sentinel without a curve gives no clock and no track (RE-22 rule 3a).
///         </item>
///         <item>
///             Manager-controlled controllers stay native (<see cref="NifModelAnimationReasons.ManagerControlled" />):
///             they bind only through their sequences. Two free-running controllers that would repeat a (node, property)
///             both stay native.
///         </item>
///         <item>No clip at all when no track qualifies.</item>
///     </list>
///     <para>
///         Manager-side state stays native: every NiBlend*Interpolator (<see cref="NifModelAnimationReasons.BlendState" />)
///         and NiMultiTargetTransformController (<see cref="NifModelAnimationReasons.MultiTargetBinding" />).
///     </para>
/// </remarks>
internal sealed class NifModelAnimationReader
{
    /// <summary>The name of the clip that holds the free-running controllers.</summary>
    public const string ControllersClipName = "(controllers)";

    /// <summary>The evidence of every clip's timing (plan section 1.1).</summary>
    public const string TimingEvidence = "NIF key and clock times are float seconds";

    /// <summary>The Controller Type a transform controlled block names, and the embedded controller type slice 6 reads.</summary>
    public const string TransformControllerType = "NiTransformController";

    private const string SequenceType = "NiControllerSequence";
    private const string ManagerType = "NiControllerManager";
    private const string MultiTargetType = "NiMultiTargetTransformController";
    private const string BlendInterpolatorType = "NiBlendInterpolator";
    private const string TextKeysType = "NiTextKeyExtraData";
    private const int NoRef = -1;
    private const int NoOrdinal = -1;

    private static readonly byte[] TransformControllerBytes = Encoding.ASCII.GetBytes(TransformControllerType);

    private readonly NifModelAnimationSource _source;
    private readonly CancellationToken _cancellationToken;
    private readonly List<SceneAnimation> _clips = [];
    private readonly List<NifModelAnimationDisposition> _decisions = [];
    private readonly HashSet<int> _readSequences = [];

    private NifModelAnimationReader(NifModelReadState state, CancellationToken cancellationToken)
    {
        _source = new NifModelAnimationSource(state);
        _cancellationToken = cancellationToken;
    }

    /// <summary>The timing every clip carries: authored float seconds, no frame rate invented.</summary>
    public static SceneAnimationTiming Timing { get; } =
        new(null, null, null, SceneValueProvenance.Authored, TimingEvidence);

    /// <summary>Reads a <c>.nif</c>'s clips: the manager sequences, then the <c>(controllers)</c> clip.</summary>
    /// <param name="state">The read state, as NifModelReader builds it.</param>
    /// <param name="graph">The file's node graph (<see cref="NifModelNodeReader.Read" />).</param>
    /// <param name="cancellationToken">Observed per block, sequence and controlled block.</param>
    /// <returns>The clips and every decision.</returns>
    /// <exception cref="InvalidDataException">A transform static value is malformed (see <see cref="NifModelInterpolatorChannels.Map" />).</exception>
    public static NifModelAnimationResult ReadNif(NifModelReadState state, NifModelNodeGraph graph,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(graph);
        var reader = new NifModelAnimationReader(state, cancellationToken);
        for (var block = 0; block < reader._source.BlockCount; block++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (reader._source.Inherits(block, ManagerType))
            {
                reader.ReadManager(block, graph);
            }
        }

        reader.ReadControllers(graph);
        reader.ClassifyManagerSideState();
        return new NifModelAnimationResult(reader._clips.AsReadOnly(), reader._decisions.AsReadOnly());
    }

    /// <summary>
    ///     Reads a <c>.kf</c>'s clips: its footer-root sequences in footer order, bound within the resolved skeleton
    ///     (slice 3's resolver output). Track node indices are the skeleton graph's.
    /// </summary>
    /// <param name="state">The <c>.kf</c>'s read state (parsed and decoded; a <c>.kf</c> has no scene graph of its own).</param>
    /// <param name="skeleton">The resolved skeleton's node graph.</param>
    /// <param name="cancellationToken">Observed per sequence and controlled block.</param>
    /// <returns>The clips and every decision.</returns>
    /// <exception cref="InvalidDataException">A transform static value is malformed (see <see cref="NifModelInterpolatorChannels.Map" />).</exception>
    public static NifModelAnimationResult ReadKf(NifModelReadState state, NifModelNodeGraph skeleton,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(skeleton);
        var reader = new NifModelAnimationReader(state, cancellationToken);
        var targets = NifModelTargetNames.ForSkeleton(skeleton);
        foreach (var root in state.Footer.Roots)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (reader._source.Is(root, SequenceType) && reader._readSequences.Add(root))
            {
                reader.ReadSequence(root, targets, true, null);
            }
        }

        return new NifModelAnimationResult(reader._clips.AsReadOnly(), reader._decisions.AsReadOnly());
    }

    /// <summary>Reads one NiControllerManager's sequences in list order.</summary>
    private void ReadManager(int manager, NifModelNodeGraph graph)
    {
        if (!_source.TryReadControllerHeader(manager, out var header))
        {
            Decide(manager, NifModelAnimationReasons.ControllerUnreadable,
                NifModelAnimationReasons.ControllerUnreadableCode, manager);
            return;
        }

        if (!_source.TryReadRefs(manager, "Controller Sequences", out var sequences))
        {
            Decide(manager, NifModelAnimationReasons.SequenceListUnreadable,
                NifModelAnimationReasons.SequenceListUnreadableCode, manager);
            return;
        }

        var targets = NifModelTargetNames.ForFile(_source.State, manager, graph);
        var driversActive = header.IsActive && MultiTargetControllersActive(header.TargetRef);
        var palette = _source.Link(manager, "Object Palette");
        var typed = false;
        foreach (var sequence in sequences)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            if (!_source.Is(sequence, SequenceType))
            {
                Decide(manager, NifModelAnimationReasons.SequenceListEntry,
                    NifModelAnimationReasons.SequenceListEntryCode, manager);
                continue;
            }

            if (_readSequences.Add(sequence))
            {
                typed |= ReadSequence(sequence, targets, driversActive, palette);
            }
        }

        if (typed)
        {
            _decisions.Add(Typed(manager, manager, NoOrdinal, null));
        }
        else
        {
            Decide(manager, NifModelAnimationReasons.ManagerNoClip, NifModelAnimationReasons.ManagerNoClipCode,
                manager);
        }
    }

    /// <summary>
    ///     RE-22 rule 1's exception: false when an NiMultiTargetTransformController on the manager target's controller
    ///     chain has its active bit clear.
    /// </summary>
    private bool MultiTargetControllersActive(int target)
    {
        var visited = new HashSet<int>();
        var next = _source.Link(target, "Controller");
        while (next is { } controller && visited.Add(controller))
        {
            if (!_source.TryReadControllerHeader(controller, out var header))
            {
                break;
            }

            if (_source.Is(controller, MultiTargetType) && !header.IsActive)
            {
                return false;
            }

            next = _source.IsBlock(header.NextControllerRef) ? header.NextControllerRef : null;
        }

        return true;
    }

    /// <summary>Reads one sequence; true when it became a clip.</summary>
    private bool ReadSequence(int sequence, NifModelTargetNames targets, bool driversActive, int? palette)
    {
        if (!_source.TryReadSequence(sequence, out var view))
        {
            SequenceNative(sequence, null, NifModelAnimationReasons.SequenceUnreadable,
                NifModelAnimationReasons.SequenceUnreadableCode);
            return false;
        }

        if (!view.TailExact)
        {
            SequenceNative(sequence, view, NifModelAnimationReasons.SequenceNotExact,
                NifModelAnimationReasons.SequenceNotExactCode);
            return false;
        }

        var strings = _source.Strings;
        if (!NifAnimationStrings.TryGetRaw(strings, view.NameIndex, out var nameBytes, out _))
        {
            SequenceNative(sequence, view, NifModelAnimationReasons.SequenceNameUnresolved,
                NifModelAnimationReasons.SequenceNameUnresolvedCode);
            return false;
        }

        var clock = NifModelClockMapping.MapSequence(view, driversActive);
        if (clock.IsBlocked)
        {
            SequenceNative(sequence, view, NifModelAnimationReasons.Reason(clock.Block),
                NifModelAnimationReasons.Code(clock.Block));
            return false;
        }

        if (!float.IsFinite(BitConverter.UInt32BitsToSingle(view.WeightBits)) ||
            !NifAnimationStrings.TryGetRaw(strings, view.AccumRootNameIndex, out var accumulationRoot,
                out var noAccumulationRoot))
        {
            SequenceNative(sequence, view, NifModelAnimationReasons.SequencePolicyUnreadable,
                NifModelAnimationReasons.SequencePolicyUnreadableCode);
            return false;
        }

        var pending = new List<NifModelAnimationDisposition>();
        var bindings = Bind(sequence, view, targets, pending);
        if (!CollapseRepeats(sequence, bindings, pending, out var repeatReason, out var repeatCode))
        {
            SequenceNative(sequence, view, repeatReason, repeatCode);
            return false;
        }

        var tracks = new List<SceneTransformTrack>();
        var sources = new List<(int Source, int Interpolator, SceneTransformProperty Property, int Node)>();
        foreach (var (ordinal, block, match) in bindings)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            if (!match.IsResolved)
            {
                AddNative(pending, BindingBlocks(sequence, block.InterpolatorRef), match.Reason!,
                    NifModelTargetNames.Code(match.Block), sequence, ordinal, null);
                continue;
            }

            if (!_source.IsBlock(block.InterpolatorRef))
            {
                AddNative(pending, [sequence], NifModelAnimationReasons.NoInterpolator,
                    NifModelAnimationReasons.NoInterpolatorCode, sequence, ordinal, null);
                continue;
            }

            if (match.Source == NifModelTargetSource.Palette && palette is { } paletteBlock)
            {
                pending.Add(Typed(paletteBlock, sequence, ordinal, null));
            }

            var channels = NifModelInterpolatorChannels.Map(_source, block.InterpolatorRef);
            AddTracks(channels, match.Occurrences, null, NifModelSourcePolicyMapping.MapTrack(block), sequence,
                ordinal, tracks, sources, pending);
        }

        if (RepeatsComponent(tracks))
        {
            SequenceNative(sequence, view, NifModelAnimationReasons.RepeatedTarget,
                NifModelAnimationReasons.RepeatedTargetCode);
            return false;
        }

        var events = ReadEvents(sequence, view, pending);
        int? accumulationNode = null;
        if (!noAccumulationRoot && targets.Match(accumulationRoot.Span) is { IsResolved: true } root &&
            root.Occurrences.Count == 1)
        {
            accumulationNode = root.Occurrences[0];
        }

        var clip = new SceneAnimation(
            Encoding.Latin1.GetString(nameBytes.Span),
            [],
            NifModelAnimationExtras.ForSequence(sequence, view, strings, sources),
            tracks,
            clock: clock.Clock,
            timing: Timing,
            events: events,
            sourcePolicy: NifModelSourcePolicyMapping.MapSequence(view, strings, accumulationNode));
        _clips.Add(clip);
        _decisions.Add(Typed(sequence, sequence, NoOrdinal, null));
        _decisions.Add(Native(sequence, NifModelAnimationReasons.SequenceNativeFields,
            NifModelAnimationReasons.SequenceNativeFieldsCode, sequence, NoOrdinal, null));
        _decisions.AddRange(pending);
        AddAnimNotes(sequence, view);
        return true;
    }

    /// <summary>
    ///     Selects the transform controlled blocks and binds their targets; the other controlled blocks get their pending
    ///     native decision here.
    /// </summary>
    private List<(int Ordinal, NifControlledBlockView Block, NifModelTargetMatch Match)> Bind(
        int sequence, NifControllerSequenceView view, NifModelTargetNames targets,
        List<NifModelAnimationDisposition> pending)
    {
        var strings = _source.Strings;
        var bindings = new List<(int Ordinal, NifControlledBlockView Block, NifModelTargetMatch Match)>();
        for (var ordinal = 0; ordinal < view.ControlledBlocks.Length; ordinal++)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            var block = view.ControlledBlocks[ordinal];
            if (!NifAnimationStrings.TryGetRaw(strings, block.ControllerTypeIndex, out var controllerType, out _))
            {
                AddNative(pending, BindingBlocks(sequence, block.InterpolatorRef),
                    NifModelAnimationReasons.ControllerTypeUnresolved,
                    NifModelAnimationReasons.ControllerTypeUnresolvedCode, sequence, ordinal, null);
                continue;
            }

            if (!controllerType.Span.SequenceEqual(TransformControllerBytes))
            {
                var covered = _source.IsBlock(block.InterpolatorRef)
                    ? new[] { block.InterpolatorRef }
                    : new[] { sequence };
                AddNative(pending, covered, NifModelAnimationReasons.NotTransformBlock,
                    NifModelAnimationReasons.NotTransformBlockCode, sequence, ordinal, null);
                continue;
            }

            bindings.Add((ordinal, block, targets.Match(block.NodeNameIndex, strings)));
        }

        return bindings;
    }

    /// <summary>
    ///     The blocks a controlled block's native decision covers: its interpolator and the key data it resolves, or the
    ///     sequence itself when the Interpolator ref names no block.
    /// </summary>
    private IReadOnlyList<int> BindingBlocks(int sequence, int interpolator)
    {
        var blocks = _source.InterpolatorBlocks(interpolator);
        return blocks.Count == 0 ? new[] { sequence } : blocks;
    }

    /// <summary>
    ///     RE-21: groups the resolved bindings by target block. A group whose members share one priority and identical
    ///     content keeps its lowest controlled-block index; the others are removed from <paramref name="bindings" /> and
    ///     recorded native with the collapse reason. Returns false, with the reason, when a group differs in priority or
    ///     content, so the caller keeps the whole sequence native.
    /// </summary>
    private bool CollapseRepeats(int sequence,
        List<(int Ordinal, NifControlledBlockView Block, NifModelTargetMatch Match)> bindings,
        List<NifModelAnimationDisposition> pending, out string reason, out string code)
    {
        reason = string.Empty;
        code = string.Empty;
        var groups = new Dictionary<int, List<int>>();
        for (var position = 0; position < bindings.Count; position++)
        {
            if (!bindings[position].Match.IsResolved)
            {
                continue;
            }

            var target = bindings[position].Match.TargetBlock;
            if (!groups.TryGetValue(target, out var positions))
            {
                positions = [];
                groups.Add(target, positions);
            }

            positions.Add(position);
        }

        var dropped = new List<int>();
        foreach (var positions in groups.Values)
        {
            if (positions.Count < 2)
            {
                continue;
            }

            // Bindings are in controlled-block order, so the first position is the lowest index.
            var kept = bindings[positions[0]];
            for (var member = 1; member < positions.Count; member++)
            {
                var other = bindings[positions[member]];
                if (other.Block.Priority != kept.Block.Priority)
                {
                    reason = NifModelAnimationReasons.RepeatedDifferingPriority;
                    code = NifModelAnimationReasons.RepeatedDifferingPriorityCode;
                    return false;
                }

                if (!SameContent(kept.Block.InterpolatorRef, other.Block.InterpolatorRef))
                {
                    reason = NifModelAnimationReasons.RepeatedDifferingContent;
                    code = NifModelAnimationReasons.RepeatedDifferingContentCode;
                    return false;
                }
            }

            for (var member = 1; member < positions.Count; member++)
            {
                var other = bindings[positions[member]];
                // A shared interpolator is typed through the kept block, so the collapse is recorded on the sequence.
                var covered = other.Block.InterpolatorRef == kept.Block.InterpolatorRef
                    ? new[] { sequence }
                    : BindingBlocks(sequence, other.Block.InterpolatorRef);
                AddNative(pending, covered, NifModelAnimationReasons.Collapsed(kept.Ordinal, positions.Count),
                    NifModelAnimationReasons.RepeatedCollapsedCode, sequence, other.Ordinal, null);
                dropped.Add(positions[member]);
            }
        }

        dropped.Sort();
        for (var index = dropped.Count - 1; index >= 0; index--)
        {
            bindings.RemoveAt(dropped[index]);
        }

        return true;
    }

    /// <summary>
    ///     RE-21 step 3: two interpolators are identical when they are one block, or when both map every channel (none
    ///     blocked, neither native) to bit-identical tracks (<see cref="NifModelTrackContent" />). Anything that cannot be
    ///     proven identical counts as different.
    /// </summary>
    private bool SameContent(int first, int second)
    {
        if (first == second)
        {
            return true;
        }

        if (!_source.IsBlock(first) || !_source.IsBlock(second))
        {
            return false;
        }

        var left = NifModelInterpolatorChannels.Map(_source, first);
        var right = NifModelInterpolatorChannels.Map(_source, second);
        if (left.IsNative || right.IsNative || left.Channels.Count != right.Channels.Count)
        {
            return false;
        }

        for (var index = 0; index < left.Channels.Count; index++)
        {
            var (a, b) = (left.Channels[index], right.Channels[index]);
            if (a.IsBlocked || b.IsBlocked || a.Channel is null || b.Channel is null ||
                !NifModelTrackContent.Equal(a.Channel.ToTrack(0), b.Channel.ToTrack(0)))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The guard behind D7: true when two tracks drive one (node, property), which Shared rejects.</summary>
    private static bool RepeatsComponent(IEnumerable<SceneTransformTrack> tracks)
    {
        var seen = new HashSet<(int Node, SceneTransformProperty Property)>();
        foreach (var track in tracks)
        {
            if (!seen.Add((track.NodeIndex, track.Property)))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///     Adds one track per occurrence and mapped channel (occurrence-major, then translation, rotation, scale), and the
    ///     channel decisions for every block the interpolator resolved.
    /// </summary>
    private static void AddTracks(
        NifModelInterpolatorChannels channels,
        IReadOnlyList<int> occurrences,
        SceneAnimationClock? clock,
        SceneAnimationTrackSourcePolicy? policy,
        int source,
        int ordinal,
        List<SceneTransformTrack> tracks,
        List<(int Source, int Interpolator, SceneTransformProperty Property, int Node)> sources,
        List<NifModelAnimationDisposition> pending)
    {
        var entrySource = ordinal == NoOrdinal ? source : ordinal;
        if (channels.IsNative)
        {
            AddNative(pending, channels.Blocks, channels.NativeReason!, channels.NativeCode!, source, ordinal, null);
            return;
        }

        for (var i = 0; i < channels.Channels.Count; i++)
        {
            var property = NifModelInterpolatorChannels.Properties[i];
            var result = channels.Channels[i];
            foreach (var block in channels.Blocks)
            {
                pending.Add(result.IsBlocked
                    ? Native(block, NifModelAnimationReasons.Reason(result.Block),
                        NifModelAnimationReasons.Code(result.Block), source, ordinal, property)
                    : Typed(block, source, ordinal, property));
            }
        }

        foreach (var node in occurrences)
        {
            for (var i = 0; i < channels.Channels.Count; i++)
            {
                if (channels.Channels[i].Channel is not { } channel)
                {
                    continue;
                }

                tracks.Add(channel.ToTrack(node, clock, policy));
                sources.Add((entrySource, channels.Interpolator, channel.Property, node));
            }
        }
    }

    /// <summary>Slice 5: the sequence's text keys as events, in file order; the block's decision goes to pending.</summary>
    private IReadOnlyList<SceneAnimationEvent> ReadEvents(int sequence, NifControllerSequenceView view,
        List<NifModelAnimationDisposition> pending)
    {
        var textKeys = view.TextKeysRef;
        if (textKeys == NoRef)
        {
            return [];
        }

        if (!_source.Is(textKeys, TextKeysType) || !_source.TryReadTextKeys(textKeys, out var keys))
        {
            if (_source.IsBlock(textKeys))
            {
                pending.Add(Native(textKeys, NifModelAnimationReasons.TextKeysUnreadable,
                    NifModelAnimationReasons.TextKeysUnreadableCode, sequence, NoOrdinal, null));
            }

            return [];
        }

        var mapped = NifModelTextKeyEvents.Map(keys, _source.Strings);
        if (mapped.IsBlocked)
        {
            pending.Add(Native(textKeys, NifModelAnimationReasons.Reason(mapped.Block),
                NifModelAnimationReasons.Code(mapped.Block), sequence, NoOrdinal, null));
            return [];
        }

        pending.Add(Typed(textKeys, sequence, NoOrdinal, null));
        return mapped.Events;
    }

    /// <summary>Keeps the whole sequence native: the sequence, every controlled block's interpolator and data, its text keys.</summary>
    private void SequenceNative(int sequence, NifControllerSequenceView? view, string reason, string code)
    {
        _decisions.Add(Native(sequence, reason, code, sequence, NoOrdinal, null));
        if (view is null)
        {
            return;
        }

        for (var ordinal = 0; ordinal < view.ControlledBlocks.Length; ordinal++)
        {
            AddNative(_decisions, _source.InterpolatorBlocks(view.ControlledBlocks[ordinal].InterpolatorRef), reason,
                code, sequence, ordinal, null);
        }

        if (_source.IsBlock(view.TextKeysRef))
        {
            _decisions.Add(Native(view.TextKeysRef, NifModelAnimationReasons.TextKeysOutsideClip,
                NifModelAnimationReasons.TextKeysOutsideClipCode, sequence, NoOrdinal, null));
        }

        AddAnimNotes(sequence, view);
    }

    /// <summary>The sequence's BSAnimNotes stay NativeOnly (slice 5, <see cref="NifModelAnimNotes.Reason" />).</summary>
    private void AddAnimNotes(int sequence, NifControllerSequenceView view)
    {
        foreach (var (block, disposition) in NifModelTextKeyEvents.AnimNotes(view).Dispositions)
        {
            if (_source.IsBlock(block))
            {
                _decisions.Add(new NifModelAnimationDisposition(block, disposition, "animNotes", sequence, NoOrdinal,
                    null));
            }
        }
    }

    /// <summary>Slice 6: the free-running, active NiTransformControllers become one <c>(controllers)</c> clip.</summary>
    private void ReadControllers(NifModelNodeGraph graph)
    {
        var referenced = ReferencedControllers();
        var candidates = new List<(int Controller, NifTimeControllerHeader Header, NifModelInterpolatorChannels Channels,
            IReadOnlyList<int> Occurrences, SceneAnimationClock Clock)>();
        for (var controller = 0; controller < _source.BlockCount; controller++)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            if (!_source.Is(controller, TransformControllerType))
            {
                continue;
            }

            if (ReadCandidate(controller, graph, referenced) is { } candidate)
            {
                candidates.Add(candidate);
            }
        }

        var counts = new Dictionary<(int Node, SceneTransformProperty Property), int>();
        foreach (var candidate in candidates)
        {
            foreach (var key in Components(candidate.Channels, candidate.Occurrences))
            {
                counts[key] = counts.GetValueOrDefault(key) + 1;
            }
        }

        var tracks = new List<SceneTransformTrack>();
        var sources = new List<(int Source, int Interpolator, SceneTransformProperty Property, int Node)>();
        var typed = new List<(int Block, NifTimeControllerHeader Header, int Interpolator)>();
        foreach (var (controller, header, channels, occurrences, clock) in candidates)
        {
            if (Components(channels, occurrences).Any(key => counts[key] > 1))
            {
                _decisions.Add(Native(controller, NifModelAnimationReasons.RepeatedEmbeddedTarget,
                    NifModelAnimationReasons.RepeatedEmbeddedTargetCode, controller, NoOrdinal, null));
                AddNative(_decisions, channels.Blocks, NifModelAnimationReasons.RepeatedEmbeddedTarget,
                    NifModelAnimationReasons.RepeatedEmbeddedTargetCode, controller, NoOrdinal, null);
                continue;
            }

            var before = tracks.Count;
            AddTracks(channels, occurrences, clock, null, controller, NoOrdinal, tracks, sources, _decisions);
            if (tracks.Count > before)
            {
                _decisions.Add(Typed(controller, controller, NoOrdinal, null));
                typed.Add((controller, header, channels.Interpolator));
            }
            else
            {
                // Every channel was refused (a mapped channel on a placed target always gives a track).
                var refused = channels.Channels.First(static result => result.IsBlocked).Block;
                _decisions.Add(Native(controller, NifModelAnimationReasons.Reason(refused),
                    NifModelAnimationReasons.Code(refused), controller, NoOrdinal, null));
            }
        }

        if (tracks.Count == 0)
        {
            return;
        }

        _clips.Add(new SceneAnimation(
            ControllersClipName,
            [],
            NifModelAnimationExtras.ForControllers(typed, sources),
            tracks,
            timing: Timing));
    }

    /// <summary>
    ///     One NiTransformController's candidacy for the <c>(controllers)</c> clip: null (with its native decision) when it
    ///     is manager-controlled, inactive, curve-less, untargeted, native as a whole, or its clock is refused.
    /// </summary>
    private (int Controller, NifTimeControllerHeader Header, NifModelInterpolatorChannels Channels,
        IReadOnlyList<int> Occurrences, SceneAnimationClock Clock)? ReadCandidate(
            int controller, NifModelNodeGraph graph, HashSet<int> referenced)
    {
        if (!_source.TryReadControllerHeader(controller, out var header) ||
            !_source.TryReadInterpolatorRef(controller, out var interpolator))
        {
            Decide(controller, NifModelAnimationReasons.ControllerUnreadable,
                NifModelAnimationReasons.ControllerUnreadableCode, controller);
            return null;
        }

        if (NifModelClockMapping.IsSequenceDriven(header, referenced.Contains(controller)))
        {
            Decide(controller, NifModelAnimationReasons.ManagerControlled,
                NifModelAnimationReasons.ManagerControlledCode, controller);
            return null;
        }

        if (!header.IsActive)
        {
            var inactive = NifModelCurveBlock.InactiveController;
            _decisions.Add(Native(controller, NifModelAnimationReasons.Reason(inactive),
                NifModelAnimationReasons.Code(inactive), controller, NoOrdinal, null));
            AddNative(_decisions, _source.InterpolatorBlocks(interpolator), NifModelAnimationReasons.Reason(inactive),
                NifModelAnimationReasons.Code(inactive), controller, NoOrdinal, null);
            return null;
        }

        if (!_source.IsBlock(interpolator))
        {
            Decide(controller, NifModelAnimationReasons.NoInterpolator, NifModelAnimationReasons.NoInterpolatorCode,
                controller);
            return null;
        }

        var target = header.TargetRef;
        if (!_source.IsBlock(target) || target >= graph.OccurrencesByBlock.Count ||
            graph.OccurrencesByBlock[target].Count == 0)
        {
            Decide(controller, NifModelAnimationReasons.TargetNotPlaced, NifModelAnimationReasons.TargetNotPlacedCode,
                controller);
            AddNative(_decisions, _source.InterpolatorBlocks(interpolator), NifModelAnimationReasons.TargetNotPlaced,
                NifModelAnimationReasons.TargetNotPlacedCode, controller, NoOrdinal, null);
            return null;
        }

        var channels = NifModelInterpolatorChannels.Map(_source, interpolator);
        if (channels.IsNative)
        {
            Decide(controller, channels.NativeReason!, channels.NativeCode!, controller);
            AddNative(_decisions, channels.Blocks, channels.NativeReason!, channels.NativeCode!, controller, NoOrdinal,
                null);
            return null;
        }

        var clock = NifModelClockMapping.MapFreeRunning(header, channels.HasCurve);
        if (clock.IsBlocked || clock.Clock is null)
        {
            var (reason, code) = clock.IsBlocked
                ? (NifModelAnimationReasons.Reason(clock.Block), NifModelAnimationReasons.Code(clock.Block))
                : (NifModelAnimationReasons.SentinelWithoutCurve, NifModelAnimationReasons.SentinelWithoutCurveCode);
            Decide(controller, reason, code, controller);
            AddNative(_decisions, channels.Blocks, reason, code, controller, NoOrdinal, null);
            return null;
        }

        return (controller, header, channels, graph.OccurrencesByBlock[target], clock.Clock);
    }

    /// <summary>Every controller a controlled block of any NiControllerSequence in the file references (RE-22 rule 1).</summary>
    private HashSet<int> ReferencedControllers()
    {
        var referenced = new HashSet<int>();
        for (var block = 0; block < _source.BlockCount; block++)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            if (!_source.Is(block, SequenceType) || !_source.TryReadSequence(block, out var view))
            {
                continue;
            }

            foreach (var controlled in view.ControlledBlocks)
            {
                if (_source.IsBlock(controlled.ControllerRef))
                {
                    referenced.Add(controlled.ControllerRef);
                }
            }
        }

        return referenced;
    }

    /// <summary>The (node, property) pairs a candidate's mapped channels would drive.</summary>
    private static IEnumerable<(int Node, SceneTransformProperty Property)> Components(
        NifModelInterpolatorChannels channels, IReadOnlyList<int> occurrences)
    {
        foreach (var node in occurrences)
        {
            foreach (var result in channels.Channels)
            {
                if (result.Channel is { } channel)
                {
                    yield return (node, channel.Property);
                }
            }
        }
    }

    /// <summary>Plan sections 1.6 and 2.1: manager-side blend interpolators and multi-target controllers stay native.</summary>
    private void ClassifyManagerSideState()
    {
        for (var block = 0; block < _source.BlockCount; block++)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            if (_source.Is(block, MultiTargetType))
            {
                Decide(block, NifModelAnimationReasons.MultiTargetBinding,
                    NifModelAnimationReasons.MultiTargetBindingCode, NoRef);
            }
            else if (_source.Inherits(block, BlendInterpolatorType))
            {
                Decide(block, NifModelAnimationReasons.BlendState, NifModelAnimationReasons.BlendStateCode, NoRef);
            }
        }
    }

    private void Decide(int block, string reason, string code, int source)
    {
        _decisions.Add(Native(block, reason, code, source, NoOrdinal, null));
    }

    private static void AddNative(List<NifModelAnimationDisposition> decisions, IEnumerable<int> blocks, string reason,
        string code, int source, int ordinal, SceneTransformProperty? property)
    {
        foreach (var block in blocks)
        {
            decisions.Add(Native(block, reason, code, source, ordinal, property));
        }
    }

    private static NifModelAnimationDisposition Native(int block, string reason, string code, int source, int ordinal,
        SceneTransformProperty? property)
    {
        return new NifModelAnimationDisposition(block, NifModelBlockDisposition.NativeOnly(reason), code, source,
            ordinal, property);
    }

    private static NifModelAnimationDisposition Typed(int block, int source, int ordinal,
        SceneTransformProperty? property)
    {
        return new NifModelAnimationDisposition(block, NifModelBlockDisposition.Typed,
            NifModelAnimationReasons.TypedCode, source, ordinal, property);
    }
}
