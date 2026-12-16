// SPDX-License-Identifier: 0BSD
using System.Collections.Immutable;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Assets;

namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>Follows a fresh original-Skyrim character graph for an explicitly composed initial preview.</summary>
/// <remarks>
/// This bounded operation follows authored references, startup state IDs, masks and bindings. It is not a gameplay
/// interpreter: no saved state, queued events, transitions, locomotion clock or world-dependent IK is supplied.
/// Unsupported active inputs fail instead of selecting an arbitrary idle or falling back to the bind pose.
/// Startup and layer arithmetic are grounded in TESV.exe 311e71737b597ddc02a8d26d83bb5b0b2896c9041a69f580e1b4de875c4bb8bd:
/// getStartState D92D10, variable linking D96270/D8CF30, actor initialization 7AAB50, and the separately qualified mixers.
/// Special Edition's 64-bit files go through the same operation; only the pointer size and the clip clock differ.
/// </remarks>
internal sealed class OriginalSkyrimInitialPosePreparation
{
    private const int MaximumVisitedGenerators = 512;
    private readonly Havok2010CharacterProject _project;
    private readonly Func<string, Havok2010Packfile> _read;
    private readonly CancellationToken _token;
    private readonly Dictionary<string, Havok2010Packfile> _files = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (sbyte Type, uint Bits)> _variables = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (sbyte Type, uint Bits)> _properties = new(StringComparer.Ordinal);
    private readonly HashSet<(string Path, Havok2010Address Address)> _active = [];
    private readonly List<string> _trace = [];
    private readonly List<string> _playbackTrace = [];
    private readonly HashSet<string> _excluded = new(StringComparer.Ordinal);
    private readonly HashSet<string> _excludedOutputs = new(StringComparer.Ordinal);
    private readonly Havok2010Packfile _rig;
    private readonly Havok2010VariableValueSet _characterValues;
    private Havok2010Skeleton? _skeleton;
    private readonly float _adjustment;
    private readonly int _rightHand;
    private readonly int _leftHand;
    private readonly bool _privateCharacter;
    private readonly bool _sseSources;
    private int _visits;
    private int _graphInstance;
    private int _nextGraphInstance;
    private readonly Dictionary<(int Instance, Havok2010Address Address), Pose> _prepared = [];
    private readonly List<OriginalSkyrimPoseDefinition.Node> _nodes = [];
    private readonly List<OriginalSkyrimPoseDefinition.ClipTiming> _clipTimings = [];
    private readonly HashSet<string> _playbackIssues = new(StringComparer.Ordinal);
    private float _endExclusive = float.PositiveInfinity;
    private bool _frozenIdleRequestEncountered;
    private bool _hasUnqualifiedStateMachine;
    private readonly Dictionary<Havok2010Packfile, string> _stateSourceHashes = [];

    /// <summary>Initializes one fresh pose traversal with the selected character, rig and qualified startup context.</summary>
    /// <param name="project">Owned parsed project and character sources with their resolved relative asset paths.</param>
    /// <param name="read">Reader that returns owned packfiles through the caller's existing source-selection policy.</param>
    /// <param name="adjustment">Qualified finite weapon-adjustment input in the inclusive range zero to one.</param>
    /// <param name="rightHand">Neutral supported right-hand context: empty zero or a sheathed weapon subtype one through eight.</param>
    /// <param name="leftHand">Neutral supported left-hand context: zero or shield context ten.</param>
    /// <param name="token">Cancellation for source acquisition and subsequent traversal.</param>
    /// <param name="privateCharacter">Selects the character-owned rig without actor input overrides or timed continuation.</param>
    /// <exception cref="NotSupportedException">Actor inputs are outside the qualified initial-pose profile.</exception>
    /// <exception cref="InvalidDataException">The selected character's properties or required relationships are malformed or ambiguous.</exception>
    /// <remarks>The instance retains parsed values for this operation, not a source-session lease; the caller owns reader lifetime.</remarks>
    private OriginalSkyrimInitialPosePreparation(Havok2010CharacterProject project,
        Func<string, Havok2010Packfile> read, float adjustment, int rightHand, int leftHand, CancellationToken token,
        bool privateCharacter = false)
    {
        _sseSources = project.ProjectFile.Is64Bit;
        RequireSameLayout(project.CharacterPath, project.CharacterFile);
        _project = project;
        _read = read;
        _token = token;
        if (!float.IsFinite(adjustment) || adjustment is < 0 or > 1 || rightHand is not (0 or 1 or 2 or 3 or 4 or 5 or 6 or 7 or 8) || leftHand is not (0 or 10))
        {
            throw new NotSupportedException("The initial pose requires qualified neutral hands and weapon adjustment.");
        }
        _adjustment = adjustment;
        _rightHand = rightHand;
        _leftHand = leftHand;
        _privateCharacter = privateCharacter;
        _files.Add(project.ProjectPath, project.ProjectFile);
        _files.Add(project.CharacterPath, project.CharacterFile);
        _rig = Read(project.RigPath);
        var character = One(project.CharacterFile.Characters, item => item.Address ==
            Havok2010CharacterProjectResolver.RootVariant(project.CharacterFile, "hkbCharacterData"), "authored character");
        var strings = One(project.CharacterFile.CharacterStrings, item => item.Address == character.StringData, "character strings");
        if (_privateCharacter)
        {
            // TESV D8AA43..D8AA91 allows differing names only through its mapper lookup. The empty
            // character mapper inventory establishes the direct numeric-track path for this operation.
            if (!strings.RetargetingSkeletonMapperFilenames.IsEmpty)
                throw new NotSupportedException("Private startup retargeting skeleton mappers are not qualified.");
            _skeleton = One(_rig.Skeletons, _ => true, "one private character animation skeleton");
            _playbackIssues.Add("Private character inputs are frozen for initial-pose preparation only");
        }
        var values = One(project.CharacterFile.VariableValueSets, item => item.Address == character.CharacterPropertyValues, "character properties");
        _characterValues = values;
        if (strings.CharacterPropertyNames.Length != character.CharacterPropertyInfos.Length ||
            values.WordVariableValues.Length != strings.CharacterPropertyNames.Length)
        { throw new InvalidDataException("Character property names, types and values do not correspond."); }
        for (var index = 0; index < strings.CharacterPropertyNames.Length; index++)
        {
            var name = strings.CharacterPropertyNames[index];
            if (string.IsNullOrWhiteSpace(name) || !_properties.TryAdd(name,
                (character.CharacterPropertyInfos[index].Type, values.WordVariableValues[index])))
            { throw new InvalidDataException("Character property names are absent or duplicated."); }
        }
    }

    /// <summary>Reads every active reference through the same retained asset selection, refusing a failed winning source.</summary>
    internal static OriginalSkyrimInitialPose Prepare(AssetSelectionSession selection, Havok2010CharacterProject project,
        float weaponAdjustment, int rightHandType, int leftHandType, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(selection);
        return Prepare(project, path => Havok2010CharacterProjectResolver.Read(selection, path, cancellationToken).File,
            weaponAdjustment, rightHandType, leftHandType, cancellationToken);
    }

    /// <summary>Evaluates owned typed sources; the supplied reader retains source selection and cancellation semantics.</summary>
    internal static OriginalSkyrimInitialPose Prepare(Havok2010CharacterProject project,
        Func<string, Havok2010Packfile> read, float weaponAdjustment, int rightHandType, int leftHandType,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(read);
        cancellationToken.ThrowIfCancellationRequested();
        return new OriginalSkyrimInitialPosePreparation(project, read, weaponAdjustment, rightHandType, leftHandType,
            cancellationToken).Evaluate();
    }

    /// <summary>Prepares a private character's authored startup through the retained source selection, without actor overrides.</summary>
    /// <param name="selection">Borrowed owner of the winning asset sources and their acquisition lifetime.</param>
    /// <param name="project">Resolved project and character sources belonging to that selection.</param>
    /// <param name="cancellationToken">Cancels source acquisition, traversal and pose preparation.</param>
    /// <returns>An immutable fixed pose with its exact consumed-source identity; no archive lease is transferred.</returns>
    /// <exception cref="ArgumentNullException">The selection or project is null.</exception>
    /// <exception cref="InvalidDataException">A required source, relationship or pose lane is malformed or ambiguous.</exception>
    /// <exception cref="NotSupportedException">The private graph requires retargeting or behavior outside the qualified startup profile.</exception>
    /// <exception cref="OperationCanceledException">The operation was canceled.</exception>
    /// <remarks>The caller retains the selection. Each additional source is parsed once per preparation;
    /// work and temporary storage depend on consumed source bytes, visited generators and pose lanes.
    /// Traversal retains the existing generator limit and source-parser bounds; acquisition failures propagate.</remarks>
    internal static OriginalSkyrimInitialPose PreparePrivate(AssetSelectionSession selection, Havok2010CharacterProject project,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(selection);
        return PreparePrivate(project, path => Havok2010CharacterProjectResolver.Read(selection, path, cancellationToken).File,
            cancellationToken);
    }

    /// <summary>Prepares a complete private character pose using its unique rig and frozen authored inputs; no retargeting or playback is inferred.</summary>
    /// <param name="project">Borrowed immutable project and character sources with resolved relative paths.</param>
    /// <param name="read">Caller-owned reader returning parsed sources under the selected source and cancellation policy.</param>
    /// <param name="cancellationToken">Cancels traversal and complete pose validation.</param>
    /// <returns>A fixed pose retaining immutable parsed sources and sampled lanes, without owning the reader.</returns>
    /// <exception cref="ArgumentNullException">The project or reader is null.</exception>
    /// <exception cref="InvalidDataException">The rig, graph relationships or sampled lanes are malformed or ambiguous.</exception>
    /// <exception cref="NotSupportedException">Retargeting or another unqualified startup operation is required.</exception>
    /// <exception cref="OperationCanceledException">The operation was canceled.</exception>
    /// <remarks>Reader failures propagate. A per-operation dictionary avoids repeated source parsing;
    /// traversal is generator-limited, while sampling and composition scale with visited generators and
    /// bone/float lanes. Parsed source and intermediate pose storage lasts only as long as its owning result or traversal.</remarks>
    internal static OriginalSkyrimInitialPose PreparePrivate(Havok2010CharacterProject project,
        Func<string, Havok2010Packfile> read, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(read);
        cancellationToken.ThrowIfCancellationRequested();
        return new OriginalSkyrimInitialPosePreparation(project, read, 0, 0, 0, cancellationToken,
            privateCharacter: true).Evaluate();
    }

    /// <summary>Evaluates the root graph and seals the complete normal pose with its consumed-source digest.</summary>
    /// <returns>Immutable bone transforms, source float tracks, source identities, traversal trace and explicit exclusions.</returns>
    /// <exception cref="NotSupportedException">The selected graph cannot produce a complete normal pose in skeleton order.</exception>
    /// <exception cref="OperationCanceledException">The operation was canceled.</exception>
    /// <remarks>The digest covers project, character, rig and read graph/clip bytes plus the actor inputs or explicit private context.</remarks>
    private OriginalSkyrimInitialPose Evaluate()
    {
        var pose = Graph(_project.BehaviorPath, root: true);
        // Inspect the complete traversal, including siblings visited after the idle leaf. Edited parent machines
        // can receive the same event through special slots even when their ordinary transition arrays are absent.
        if (_frozenIdleRequestEncountered && _hasUnqualifiedStateMachine)
            _playbackIssues.Add("PickNewIdle continuation requires source-qualified containing state machines");
        if (pose.Binding.BlendHint != 0 || pose.Transforms.Length != Skeleton.Bones.Length ||
            !pose.Binding.TransformTrackToBoneIndices.IsEmpty || pose.BaseFile is null)
        {
            throw new NotSupportedException("The selected initial graph does not produce a complete normal bone pose.");
        }
        var identities = _files.OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase)
            .Select(pair => pair.Key + ":" + Convert.ToHexStringLower(SHA256.HashData(pair.Value.SourceBytes.AsSpan())));
        var inputs = string.Join('\n', identities) + "\n" + (_privateCharacter ? "private-character" :
            _adjustment.ToString("R", CultureInfo.InvariantCulture) + ":" + _rightHand.ToString(CultureInfo.InvariantCulture) +
            ":" + _leftHand.ToString(CultureInfo.InvariantCulture));
        _token.ThrowIfCancellationRequested();
        return new(pose.BaseFile, _rig, pose.Transforms, pose.Floats,
            Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(inputs))),
            [.. _trace], [.. _excluded.Order(StringComparer.Ordinal)])
        {
            UsesSkyrimSpecialEditionSources = _sseSources,
            PreparedPlayback = _playbackIssues.Count == 0 && _endExclusive > 0
                ? new([.. _nodes], [.. _clipTimings], pose.Node, _endExclusive, [.. _trace, .. _playbackTrace], [.. _excluded.Order(StringComparer.Ordinal)])
                : null,
            PlaybackUnavailableReason = string.Join("; ", _playbackIssues.Order(StringComparer.Ordinal))
        };
    }

    /// <summary>Returns a cached owned packfile or reads one additional authored source.</summary>
    /// <param name="path">Resolved asset path, compared without case for the operation's source cache.</param>
    /// <returns>The immutable parsed source retained for this operation.</returns>
    /// <exception cref="NotSupportedException">Reading a new source would exceed the 32-source bound.</exception>
    /// <exception cref="InvalidDataException">The supplied reader returns no packfile.</exception>
    /// <exception cref="OperationCanceledException">The operation was canceled before lookup or acquisition.</exception>
    /// <remarks>Reader failures propagate; this method does not select a lower-priority source or own a stream.</remarks>
    private Havok2010Packfile Read(string path)
    {
        _token.ThrowIfCancellationRequested();
        if (_files.TryGetValue(path, out var found)) { return found; }
        if (_files.Count >= 32) { throw new NotSupportedException("The initial pose exceeds its authored source bound."); }
        var file = _read(path) ?? throw new InvalidDataException("An authored source reader returned no file.");
        RequireSameLayout(path, file);
        _files.Add(path, file);
        return file;
    }

    /// <summary>Refuses a file whose pointer size differs from the project's: one actor cannot mix both editions.</summary>
    /// <param name="path">The file's path, named in the message.</param>
    /// <param name="file">The parsed file.</param>
    /// <exception cref="NotSupportedException">The file belongs to the other edition of the game.</exception>
    private void RequireSameLayout(string path, Havok2010Packfile file)
    {
        if (file.Is64Bit != _sseSources)
        {
            throw new NotSupportedException($"The animation file belongs to the other edition of Skyrim: {path}");
        }
    }

    /// <summary>Links one behavior graph's variables by name and evaluates its authored root generator.</summary>
    /// <param name="path">Resolved behavior-source path within the selected project.</param>
    /// <param name="root">Whether to apply the qualified fresh actor inputs after linking root defaults.</param>
    /// <returns>The selected generator's owned pose.</returns>
    /// <exception cref="InvalidDataException">Graph relationships, variable inventories or linked types disagree.</exception>
    /// <remarks>Previously linked values take precedence over referenced-graph defaults; only the root applies actor input overrides.</remarks>
    private Pose Graph(string path, bool root = false)
    {
        var file = Read(path);
        var address = Havok2010CharacterProjectResolver.RootVariant(file, "hkbBehaviorGraph");
        var graph = One(file.BehaviorGraphs, item => item.Address == address, "behavior root");
        NoBindings(file, graph.VariableBindingSet);
        var data = One(file.BehaviorGraphData, item => item.Address == graph.Data, "behavior data");
        var strings = One(file.BehaviorGraphStrings, item => item.Address == data.StringData, "behavior strings");
        var values = One(file.VariableValueSets, item => item.Address == data.VariableInitialValues, "initial variables");
        if (strings.VariableNames.Length != data.VariableInfos.Length ||
            values.WordVariableValues.Length != strings.VariableNames.Length)
        {
            throw new InvalidDataException("Behavior variable names, types and initial words do not correspond.");
        }
        var localNames = new HashSet<string>(StringComparer.Ordinal);
        for (var index = 0; index < strings.VariableNames.Length; index++)
        {
            var name = strings.VariableNames[index];
            if (string.IsNullOrWhiteSpace(name) || !localNames.Add(name))
            {
                throw new InvalidDataException("Behavior variable names are missing or duplicated.");
            }
            var type = data.VariableInfos[index].Type;
            if (_variables.TryGetValue(name, out var linked))
            {
                if (linked.Type != type) { throw new InvalidDataException("Linked behavior variable types disagree."); }
            }
            else { _variables.Add(name, (type, values.WordVariableValues[index])); }
        }
        if (root && !_privateCharacter)
        {
            ActorInput("i1stPerson", 0); ActorInput("currentDefaultState", 0); ActorInput("iDrunkVariable", 0);
            ActorInput("iSyncIdleLocomotion", 0); ActorInput("iIsInSneak", 0); ActorInput("iSyncTurnState", 1);
            ActorInput("iRightHandType", _rightHand); ActorInput("iLeftHandType", _leftHand);
            if (_variables.ContainsKey("weapAdj")) { SetReal("weapAdj", _adjustment); }
            if (_rightHand == 8 && (!_variables.TryGetValue("IsCastingRight", out var casting) ||
                                    casting.Type != 0 || casting.Bits != 0))
                throw new NotSupportedException("The original staff preview requires an authored noncasting startup context.");
        }
        var previousInstance = _graphInstance;
        _graphInstance = ++_nextGraphInstance;
        try { return Generator(path, file, strings, Required(graph.RootGenerator)); }
        finally { _graphInstance = previousInstance; }
    }

    /// <summary>Dispatches one active authored generator while bounding work and detecting reference cycles.</summary>
    /// <param name="path">Identity of the source containing the generator.</param>
    /// <param name="file">Owned parsed source whose objects and relationships are used.</param>
    /// <param name="names">Variable and character-property names for this behavior graph.</param>
    /// <param name="address">The generator object's required address in <paramref name="file" />.</param>
    /// <returns>The selected generator's immutable sampled or composed pose.</returns>
    /// <exception cref="InvalidDataException">An active path cycles, exceeds 512 visits or has an invalid relationship.</exception>
    /// <exception cref="NotSupportedException">The active generator class or its qualified input profile is unsupported.</exception>
    /// <exception cref="OperationCanceledException">The operation was canceled.</exception>
    /// <remarks>The active-path marker is released even on failure; the trace retains visited source identities.</remarks>
    private Pose Generator(string path, Havok2010Packfile file, Havok2010BehaviorGraphStringData names,
        Havok2010Address address)
    {
        var key = (_graphInstance, address);
        if (_prepared.TryGetValue(key, out var existing)) return existing;
        var result = EvaluateGenerator(path, file, names, address);
        _prepared.Add(key, result);
        return result;
    }

    private Pose EvaluateGenerator(string path, Havok2010Packfile file, Havok2010BehaviorGraphStringData names,
        Havok2010Address address)
    {
        _token.ThrowIfCancellationRequested();
        if (++_visits > MaximumVisitedGenerators || !_active.Add((path, address)))
        {
            throw new InvalidDataException("The selected startup path cycles or exceeds its work bound.");
        }
        try
        {
            var source = One(file.Objects, item => item.Address == address, "generator object");
            _trace.Add($"{path}:{address.SectionIndex}:{address.Offset}:{source.ClassName}");
            switch (source.ClassName)
            {
                case "hkbStateMachine":
                    return State(path, file, names, One(file.StateMachines, item => item.Address == address, "state machine"));
                case "hkbManualSelectorGenerator":
                {
                    var selector = One(file.ManualSelectors, item => item.Address == address, "manual selector");
                    var selected = BoundInteger(file, names, selector.VariableBindingSet, "selectedGeneratorIndex", selector.SelectedGeneratorIndex);
                    if ((uint)selected >= selector.Generators.Length) { throw new InvalidDataException("Selected generator index is out of range."); }
                    return Generator(path, file, names, Required(selector.Generators[selected]));
                }
                case "hkbBehaviorReferenceGenerator":
                {
                    var reference = One(file.BehaviorReferences, item => item.Address == address, "behavior reference");
                    NoBindings(file, reference.VariableBindingSet);
                    var directory = _project.ProjectPath[..(_project.ProjectPath.LastIndexOf('/') + 1)];
                    return Graph(Havok2010CharacterProjectResolver.ReferencePath(directory, reference.BehaviorName));
                }
                case "hkbModifierGenerator":
                {
                    var modifier = One(file.ModifierGenerators, item => item.Address == address, "modifier generator");
                    NoBindings(file, modifier.VariableBindingSet);
                    Modifier(file, names, Required(modifier.Modifier));
                    return Generator(path, file, names, Required(modifier.Generator));
                }
                case "hkbBlenderGenerator":
                    return Blend(path, file, names, One(file.BlenderGenerators, item => item.Address == address, "blender"));
                case "hkbClipGenerator":
                    return Clip(file, One(file.ClipGenerators, item => item.Address == address, "clip"));
                case "BSOffsetAnimationGenerator":
                    return Offset(path, file, names, One(file.OffsetGenerators, item => item.Address == address, "offset generator"));
                case "BSBoneSwitchGenerator":
                    return BoneSwitch(path, file, names, One(file.BoneSwitchGenerators, item => item.Address == address, "bone switch"));
                default: throw new NotSupportedException($"Initial actor pose does not support active generator {source.ClassName}.");
            }
        }
        finally { _active.Remove((path, address)); }
    }

    /// <summary>Selects the single qualified startup state without evaluating events or transitions.</summary>
    /// <param name="path">Identity of the containing behavior source.</param>
    /// <param name="file">Owned state-machine and binding records.</param>
    /// <param name="names">The containing graph's variable-name table.</param>
    /// <param name="machine">The authored state machine to initialize.</param>
    /// <returns>The selected state's generator pose.</returns>
    /// <exception cref="InvalidDataException">State IDs, probabilities or the required unique selected state are invalid.</exception>
    /// <exception cref="NotSupportedException">A custom chooser, startup mode, disabled state or listener is unqualified.</exception>
    /// <remarks>Random startup is admitted only when exactly one enabled state has positive probability; notification events remain explicit exclusions.</remarks>
    private Pose State(string path, Havok2010Packfile file, Havok2010BehaviorGraphStringData names, Havok2010StateMachine machine)
    {
        if (machine.StartStateChooser is not null) { throw new NotSupportedException("A custom startup chooser is not qualified."); }
        var states = machine.States.Select(address => One(file.StateMachineStates,
            item => item.Address == Required(address), "state definition")).ToArray();
        if (states.Select(state => state.StateId).Distinct().Count() != states.Length)
        {
            throw new InvalidDataException("State IDs must be unique in the selected machine.");
        }
        var start = BoundInteger(file, names, machine.VariableBindingSet, "startStateId", machine.StartStateId,
            allowStateOutput: true);
        Havok2010StateMachineStateInfo selected;
        switch (machine.StartStateMode)
        {
            case 0: selected = One(states, state => state.StateId == start, "authored startup state"); break;
            case 1:
                start = Integer(VariableName(names, machine.SyncVariableIndex));
                selected = One(states, state => state.StateId == start, "synchronized startup state"); break;
            case 2:
                if (states.Any(state => !float.IsFinite(state.Probability) || state.Probability < 0))
                { throw new InvalidDataException("Random startup probability is invalid."); }
                selected = One(states, state => state.Enable && state.Probability > 0, "deterministic random startup state"); break;
            default: throw new NotSupportedException("The startup state mode is not qualified.");
        }
        NoBindings(file, selected.VariableBindingSet);
        if (!selected.Enable || !selected.Listeners.IsEmpty)
        { throw new NotSupportedException("The startup state is disabled or has unqualified listeners."); }
        if (!_stateSourceHashes.TryGetValue(file, out var hash))
        {
            hash = Convert.ToHexStringLower(SHA256.HashData(file.SourceBytes.AsSpan()));
            _stateSourceHashes.Add(file, hash);
        }
        var qualifiedState = OriginalSkyrimNeutralStateQualification.MatchesSourceProof(hash, machine.Address, selected.StateId);
        _hasUnqualifiedStateMachine |= !qualifiedState;
        if (selected.Transitions is not null || machine.WildcardTransitions is not null || selected.EnterNotifyEvents is not null)
        {
            if (!qualifiedState)
                _playbackIssues.Add("Selected state transitions lack source-bound pre-event continuation qualification");
            _excluded.Add("Gameplay state transitions and external AI responses; selected actor inputs remain frozen");
        }
        // Initial animation-generator preview does not deliver gameplay notification events or evaluate transitions.
        if (selected.EnterNotifyEvents is not null || selected.ExitNotifyEvents is not null)
        { _excluded.Add("State notification events and gameplay transitions"); }
        return Generator(path, file, names, Required(selected.Generator));
    }

    /// <summary>Samples a qualified clip at its initial crop or frozen private fraction time using its selected animation skeleton.</summary>
    /// <param name="graph">Owned source containing the clip generator and its bindings.</param>
    /// <param name="clip">The authored looping or private user-controlled clip with qualified fresh activation fields.</param>
    /// <returns>Raw sampled transforms and floats with their binding; a normal clip also retains its source file.</returns>
    /// <exception cref="InvalidDataException">A required animation name, binding or skeleton relationship is absent or ambiguous.</exception>
    /// <exception cref="NotSupportedException">Activation, rig, crop, extracted motion, track layout or additive floats are unqualified.</exception>
    /// <remarks>Normal clips must cover every bone in order. Sampling does not normalize rotations or retarget the result.</remarks>
    private Pose Clip(Havok2010Packfile graph, Havok2010ClipGenerator clip)
    {
        NoBindings(graph, clip.VariableBindingSet);
        var userControlled = _privateCharacter && clip.Mode == 2;
        if (clip.Flags != 0 || (clip.Mode != 1 && !userControlled) || clip.StartTime != 0 || clip.PlaybackSpeed != 1 ||
            clip.EnforcedDuration != 0 || clip.AnimationBindingIndex != -1 ||
            !float.IsFinite(clip.CropStartAmountLocalTime) || clip.CropStartAmountLocalTime < 0 ||
            !float.IsFinite(clip.CropEndAmountLocalTime) || clip.CropEndAmountLocalTime < 0)
        { throw new NotSupportedException("The selected clip's initial activation profile is not qualified."); }
        var source = Read(_project.ResolveAnimationPath(clip.AnimationName ?? throw new InvalidDataException("A clip has no binding name.")));
        var binding = One(source.AnimationBindings, _ => true, "clip binding");
        var animation = One(source.SplineAnimations, item => item.Address == binding.Animation, "bound spline animation");
        _skeleton ??= One(_rig.Skeletons, item => item.Name == binding.OriginalSkeletonName, "the clip's authored skeleton");
        if ((!_privateCharacter && binding.OriginalSkeletonName != Skeleton.Name) || animation.ExtractedMotion is not null ||
            (!userControlled && clip.CropStartAmountLocalTime + clip.CropEndAmountLocalTime >= animation.Duration))
        { throw new NotSupportedException("The selected clip has an incompatible rig, motion extraction or crop interval."); }
        if (_privateCharacter && (binding.BlendHint != 0 || animation.TransformTrackCount != Skeleton.Bones.Length ||
            !binding.TransformTrackToBoneIndices.IsEmpty || animation.FloatTrackCount != 0 || !binding.FloatTrackToFloatSlotIndices.IsEmpty))
        { throw new NotSupportedException("Private startup requires a complete normal ordinal pose without float tracks."); }
        var sampleTime = clip.CropStartAmountLocalTime;
        if (userControlled)
        {
            if (!float.IsFinite(clip.UserControlledTimeFraction) || clip.UserControlledTimeFraction is < 0 or > 1 ||
                !float.IsFinite(animation.Duration) || animation.Duration <= 0 ||
                clip.CropStartAmountLocalTime > animation.Duration || clip.CropEndAmountLocalTime > animation.Duration)
            { throw new NotSupportedException("The private user-controlled clip has an invalid fraction or crop bounds."); }
            // TESV D875A0/D88BF4: duration is rounded to a real before fraction multiplication;
            // activation uses the authored fraction, without advancing a playback clock.
            var duration = (float)Math.Max(0d, (double)animation.Duration -
                ((double)clip.CropStartAmountLocalTime + clip.CropEndAmountLocalTime));
            sampleTime = (float)((double)clip.CropStartAmountLocalTime + clip.UserControlledTimeFraction * (double)duration);
        }
        var sampler = Havok2010SplineSampler.Create(animation, _token);
        var sample = sampler.Sample(sampleTime, _token);
        var firstEventTime = userControlled ? float.PositiveInfinity : QualifyClipPlayback(graph, source, clip, animation);
        _playbackTrace.Add("clip:" + _project.ResolveAnimationPath(clip.AnimationName));
        if (binding.BlendHint == 0 && (sample.Transforms.Length != Skeleton.Bones.Length || !binding.TransformTrackToBoneIndices.IsEmpty))
        { throw new NotSupportedException("The normal startup clip must cover the complete authored skeleton in bone order."); }
        if (binding.BlendHint == 1 && (!sample.Floats.IsEmpty || !binding.FloatTrackToFloatSlotIndices.IsEmpty))
        { throw new NotSupportedException("Additive float tracks require their own qualified blend semantics."); }
        var clock = _clipTimings.Count;
        _clipTimings.Add(new(animation.Duration, clip.CropStartAmountLocalTime, clip.CropEndAmountLocalTime, firstEventTime,
            _sseSources ? SkyrimClipClockProfile.SkyrimSpecialEdition : SkyrimClipClockProfile.OriginalSkyrim));
        return new(sample.Transforms, binding, sample.Floats, binding.BlendHint == 0 ? source : null,
            AddNode(new OriginalSkyrimPoseDefinition.ClipNode(sampler, clock)));
    }

    /// <summary>Mixes active authored children in stored order with their bound weights and optional bone masks.</summary>
    /// <param name="path">Identity of the containing behavior source.</param>
    /// <param name="file">Owned blender, child and mask records.</param>
    /// <param name="names">The containing graph's variable-name table.</param>
    /// <param name="blend">The qualified normal-mode blender definition.</param>
    /// <returns>A dense mixed transform pose retaining the compatible normal child's float tracks and source.</returns>
    /// <exception cref="InvalidDataException">An active weight is nonfinite or a required relationship is invalid.</exception>
    /// <exception cref="NotSupportedException">Blender flags, bindings, missing normal output or distinct normal float channels are unqualified.</exception>
    /// <remarks>Weights at or below the native epsilon are skipped before child traversal; transform arithmetic belongs to the qualified pose mixer.</remarks>
    private Pose Blend(string path, Havok2010Packfile file, Havok2010BehaviorGraphStringData names, Havok2010BlenderGenerator blend)
    {
        NoBindings(file, blend.VariableBindingSet);
        if (blend.Flags != 0 || blend.SubtractLastChild) { throw new NotSupportedException("The blender mode is not qualified."); }
        var layers = ImmutableArray.CreateBuilder<Havok2010PoseLayer>();
        var preparedLayers = ImmutableArray.CreateBuilder<OriginalSkyrimPoseDefinition.Layer>();
        if (blend.IndexOfSyncMasterChild != -1) _playbackIssues.Add("Blender synchronization master is outside the untimed-master neutral profile");
        Pose? normal = null;
        foreach (var address in blend.Children)
        {
            _token.ThrowIfCancellationRequested();
            var child = One(file.BlenderChildren, item => item.Address == Required(address), "blender child");
            var weight = BoundReal(file, names, child.VariableBindingSet, "weight", child.Weight);
            if (!float.IsFinite(weight)) { throw new InvalidDataException("A child weight is not finite."); }
            if (weight <= 1.1920928955078125e-7f) { continue; }
            var pose = Generator(path, file, names, Required(child.Generator));
            ImmutableArray<float> mask = [];
            if (child.BoneWeights is { } weights)
            {
                var storedMask = One(file.BoneWeightArrays, item => item.Address == weights, "bone mask");
                NoBindings(file, storedMask.VariableBindingSet);
                mask = storedMask.Weights;
            }
            layers.Add(new(pose.Transforms, pose.Binding, weight, mask));
            preparedLayers.Add(new(pose.Node, pose.Binding, weight, mask));
            if (pose.Binding.BlendHint == 0)
            {
                if (normal is not null && (normal.BaseFile != pose.BaseFile || !normal.Floats.SequenceEqual(pose.Floats)))
                { throw new NotSupportedException("Different active normal float channels require independent blend qualification."); }
                normal = pose;
            }
        }
        if (normal is null) { throw new NotSupportedException("The initial actor pose has no active normal child."); }
        var result = Havok2010PoseMixer.MixTransforms(Skeleton.ReferencePose, layers.ToImmutable(),
            blend.ReferencePoseWeightThreshold, _token);
        return normal with { Transforms = result, Binding = normal.Binding with { TransformTrackToBoneIndices = [] },
            Node = AddNode(new OriginalSkyrimPoseDefinition.BlendNode(preparedLayers.ToImmutable(), normal.Node,
                Skeleton.ReferencePose, blend.ReferencePoseWeightThreshold)) };
    }

    /// <summary>Applies the qualified fresh offset-clip operation to the default generator's normal pose.</summary>
    /// <param name="path">Identity of the containing behavior source.</param>
    /// <param name="file">Owned offset-generator and clip records.</param>
    /// <param name="names">The containing graph's variable-name table.</param>
    /// <param name="offset">The authored offset wrapper and its range and bound adjustment.</param>
    /// <returns>A new transform pose retaining the default output's binding, floats and source.</returns>
    /// <exception cref="InvalidDataException">Required offset sources or relationships are invalid.</exception>
    /// <exception cref="NotSupportedException">Clip activation, normal basis, skeleton or offset arithmetic inputs are unqualified.</exception>
    /// <remarks>All basis bones are valid here; no dynamic cached offset history is reconstructed.</remarks>
    private Pose Offset(string path, Havok2010Packfile file, Havok2010BehaviorGraphStringData names, Havok2010OffsetAnimationGenerator offset)
    {
        var variable = BoundReal(file, names, offset.VariableBindingSet, "fOffsetVariable", offset.OffsetVariable);
        var basis = Generator(path, file, names, Required(offset.DefaultGenerator));
        var clip = One(file.ClipGenerators, item => item.Address == offset.OffsetClipGenerator, "offset clip");
        NoBindings(file, clip.VariableBindingSet);
        if (clip.Triggers is not null || clip.CropStartAmountLocalTime != 0 || clip.CropEndAmountLocalTime != 0 ||
            clip.StartTime != 0 || clip.PlaybackSpeed != 1 || clip.EnforcedDuration != 0 ||
            clip.UserControlledTimeFraction != 0 || clip.AnimationBindingIndex != -1 || clip.Mode != 2 || clip.Flags != 0)
        { throw new NotSupportedException("The fresh offset clip profile is not qualified."); }
        var source = Read(_project.ResolveAnimationPath(clip.AnimationName ?? throw new InvalidDataException("Offset clip binding is absent.")));
        var binding = One(source.AnimationBindings, _ => true, "offset binding");
        var animation = One(source.SplineAnimations, item => item.Address == binding.Animation, "offset animation");
        if (basis.Binding.BlendHint != 0 || basis.Transforms.Length != Skeleton.Bones.Length ||
            binding.OriginalSkeletonName != Skeleton.Name)
        { throw new NotSupportedException("The offset wrapper requires a complete normal pose and matching skeleton."); }
        var offsetPose = Havok2010OffsetPose.Create(animation, binding, _token);
        ImmutableArray<bool> presence = [.. Enumerable.Repeat(true, basis.Transforms.Length)];
        var result = offsetPose.ApplyFresh(basis.Transforms, presence, variable, offset.OffsetRangeStart, offset.OffsetRangeEnd, _token);
        return basis with { Transforms = result,
            Node = AddNode(new OriginalSkyrimPoseDefinition.OffsetNode(basis.Node, offsetPose, presence, variable,
                offset.OffsetRangeStart, offset.OffsetRangeEnd)) };
    }

    /// <summary>Replaces default-pose translation and rotation under each authored binary mask in child order.</summary>
    /// <param name="path">Identity of the containing behavior source.</param>
    /// <param name="file">Owned switch, child and inline-mask records.</param>
    /// <param name="names">The containing graph's variable and character-property names.</param>
    /// <param name="boneSwitch">The switch with its default generator and ordered children.</param>
    /// <returns>A new pose retaining default scales, float tracks, binding and source.</returns>
    /// <exception cref="NotSupportedException">A pose is not complete normal bone order, or a mask is short, nonfinite or nonbinary.</exception>
    /// <remarks>Selected translation and rotation components are copied raw; there is no weighting or quaternion normalization.</remarks>
    private Pose BoneSwitch(string path, Havok2010Packfile file, Havok2010BehaviorGraphStringData names,
        Havok2010BoneSwitchGenerator boneSwitch)
    {
        NoBindings(file, boneSwitch.VariableBindingSet);
        var basis = Generator(path, file, names, Required(boneSwitch.DefaultGenerator));
        RequireCompleteNormal(basis);
        var transforms = basis.Transforms.ToBuilder();
        var replacements = ImmutableArray.CreateBuilder<OriginalSkyrimPoseDefinition.Replacement>();
        foreach (var address in boneSwitch.Children)
        {
            _token.ThrowIfCancellationRequested();
            var child = One(file.BoneSwitchChildren, item => item.Address == Required(address), "bone-switch child");
            var mask = BoneSwitchMask(file, names, child);
            if (mask.Length < transforms.Count || mask.Any(weight => !float.IsFinite(weight) || weight is not (0 or 1)))
            { throw new NotSupportedException("The initial bone switch requires a complete binary bone mask."); }
            var replacement = Generator(path, file, names, Required(child.Generator));
            RequireCompleteNormal(replacement);
            replacements.Add(new(replacement.Node, mask));
            // TESV D99AE0 copies the default output. DC5D30 then replaces only translation
            // and rotation for positive-mask, valid child bones. Full normal bone-order
            // clips qualify every bone here; sparse/additive outputs remain unsupported.
            // Scale and all float tracks retain the default output, without interpolation
            // or quaternion normalization (scalar loop DC6021..DC606A).
            for (var index = 0; index < transforms.Count; index++)
            {
                if (mask[index] > 0)
                {
                    transforms[index] = transforms[index] with
                    {
                        Translation = replacement.Transforms[index].Translation,
                        Rotation = replacement.Transforms[index].Rotation
                    };
                }
            }
        }
        return basis with { Transforms = transforms.ToImmutable(),
            Node = AddNode(new OriginalSkyrimPoseDefinition.BoneSwitchNode(basis.Node, replacements.ToImmutable())) };
    }

    private int AddNode(OriginalSkyrimPoseDefinition.Node node)
    {
        var index = _nodes.Count;
        _nodes.Add(node);
        return index;
    }

    private float QualifyClipPlayback(Havok2010Packfile graph, Havok2010Packfile source,
        Havok2010ClipGenerator clip, Havok2010SplineAnimation animation)
    {
        if (animation.AnnotationTracks.Any(track => !track.Annotations.IsEmpty))
            _playbackIssues.Add("Animation annotation events require independent continuation qualification");
        if (clip.Triggers is not { } address) return float.PositiveInfinity;
        var arrays = graph.ClipTriggerArrays.Where(item => item.Address == address).ToArray();
        if (arrays.Length != 1)
        {
            _playbackIssues.Add("Active clip triggers are not fully decoded");
            return 0;
        }
        if (!_stateSourceHashes.TryGetValue(graph, out var graphHash))
        {
            graphHash = Convert.ToHexStringLower(SHA256.HashData(graph.SourceBytes.AsSpan()));
            _stateSourceHashes.Add(graph, graphHash);
        }
        var animationHash = Convert.ToHexStringLower(SHA256.HashData(source.SourceBytes.AsSpan()));
        var eventName = graph.BehaviorGraphStrings.Length == 1 && graph.BehaviorGraphStrings[0].EventNames.Length > 2
            ? graph.BehaviorGraphStrings[0].EventNames[2] : null;
        if (OriginalSkyrimNeutralStateQualification.MatchesFrozenIdleRequest(graphHash, animationHash,
                clip, arrays[0], animation.Duration, eventName))
        {
            _frozenIdleRequestEncountered = true;
            _playbackTrace.Add("PickNewIdle: source-qualified external request; selected leaf clocks continue with frozen actor inputs");
            _excluded.Add("PickNewIdle AI response and subsequent state changes; no crossfade or new idle is synthesized");
            return float.PositiveInfinity;
        }
        var firstEvent = float.PositiveInfinity;
        foreach (var trigger in arrays[0].Triggers)
        {
            if (!float.IsFinite(trigger.LocalTime) || trigger.Acyclic || trigger.IsAnnotation || trigger.Payload is not null)
            {
                _playbackIssues.Add("Active clip trigger semantics are outside the qualified neutral profile");
                continue;
            }
            // TESV hkbClipTrigger::getTriggerTime D63690: relative end time, then clamp to source duration.
            // Exact qualified requests returned above; every remaining trigger retains its finite stop boundary.
            var time = Math.Clamp(trigger.RelativeToEndOfClip ? animation.Duration + trigger.LocalTime : trigger.LocalTime,
                0, animation.Duration);
            var elapsed = time - clip.CropStartAmountLocalTime;
            if (elapsed <= 0) _playbackIssues.Add("An active clip event is due at activation");
            else if (time <= animation.Duration - clip.CropEndAmountLocalTime)
            {
                _endExclusive = Math.Min(_endExclusive, elapsed);
                firstEvent = Math.Min(firstEvent, time);
            }
        }
        _excluded.Add("Unhandled clip-trigger delivery; timed preview stops before the first unqualified event");
        return firstEvent;
    }

    /// <summary>Resolves a switch mask from inline storage or the selected character's named pointer property.</summary>
    /// <param name="file">Owned graph source containing the child and any inline mask.</param>
    /// <param name="names">The graph's character-property-name table.</param>
    /// <param name="child">The switch child and optional mask-property binding.</param>
    /// <returns>The immutable authored mask values; the switch caller validates their admitted numeric profile.</returns>
    /// <exception cref="NotSupportedException">The active binding is not a qualified named character pointer property.</exception>
    /// <exception cref="InvalidDataException">The pointer index or required mask relationship is invalid.</exception>
    /// <remarks>A property-bound address belongs to the character file, not the graph file that supplied the binding.</remarks>
    private ImmutableArray<float> BoneSwitchMask(Havok2010Packfile file, Havok2010BehaviorGraphStringData names,
        Havok2010BoneSwitchGeneratorBoneData child)
    {
        var binding = Binding(file, names, child.VariableBindingSet, "spBoneWeight");
        var owner = file;
        var address = child.BoneWeights;
        if (binding is not null)
        {
            if (binding.BindingType != 1 || (uint)binding.VariableIndex >= names.CharacterPropertyNames.Length ||
                names.CharacterPropertyNames[binding.VariableIndex] is not { } name ||
                !_properties.TryGetValue(name, out var property) || property.Type != 5)
            { throw new NotSupportedException("A bone-switch mask requires a named character pointer property."); }
            if (property.Bits >= _characterValues.VariantVariableValues.Length)
            { throw new InvalidDataException("The character mask pointer index is out of range."); }
            address = _characterValues.VariantVariableValues[(int)property.Bits];
            owner = _project.CharacterFile;
        }
        var mask = One(owner.BoneWeightArrays, item => item.Address == Required(address), "bone-switch mask");
        NoBindings(owner, mask.VariableBindingSet);
        return mask.Weights;
    }

    /// <summary>Admits only a dense normal pose whose transforms are already in the selected skeleton's order.</summary>
    /// <param name="pose">The sampled or composed child output to validate.</param>
    /// <exception cref="NotSupportedException">The binding is additive or mapped, the bone count differs, or the normal source file is absent.</exception>
    private void RequireCompleteNormal(Pose pose)
    {
        if (pose.Binding.BlendHint != 0 || !pose.Binding.TransformTrackToBoneIndices.IsEmpty ||
            pose.Transforms.Length != Skeleton.Bones.Length || pose.BaseFile is null)
        { throw new NotSupportedException("The initial bone switch requires complete normal poses in bone order."); }
    }

    /// <summary>Processes qualified startup modifiers and records unsupported gameplay-output exclusions explicitly.</summary>
    /// <param name="file">Owned source containing the modifier, its bindings and expressions.</param>
    /// <param name="names">Variable and character-property names for the containing graph.</param>
    /// <param name="address">The required modifier object's address.</param>
    /// <param name="depth">Current modifier-list nesting depth, bounded to sixteen.</param>
    /// <exception cref="InvalidDataException">Nesting, relationships, expression destinations or output variable types are invalid.</exception>
    /// <exception cref="NotSupportedException">An active modifier, expression or binding is outside the qualified startup profile.</exception>
    /// <exception cref="OperationCanceledException">The operation was canceled.</exception>
    /// <remarks>
    ///     Only the two witnessed body-weight expressions update pose inputs. The outputs of other expressions and of activity
    ///     modifiers are tracked, so that a pose that depends on one is refused.
    /// </remarks>
    private void Modifier(Havok2010Packfile file, Havok2010BehaviorGraphStringData names, Havok2010Address address, int depth = 0)
    {
        _token.ThrowIfCancellationRequested();
        if (depth > 16) { throw new InvalidDataException("Modifier nesting exceeds the initial-pose bound."); }
        var source = One(file.Objects, item => item.Address == address, "modifier object");
        if (source.ClassName == "hkbModifierList")
        {
            var list = One(file.ModifierLists, item => item.Address == address, "modifier list");
            if (BoundInteger(file, names, list.VariableBindingSet, "enable", list.Enable ? 1 : 0) == 0) { return; }
            foreach (var child in list.Modifiers) { Modifier(file, names, Required(child), depth + 1); }
            return;
        }
        if (source.ClassName == "hkbEvaluateExpressionModifier")
        {
            var modifier = One(file.ExpressionModifiers, item => item.Address == address, "expression modifier");
            if (BoundInteger(file, names, modifier.VariableBindingSet, "enable", modifier.Enable ? 1 : 0) == 0) { return; }
            var expressions = One(file.ExpressionArrays, item => item.Address == modifier.Expressions, "expression array");
            foreach (var expression in expressions.Expressions)
            {
                var compact = string.Concat((expression.Expression ?? "").Where(character => !char.IsWhiteSpace(character)));
                if (compact is not ("bodyMorphWeight=clamp((1-2*weapAdj),0,1)" or "bodyMorphMuscular=clamp((2*weapAdj),0,1)"))
                {
                    ExcludeExpression(names, compact, expression.AssignmentVariableIndex);
                    continue;
                }
                var (target, value) = compact[..compact.IndexOf('=', StringComparison.Ordinal)] switch
                {
                    "bodyMorphWeight" => ("bodyMorphWeight", Math.Clamp(1 - 2 * Real("weapAdj"), 0, 1)),
                    _ => ("bodyMorphMuscular", Math.Clamp(2 * Real("weapAdj"), 0, 1))
                };
                if ((expression.AssignmentVariableIndex != -1 && VariableName(names, expression.AssignmentVariableIndex) != target) ||
                    expression.AssignmentEventIndex != -1)
                { throw new InvalidDataException("The expression assignment does not match its authored destination."); }
                SetReal(target, value);
            }
            return;
        }
        if (source.ClassName == "BSIsActiveModifier")
        {
            if (source.Signature != 0xb0fde45a)
            {
                throw new NotSupportedException("The activity modifier layout is not qualified for the initial pose.");
            }
            // Pinned hkbBindable declares +8 on x86 and +16 on x64; every file of one actor has the same layout.
            var slot = new Havok2010Address(address.SectionIndex, checked(address.Offset + (_sseSources ? 16 : 8)));
            var target = One(file.PointerFixups, fixup => fixup.Source == slot, "the activity modifier binding pointer").Target;
            var set = One(file.VariableBindingSets, item => item.Address == target, "activity modifier bindings");
            var output = One(set.Bindings, _ => true, "one activity output binding");
            if (output.MemberPath != "bIsActive0" || output.BindingType != 0 || output.BitIndex != -1)
            {
                throw new NotSupportedException("The activity modifier has an unqualified output binding.");
            }
            var name = VariableName(names, output.VariableIndex);
            if (!_variables.TryGetValue(name, out var variable) || variable.Type != 0)
            {
                throw new InvalidDataException("The activity output must name a linked Boolean variable.");
            }
            _excludedOutputs.Add(name);
            _excluded.Add(source.ClassName);
            return;
        }
        // These modifiers have external gameplay/world inputs. Retain the limitation explicitly; never claim
        // that they are no-ops or that this initial animation-generator pose equals a running actor's final pose.
        if (source.ClassName is "BSSpeedSamplerModifier" or "BSLookAtModifier" or "hkbKeyframeBonesModifier" or
            "hkbRigidBodyRagdollControlsModifier" or "hkbFootIkControlsModifier" or "BSEventOnFalseToTrueModifier" or
            // They wait for an event, or count the time: nothing of either has happened when a creature starts.
            "hkbEventDrivenModifier" or "BSGetTimeStepModifier" or "BSModifyOnceModifier")
        {
            _excluded.Add(source.ClassName);
            return;
        }
        throw new NotSupportedException($"Initial actor pose does not qualify modifier {source.ClassName}.");
    }

    /// <summary>Leaves out an expression that is not evaluated, and remembers the variable that it would have written.</summary>
    /// <param name="names">Variable names of the containing graph.</param>
    /// <param name="expression">The expression without its spaces.</param>
    /// <param name="variable">Index of the assigned variable, or -1 when the file leaves it to the expression's own text.</param>
    private void ExcludeExpression(Havok2010BehaviorGraphStringData names, string expression, int variable)
    {
        var equals = expression.IndexOf('=', StringComparison.Ordinal);
        if (variable != -1)
        {
            _excludedOutputs.Add(VariableName(names, variable));
        }
        else if (equals > 0 && !expression.AsSpan(equals + 1).StartsWith("="))
        {
            _excludedOutputs.Add(expression[..equals]);
        }
        _excluded.Add("hkbEvaluateExpressionModifier");
    }

    /// <summary>Resolves a startup integer from a graph binding, a qualified Boolean enable property or its stored default.</summary>
    /// <param name="file">Owned source containing the binding set.</param>
    /// <param name="names">The graph's variable and character-property names.</param>
    /// <param name="set">Optional binding-set address.</param>
    /// <param name="member">The supported input member to resolve.</param>
    /// <param name="value">Stored default used only when the member has no active binding.</param>
    /// <param name="allowStateOutput">Whether state activity-output bindings may be recorded as excluded while selecting the input.</param>
    /// <returns>The resolved input value.</returns>
    /// <exception cref="InvalidDataException">A bound variable or relationship is invalid.</exception>
    /// <exception cref="NotSupportedException">The binding, property type or consumed gameplay output is unqualified.</exception>
    private int BoundInteger(Havok2010Packfile file, Havok2010BehaviorGraphStringData names, Havok2010Address? set,
        string member, int value, bool allowStateOutput = false)
    {
        var binding = Binding(file, names, set, member, allowStateOutput);
        if (binding is null) { return value; }
        if (binding.BindingType == 0) { return Integer(VariableName(names, binding.VariableIndex)); }
        if (binding.BindingType == 1 && member == "enable" &&
            (uint)binding.VariableIndex < names.CharacterPropertyNames.Length &&
            names.CharacterPropertyNames[binding.VariableIndex] is { } property &&
            _properties.TryGetValue(property, out var source) && source.Type == 0 && source.Bits <= 1)
        { return (int)source.Bits; }
        throw new NotSupportedException("A startup member requires an unsupported character property binding.");
    }

    /// <summary>Resolves a real-valued member from a linked graph variable or its stored default.</summary>
    /// <param name="file">Owned source containing the binding set.</param>
    /// <param name="names">The graph's variable-name table.</param>
    /// <param name="set">Optional binding-set address.</param>
    /// <param name="member">The supported real input member.</param>
    /// <param name="value">Stored default returned unchanged when no binding selects the member.</param>
    /// <returns>The bound finite real value or the caller-validated stored default.</returns>
    /// <exception cref="InvalidDataException">A bound real variable is missing, mistyped or nonfinite.</exception>
    /// <exception cref="NotSupportedException">The binding is not a qualified graph variable or consumes excluded output.</exception>
    private float BoundReal(Havok2010Packfile file, Havok2010BehaviorGraphStringData names, Havok2010Address? set,
        string member, float value)
    {
        var binding = Binding(file, names, set, member);
        if (binding is null) { return value; }
        if (binding.BindingType != 0) { throw new NotSupportedException("A pose weight requires a graph real variable."); }
        return Real(VariableName(names, binding.VariableIndex));
    }

    /// <summary>Selects at most one supported input binding and records permitted state activity outputs.</summary>
    /// <param name="file">Owned source containing the binding set.</param>
    /// <param name="names">The graph's variable-name table for excluded state outputs.</param>
    /// <param name="set">Optional binding-set address.</param>
    /// <param name="member">The sole supported input member name.</param>
    /// <param name="allowStateOutput">Whether an unbitpacked graph-variable isActive output may be excluded.</param>
    /// <returns>The input binding, or null when the set is absent, empty or contains only permitted outputs.</returns>
    /// <exception cref="InvalidDataException">A binding-set relationship or excluded-output index is invalid.</exception>
    /// <exception cref="NotSupportedException">Bindings target another member, are duplicated, use bit packing or have an unsupported kind.</exception>
    private Havok2010VariableBinding? Binding(Havok2010Packfile file, Havok2010BehaviorGraphStringData names,
        Havok2010Address? set, string member,
        bool allowStateOutput = false)
    {
        if (set is null) { return null; }
        var bindings = One(file.VariableBindingSets, item => item.Address == set, "variable bindings").Bindings;
        if (bindings.IsEmpty) { return null; }
        Havok2010VariableBinding? selected = null;
        foreach (var binding in bindings)
        {
            if (allowStateOutput && binding.MemberPath == "isActive" && binding.BindingType == 0 && binding.BitIndex == -1)
            {
                // Runtime activity output belongs to gameplay state, outside this event-free initial generator pose.
                _excluded.Add("State-machine activity outputs");
                _excludedOutputs.Add(VariableName(names, binding.VariableIndex));
                continue;
            }
            if (binding.MemberPath != member || binding.BindingType is not (0 or 1) || binding.BitIndex != -1 || selected is not null)
            { throw new NotSupportedException($"The active member binding is not qualified: {binding.MemberPath}."); }
            selected = binding;
        }
        return selected;
    }

    /// <summary>Requires an active object to have no stored variable bindings.</summary>
    /// <param name="file">Owned source containing the optional binding set.</param>
    /// <param name="set">An absent or empty set is accepted.</param>
    /// <exception cref="InvalidDataException">A present set does not resolve uniquely.</exception>
    /// <exception cref="NotSupportedException">The set contains any binding.</exception>
    private static void NoBindings(Havok2010Packfile file, Havok2010Address? set)
    {
        if (set is not null && !One(file.VariableBindingSets, item => item.Address == set, "variable bindings").Bindings.IsEmpty)
        { throw new NotSupportedException("An active object has unqualified variable bindings."); }
    }

    /// <summary>Reads a linked Boolean or signed integer using its authored storage type.</summary>
    /// <param name="name">Exact linked variable name.</param>
    /// <returns>A Boolean zero or one, or the sign-extended 8-, 16- or 32-bit value.</returns>
    /// <exception cref="InvalidDataException">The linked variable is missing.</exception>
    /// <exception cref="NotSupportedException">The input consumes excluded output or has an unsupported integer type or Boolean encoding.</exception>
    private int Integer(string name)
    {
        RefuseExcludedOutput(name);
        if (!_variables.TryGetValue(name, out var value)) { throw new InvalidDataException("A linked variable is missing."); }
        return value.Type switch
        {
            0 when value.Bits <= 1 => (int)value.Bits,
            1 => unchecked((sbyte)value.Bits), 2 => unchecked((short)value.Bits), 3 => unchecked((int)value.Bits),
            _ => throw new NotSupportedException("A startup control variable is not a supported integer.")
        };
    }

    /// <summary>Reads a finite linked real variable without changing its stored single-precision bits.</summary>
    /// <param name="name">Exact linked variable name.</param>
    /// <returns>The decoded finite value.</returns>
    /// <exception cref="InvalidDataException">The variable is missing, is not real or contains a nonfinite value.</exception>
    /// <exception cref="NotSupportedException">The input consumes an excluded gameplay output.</exception>
    private float Real(string name)
    {
        RefuseExcludedOutput(name);
        if (!_variables.TryGetValue(name, out var value) || value.Type != 4)
        { throw new InvalidDataException("A bound pose weight is not a real variable."); }
        var result = BitConverter.UInt32BitsToSingle(value.Bits);
        if (!float.IsFinite(result)) { throw new InvalidDataException("A bound pose weight is not finite."); }
        return result;
    }

    /// <summary>Prevents a qualified input from consuming a gameplay output omitted by this initial-pose operation.</summary>
    /// <param name="name">The linked variable about to be read.</param>
    /// <exception cref="NotSupportedException">The variable was recorded as an excluded output.</exception>
    private void RefuseExcludedOutput(string name)
    {
        if (_excludedOutputs.Contains(name))
        { throw new NotSupportedException($"The startup path consumes excluded gameplay output {name}."); }
    }

    /// <summary>Replaces a validated linked integer input while retaining its authored integer type.</summary>
    /// <param name="name">
    ///     Name of the input. The graphs of most creatures lack the people's inputs, such as the weapon in hand; the game's setter
    ///     (BShkbAnimationGraph::SetVariableImpl 0xD43680) then changes nothing.
    /// </param>
    /// <param name="value">Qualified actor value to store; Boolean inputs permit only zero or one.</param>
    /// <exception cref="InvalidDataException">A Boolean override is invalid.</exception>
    /// <exception cref="NotSupportedException">The existing input type or excluded-output dependency is unsupported.</exception>
    /// <remarks>Narrow integer types retain their type and are decoded by the same casts when read; no extra range conversion is introduced.</remarks>
    private void ActorInput(string name, int value)
    {
        if (!_variables.ContainsKey(name)) { return; }
        _ = Integer(name);
        var prior = _variables[name];
        if (prior.Type == 0 && value is not (0 or 1)) { throw new InvalidDataException("A Boolean actor input is invalid."); }
        _variables[name] = (prior.Type, unchecked((uint)value));
    }

    /// <summary>Replaces a validated linked real input with the caller's computed single-precision bits.</summary>
    /// <param name="name">Exact existing real variable name.</param>
    /// <param name="value">The caller's already-qualified actor or body-weight value.</param>
    /// <exception cref="InvalidDataException">The existing input is missing, mistyped or nonfinite.</exception>
    /// <exception cref="NotSupportedException">The input consumes excluded gameplay output.</exception>
    /// <remarks>The prior value is validated here; the new value's finite range is established by the calling actor-input or expression path.</remarks>
    private void SetReal(string name, float value)
    {
        _ = Real(name);
        _variables[name] = (4, BitConverter.SingleToUInt32Bits(value));
    }

    /// <summary>Resolves a required graph-variable index without substituting another name.</summary>
    /// <param name="names">The graph's stored variable-name table.</param>
    /// <param name="index">The authored signed variable index.</param>
    /// <returns>The non-null name at the requested index.</returns>
    /// <exception cref="InvalidDataException">The index is outside the table or the entry is null.</exception>
    private static string VariableName(Havok2010BehaviorGraphStringData names, int index) =>
        (uint)index < names.VariableNames.Length && names.VariableNames[index] is { } name
            ? name : throw new InvalidDataException("An authored variable index is out of range.");

    /// <summary>Requires a non-null authored object relationship before traversal.</summary>
    /// <param name="address">The stored optional object address.</param>
    /// <returns>The same address when present; object ownership is validated by the consuming lookup.</returns>
    /// <exception cref="InvalidDataException">The active relationship is null.</exception>
    private static Havok2010Address Required(Havok2010Address? address) =>
        address ?? throw new InvalidDataException("An active authored relationship is null.");

    /// <summary>Gets the unique private character rig or the actor skeleton selected by the first active animation binding.</summary>
    /// <value>The retained owned skeleton used for pose sizes, masks and reference transforms.</value>
    /// <exception cref="InvalidDataException">No active clip has selected a skeleton yet.</exception>
    private Havok2010Skeleton Skeleton => _skeleton ??
        throw new InvalidDataException("No active clip has selected its authored skeleton.");

    /// <summary>Resolves exactly one matching authored record while examining at most two matches.</summary>
    /// <typeparam name="T">The typed source-record kind.</typeparam>
    /// <param name="values">Borrowed source records to search.</param>
    /// <param name="predicate">The required identity or relationship match.</param>
    /// <param name="description">Description used when the relationship is absent or ambiguous.</param>
    /// <returns>The sole matching source record without copying or mutating it.</returns>
    /// <exception cref="InvalidDataException">No record or more than one record matches.</exception>
    private static T One<T>(IEnumerable<T> values, Func<T, bool> predicate, string description)
    {
        var matches = values.Where(predicate).Take(2).ToArray();
        return matches.Length == 1 ? matches[0] : throw new InvalidDataException($"The initial pose requires {description}.");
    }

    /// <summary>Immutable intermediate generator output with raw sampled transforms and source float channels.</summary>
    /// <param name="Transforms">Sampled track-order or composed bone-order transforms, interpreted through <paramref name="Binding" />.</param>
    /// <param name="Binding">The source binding retaining track maps and normal or additive interpretation.</param>
    /// <param name="Floats">Owned source float-track values; unsupported float-channel blending is refused before composition.</param>
    /// <param name="BaseFile">Owned source of the normal basis, or null for an additive-only sample; no stream or session lease is retained.</param>
    /// <param name="Node">The unique child-before-parent operation in the prepared neutral continuation.</param>
    private sealed record Pose(ImmutableArray<Havok2010SplineTransform> Transforms, Havok2010AnimationBinding Binding,
        ImmutableArray<float> Floats, Havok2010Packfile? BaseFile, int Node);
}
