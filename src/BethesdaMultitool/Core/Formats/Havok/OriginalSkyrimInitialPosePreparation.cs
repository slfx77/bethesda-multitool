// SPDX-License-Identifier: 0BSD
using System.Collections.Immutable;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Assets;

namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>Follows a fresh original-Skyrim third-person graph for the explicitly composed neutral preview.</summary>
/// <remarks>
/// This bounded operation follows authored references, startup state IDs, masks and bindings. It is not a gameplay
/// interpreter: no saved state, queued events, transitions, locomotion clock or world-dependent IK is supplied.
/// Unsupported active inputs fail instead of selecting an arbitrary idle or falling back to the bind pose.
/// Startup and layer arithmetic are grounded in TESV.exe 311e71737b597ddc02a8d26d83bb5b0b2896c9041a69f580e1b4de875c4bb8bd:
/// getStartState D92D10, variable linking D96270/D8CF30, actor initialization 7AAB50, and the separately qualified mixers.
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
    private readonly HashSet<string> _excluded = new(StringComparer.Ordinal);
    private readonly HashSet<string> _excludedOutputs = new(StringComparer.Ordinal);
    private readonly Havok2010Packfile _rig;
    private readonly Havok2010VariableValueSet _characterValues;
    private Havok2010Skeleton? _skeleton;
    private readonly float _adjustment;
    private readonly int _rightHand;
    private readonly int _leftHand;
    private int _visits;

    private OriginalSkyrimInitialPosePreparation(Havok2010CharacterProject project,
        Func<string, Havok2010Packfile> read, float adjustment, int rightHand, int leftHand, CancellationToken token)
    {
        _project = project;
        _read = read;
        _token = token;
        if (!float.IsFinite(adjustment) || adjustment is < 0 or > 1 || rightHand is not (0 or 1) || leftHand is not (0 or 10))
        {
            throw new NotSupportedException("The initial pose requires qualified neutral hands and weapon adjustment.");
        }
        _adjustment = adjustment;
        _rightHand = rightHand;
        _leftHand = leftHand;
        _files.Add(project.ProjectPath, project.ProjectFile);
        _files.Add(project.CharacterPath, project.CharacterFile);
        _rig = Read(project.RigPath);
        var character = One(project.CharacterFile.Characters, item => item.Address ==
            Havok2010CharacterProjectResolver.RootVariant(project.CharacterFile, "hkbCharacterData"), "authored character");
        var strings = One(project.CharacterFile.CharacterStrings, item => item.Address == character.StringData, "character strings");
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

    private OriginalSkyrimInitialPose Evaluate()
    {
        var pose = Graph(_project.BehaviorPath, root: true);
        if (pose.Binding.BlendHint != 0 || pose.Transforms.Length != Skeleton.Bones.Length ||
            !pose.Binding.TransformTrackToBoneIndices.IsEmpty || pose.BaseFile is null)
        {
            throw new NotSupportedException("The selected initial graph does not produce a complete normal bone pose.");
        }
        var identities = _files.OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase)
            .Select(pair => pair.Key + ":" + Convert.ToHexStringLower(SHA256.HashData(pair.Value.SourceBytes.AsSpan())));
        var inputs = string.Join('\n', identities) + "\n" + _adjustment.ToString("R", CultureInfo.InvariantCulture) +
            ":" + _rightHand.ToString(CultureInfo.InvariantCulture) + ":" + _leftHand.ToString(CultureInfo.InvariantCulture);
        _token.ThrowIfCancellationRequested();
        return new(pose.BaseFile, _rig, pose.Transforms, pose.Floats,
            Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(inputs))),
            [.. _trace], [.. _excluded.Order(StringComparer.Ordinal)]);
    }

    private Havok2010Packfile Read(string path)
    {
        _token.ThrowIfCancellationRequested();
        if (_files.TryGetValue(path, out var found)) { return found; }
        if (_files.Count >= 32) { throw new NotSupportedException("The initial pose exceeds its authored source bound."); }
        var file = _read(path) ?? throw new InvalidDataException("An authored source reader returned no file.");
        _files.Add(path, file);
        return file;
    }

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
        if (root)
        {
            SetInt("i1stPerson", 0); SetInt("currentDefaultState", 0); SetInt("iDrunkVariable", 0);
            SetInt("iSyncIdleLocomotion", 0); SetInt("iIsInSneak", 0); SetInt("iSyncTurnState", 1);
            SetInt("iRightHandType", _rightHand); SetInt("iLeftHandType", _leftHand);
            SetReal("weapAdj", _adjustment);
        }
        return Generator(path, file, strings, Required(graph.RootGenerator));
    }

    private Pose Generator(string path, Havok2010Packfile file, Havok2010BehaviorGraphStringData names,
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
        // Initial animation-generator preview does not deliver gameplay notification events or evaluate transitions.
        if (selected.EnterNotifyEvents is not null || selected.ExitNotifyEvents is not null)
        { _excluded.Add("State notification events and gameplay transitions"); }
        return Generator(path, file, names, Required(selected.Generator));
    }

    private Pose Clip(Havok2010Packfile graph, Havok2010ClipGenerator clip)
    {
        NoBindings(graph, clip.VariableBindingSet);
        if (clip.Flags != 0 || clip.Mode != 1 || clip.StartTime != 0 || clip.PlaybackSpeed != 1 ||
            clip.EnforcedDuration != 0 || clip.AnimationBindingIndex != -1 ||
            !float.IsFinite(clip.CropStartAmountLocalTime) || clip.CropStartAmountLocalTime < 0 ||
            !float.IsFinite(clip.CropEndAmountLocalTime) || clip.CropEndAmountLocalTime < 0)
        { throw new NotSupportedException("The selected clip's initial activation profile is not qualified."); }
        if (clip.Triggers is not null) { _excluded.Add("Clip trigger events"); }
        var source = Read(_project.ResolveAnimationPath(clip.AnimationName ?? throw new InvalidDataException("A clip has no binding name.")));
        var binding = One(source.AnimationBindings, _ => true, "clip binding");
        var animation = One(source.SplineAnimations, item => item.Address == binding.Animation, "bound spline animation");
        _skeleton ??= One(_rig.Skeletons, item => item.Name == binding.OriginalSkeletonName, "the clip's authored skeleton");
        if (binding.OriginalSkeletonName != Skeleton.Name || animation.ExtractedMotion is not null ||
            clip.CropStartAmountLocalTime + clip.CropEndAmountLocalTime >= animation.Duration)
        { throw new NotSupportedException("The selected clip has an incompatible rig, motion extraction or crop interval."); }
        var sample = Havok2010SplineSampler.Create(animation, _token).Sample(clip.CropStartAmountLocalTime, _token);
        if (binding.BlendHint == 0 && (sample.Transforms.Length != Skeleton.Bones.Length || !binding.TransformTrackToBoneIndices.IsEmpty))
        { throw new NotSupportedException("The normal startup clip must cover the complete authored skeleton in bone order."); }
        if (binding.BlendHint == 1 && (!sample.Floats.IsEmpty || !binding.FloatTrackToFloatSlotIndices.IsEmpty))
        { throw new NotSupportedException("Additive float tracks require their own qualified blend semantics."); }
        return new(sample.Transforms, binding, sample.Floats, binding.BlendHint == 0 ? source : null);
    }

    private Pose Blend(string path, Havok2010Packfile file, Havok2010BehaviorGraphStringData names, Havok2010BlenderGenerator blend)
    {
        NoBindings(file, blend.VariableBindingSet);
        if (blend.Flags != 0 || blend.SubtractLastChild) { throw new NotSupportedException("The blender mode is not qualified."); }
        var layers = ImmutableArray.CreateBuilder<Havok2010PoseLayer>();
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
        return normal with { Transforms = result, Binding = normal.Binding with { TransformTrackToBoneIndices = [] } };
    }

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
        var result = Havok2010OffsetPose.Create(animation, binding, _token).ApplyFresh(basis.Transforms,
            [.. Enumerable.Repeat(true, basis.Transforms.Length)], variable, offset.OffsetRangeStart, offset.OffsetRangeEnd, _token);
        return basis with { Transforms = result };
    }

    private Pose BoneSwitch(string path, Havok2010Packfile file, Havok2010BehaviorGraphStringData names,
        Havok2010BoneSwitchGenerator boneSwitch)
    {
        NoBindings(file, boneSwitch.VariableBindingSet);
        var basis = Generator(path, file, names, Required(boneSwitch.DefaultGenerator));
        RequireCompleteNormal(basis);
        var transforms = basis.Transforms.ToBuilder();
        foreach (var address in boneSwitch.Children)
        {
            _token.ThrowIfCancellationRequested();
            var child = One(file.BoneSwitchChildren, item => item.Address == Required(address), "bone-switch child");
            var mask = BoneSwitchMask(file, names, child);
            if (mask.Length < transforms.Count || mask.Any(weight => !float.IsFinite(weight) || weight is not (0 or 1)))
            { throw new NotSupportedException("The initial bone switch requires a complete binary bone mask."); }
            var replacement = Generator(path, file, names, Required(child.Generator));
            RequireCompleteNormal(replacement);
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
        return basis with { Transforms = transforms.ToImmutable() };
    }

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

    private void RequireCompleteNormal(Pose pose)
    {
        if (pose.Binding.BlendHint != 0 || !pose.Binding.TransformTrackToBoneIndices.IsEmpty ||
            pose.Transforms.Length != Skeleton.Bones.Length || pose.BaseFile is null)
        { throw new NotSupportedException("The initial bone switch requires complete normal poses in bone order."); }
    }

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
                var (target, value) = compact switch
                {
                    "bodyMorphWeight=clamp((1-2*weapAdj),0,1)" => ("bodyMorphWeight", Math.Clamp(1 - 2 * Real("weapAdj"), 0, 1)),
                    "bodyMorphMuscular=clamp((2*weapAdj),0,1)" => ("bodyMorphMuscular", Math.Clamp(2 * Real("weapAdj"), 0, 1)),
                    _ => throw new NotSupportedException("An active startup expression is outside the qualified body-weight expressions.")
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
            // The existing reader validates this inherited hkbBindable pointer slot and its target.
            var slot = new Havok2010Address(address.SectionIndex, checked(address.Offset + 8));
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
            "hkbRigidBodyRagdollControlsModifier" or "hkbFootIkControlsModifier" or "BSEventOnFalseToTrueModifier")
        {
            _excluded.Add(source.ClassName);
            return;
        }
        throw new NotSupportedException($"Initial actor pose does not qualify modifier {source.ClassName}.");
    }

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

    private float BoundReal(Havok2010Packfile file, Havok2010BehaviorGraphStringData names, Havok2010Address? set,
        string member, float value)
    {
        var binding = Binding(file, names, set, member);
        if (binding is null) { return value; }
        if (binding.BindingType != 0) { throw new NotSupportedException("A pose weight requires a graph real variable."); }
        return Real(VariableName(names, binding.VariableIndex));
    }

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

    private static void NoBindings(Havok2010Packfile file, Havok2010Address? set)
    {
        if (set is not null && !One(file.VariableBindingSets, item => item.Address == set, "variable bindings").Bindings.IsEmpty)
        { throw new NotSupportedException("An active object has unqualified variable bindings."); }
    }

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

    private float Real(string name)
    {
        RefuseExcludedOutput(name);
        if (!_variables.TryGetValue(name, out var value) || value.Type != 4)
        { throw new InvalidDataException("A bound pose weight is not a real variable."); }
        var result = BitConverter.UInt32BitsToSingle(value.Bits);
        if (!float.IsFinite(result)) { throw new InvalidDataException("A bound pose weight is not finite."); }
        return result;
    }

    private void RefuseExcludedOutput(string name)
    {
        if (_excludedOutputs.Contains(name))
        { throw new NotSupportedException($"The startup path consumes excluded gameplay output {name}."); }
    }

    private void SetInt(string name, int value)
    {
        _ = Integer(name);
        var prior = _variables[name];
        if (prior.Type == 0 && value is not (0 or 1)) { throw new InvalidDataException("A Boolean actor input is invalid."); }
        _variables[name] = (prior.Type, unchecked((uint)value));
    }

    private void SetReal(string name, float value)
    {
        _ = Real(name);
        _variables[name] = (4, BitConverter.SingleToUInt32Bits(value));
    }

    private static string VariableName(Havok2010BehaviorGraphStringData names, int index) =>
        (uint)index < names.VariableNames.Length && names.VariableNames[index] is { } name
            ? name : throw new InvalidDataException("An authored variable index is out of range.");

    private static Havok2010Address Required(Havok2010Address? address) =>
        address ?? throw new InvalidDataException("An active authored relationship is null.");

    private Havok2010Skeleton Skeleton => _skeleton ??
        throw new InvalidDataException("No active clip has selected its authored skeleton.");

    private static T One<T>(IEnumerable<T> values, Func<T, bool> predicate, string description)
    {
        var matches = values.Where(predicate).Take(2).ToArray();
        return matches.Length == 1 ? matches[0] : throw new InvalidDataException($"The initial pose requires {description}.");
    }

    private sealed record Pose(ImmutableArray<Havok2010SplineTransform> Transforms, Havok2010AnimationBinding Binding,
        ImmutableArray<float> Floats, Havok2010Packfile? BaseFile);
}
