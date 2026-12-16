// SPDX-License-Identifier: 0BSD
using System.Collections.Immutable;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Havok;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Havok;

/// <summary>Independent authored-selection and refusal oracles for a fresh initial generator pose.</summary>
public sealed class OriginalSkyrimInitialPosePreparationTests
{
    private const string RootPath = "meshes/actors/test/root.hkx";
    private const string ChildPath = "meshes/actors/test/child.hkx";
    private const string RigPath = "meshes/actors/test/rig.hkx";
    private const string NormalPath = "meshes/actors/test/normal.hkx";
    private const string AdditivePath = "meshes/actors/test/add.hkx";
    private const string AlternatePath = "meshes/actors/test/alternate.hkx";

    /// <summary>Startup follows the authored ID rather than the state array position for each qualified startup mode.</summary>
    /// <param name="mode">Fixed, synchronized or uniquely eligible random startup.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void SelectsAuthoredStateWithoutReadingInactiveClips(int mode)
    {
        var graph = Graph(100, Object(100, "hkbStateMachine"), Object(300, "hkbClipGenerator")) with
        {
            StateMachines = [new(A(100), null, "states", null, 70, 9, (sbyte)mode, [A(200), A(201)], null)],
            StateMachineStates = [State(200, 4, 999) with { Probability = 0 }, State(201, 70, 300)],
            ClipGenerators = [Clip(300)]
        };
        graph = Words(graph, graph.VariableValueSets[0].WordVariableValues.SetItem(9, 70));
        var sources = Sources(graph);
        sources.Remove(AlternatePath);
        var reads = new List<string>();
        var result = Prepare(Project(), sources, reads);
        Assert.Equal(42f, Assert.Single(result.Transforms).Translation.X);
        Assert.Same(sources[NormalPath], result.BaseAnimation);
        Assert.Equal(new[] { RigPath, RootPath, NormalPath }, reads);
        Assert.Equal(2, result.SelectionTrace.Length);
        Assert.Empty(result.ExcludedModifiers);
    }

    /// <summary>A creature's graph without the people's inputs, such as the weapon in hand, starts from its own defaults.</summary>
    [Fact]
    public void AGraphWithoutThePeoplesInputsKeepsItsOwnStart()
    {
        var graph = Graph(100, Object(100, "hkbManualSelectorGenerator"), Object(300, "hkbClipGenerator")) with
        {
            ManualSelectors = [new(A(100), null, "creature", [A(300)], 0)],
            ClipGenerators = [Clip(300)]
        };
        graph = graph with
        {
            BehaviorGraphData = [graph.BehaviorGraphData[0] with { VariableInfos = graph.BehaviorGraphData[0].VariableInfos[9..] }],
            BehaviorGraphStrings = [graph.BehaviorGraphStrings[0] with { VariableNames = graph.BehaviorGraphStrings[0].VariableNames[9..] }],
            VariableValueSets = [graph.VariableValueSets[0] with
                { WordVariableValues = graph.VariableValueSets[0].WordVariableValues[9..] }]
        };
        var result = Prepare(Project(), Sources(graph), []);
        Assert.Equal(42f, Assert.Single(result.Transforms).Translation.X);
    }

    /// <summary>Actor input wins at the root and child graph defaults cannot reset linked root variables.</summary>
    /// <param name="rightHand">A qualified physical weapon type selecting its own authored child slot.</param>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    public void ReferencesRetainActorAndRootVariablePrecedence(int rightHand)
    {
        var root = Graph(100, Object(100, "hkbManualSelectorGenerator"), Object(110, "hkbBehaviorReferenceGenerator")) with
        {
            ManualSelectors = [new(A(100), A(500), "hands",
                Enumerable.Repeat<Havok2010Address?>(A(999), rightHand + 1).ToImmutableArray()
                    .SetItem(rightHand, A(110)), 0)],
            VariableBindingSets = [new(A(500), [new("selectedGeneratorIndex", 6, -1, 0)], -1)],
            BehaviorReferences = [new(A(110), null, "child", "child.hkx")]
        };
        var child = Graph(100, Object(100, "hkbManualSelectorGenerator"), Object(300, "hkbClipGenerator")) with
        {
            ManualSelectors = [new(A(100), A(500), "root-choice", [A(999), A(300)], 0)],
            VariableBindingSets = [new(A(500), [new("selectedGeneratorIndex", 9, -1, 0)], -1)],
            ClipGenerators = [Clip(300)]
        };
        child = Words(child, child.VariableValueSets[0].WordVariableValues.SetItem(6, 0).SetItem(9, 0));
        var sources = Sources(root, child);
        var reads = new List<string>();
        var result = Prepare(Project(), sources, reads, rightHand: rightHand);
        Assert.Equal(42f, Assert.Single(result.Transforms).Translation.X);
        Assert.Equal(new[] { RigPath, RootPath, ChildPath, NormalPath }, reads);
        Assert.Equal(4, result.SelectionTrace.Length);
    }

    /// <summary>Qualified physical weapons do not admit other equipment contexts or read their unqualified graph sources.</summary>
    /// <param name="rightHand">An unsupported raw hand type.</param>
    [Theory]
    [InlineData(-1)]
    [InlineData(9)]
    [InlineData(10)]
    public void UnsupportedRightHandTypesFailBeforeReadingSources(int rightHand)
    {
        var reads = new List<string>();
        Assert.Throws<NotSupportedException>(() => Prepare(Project(), Sources(ReferenceGraph("child.hkx")),
            reads, rightHand: rightHand));
        Assert.Empty(reads);
    }

    /// <summary>The staff keeps hand type eight and follows its authored noncasting branch rather than empty hands.</summary>
    [Fact]
    public void StaffSelectsItsOwnHandAndAuthoredNoncastingBranch()
    {
        var root = StaffGraph(0, 0) with
        {
            Objects = [Object(10, "hkbBehaviorGraph"), Object(100, "hkbManualSelectorGenerator"),
                Object(200, "hkbManualSelectorGenerator"), Object(300, "hkbClipGenerator")],
            ManualSelectors = [new(A(100), A(500), "hands",
                Enumerable.Repeat<Havok2010Address?>(A(999), 9).ToImmutableArray().SetItem(8, A(200)), 0),
                new(A(200), A(510), "casting", [A(300), A(999)], 1)],
            VariableBindingSets = [new(A(500), [new("selectedGeneratorIndex", 6, -1, 0)], -1),
                new(A(510), [new("selectedGeneratorIndex", 12, -1, 0)], -1)]
        };
        var reads = new List<string>();
        var result = Prepare(Project(), Sources(root), reads, rightHand: 8);
        Assert.Equal(42f, Assert.Single(result.Transforms).Translation.X);
        Assert.Equal(new[] { RigPath, RootPath, NormalPath }, reads);
        Assert.Equal(3, result.SelectionTrace.Length);
    }

    /// <summary>Missing, true, wrongly typed or malformed authored casting state cannot silently become a sheathed staff pose.</summary>
    /// <param name="scenario">The unsupported authored startup context.</param>
    [Theory]
    [InlineData("missing")]
    [InlineData("true")]
    [InlineData("integer")]
    [InlineData("invalid-boolean")]
    public void StaffRejectsUnqualifiedCastingContextBeforeReadingClips(string scenario)
    {
        var root = scenario == "missing"
            ? Graph(300, Object(300, "hkbClipGenerator")) with { ClipGenerators = [Clip(300)] }
            : StaffGraph(scenario == "integer" ? (sbyte)3 : (sbyte)0,
                scenario == "true" ? 1u : scenario == "invalid-boolean" ? 2u : 0u);
        var reads = new List<string>();
        Assert.Throws<NotSupportedException>(() => Prepare(Project(), Sources(root), reads, rightHand: 8));
        Assert.DoesNotContain(NormalPath, reads);
    }

    /// <summary>Adds an independently authored casting variable to the ordinary synthetic root graph.</summary>
    /// <param name="castingType">Raw Havok variable storage type.</param>
    /// <param name="castingValue">Raw authored startup word.</param>
    /// <returns>An owned synthetic graph with one selected normal clip.</returns>
    private static Havok2010Packfile StaffGraph(sbyte castingType, uint castingValue)
    {
        var graph = Graph(100, Object(100, "hkbManualSelectorGenerator"), Object(300, "hkbClipGenerator")) with
        {
            ManualSelectors = [new(A(100), null, "staff", [A(300)], 0)],
            ClipGenerators = [Clip(300)]
        };
        return graph with
        {
            BehaviorGraphData = [graph.BehaviorGraphData[0] with
                { VariableInfos = graph.BehaviorGraphData[0].VariableInfos.Add(new(0, 0, castingType)) }],
            BehaviorGraphStrings = [graph.BehaviorGraphStrings[0] with
                { VariableNames = graph.BehaviorGraphStrings[0].VariableNames.Add("IsCastingRight") }],
            VariableValueSets = [graph.VariableValueSets[0] with
                { WordVariableValues = graph.VariableValueSets[0].WordVariableValues.Add(castingValue) }]
        };
    }

    /// <summary>The referenced graph uses the root's real variable, not its conflicting local default.</summary>
    [Fact]
    public void ReferencedAdditiveWeightUsesRootDefault()
    {
        var root = ReferenceGraph("child.hkx");
        var child = Graph(100, Object(100, "hkbBlenderGenerator"), Object(300, "hkbClipGenerator"),
            Object(301, "hkbClipGenerator")) with
        {
            BlenderGenerators = [new(A(100), null, "layers", 0, 0, false, [A(200), A(201)])],
            BlenderChildren = [new(A(200), null, A(300), null, 1, 0), new(A(201), A(500), A(301), null, 0, 0)],
            VariableBindingSets = [new(A(500), [new("weight", 10, -1, 0)], -1)],
            ClipGenerators = [Clip(300), Clip(301, "add.hkx")]
        };
        child = Words(child, child.VariableValueSets[0].WordVariableValues.SetItem(10, BitConverter.SingleToUInt32Bits(.75f)));
        var sources = Sources(root, child);
        sources[NormalPath] = Animation(2, 0);
        var result = Prepare(Project(), sources, []);
        Assert.Equal(4f, Assert.Single(result.Transforms).Translation.X); // 2 + 8 * .25, not 8 from the child default.
        Assert.Equal(Quaternion.Identity, result.Transforms[0].Rotation);
        Assert.Empty(result.Floats);
    }

    /// <summary>The selected clip names its animation skeleton even when the same rig also contains a ragdoll skeleton.</summary>
    /// <param name="ragdollFirst">Whether the unrelated ragdoll appears before the animation skeleton.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ChoosesClipNamedSkeletonFromRigContainingRagdoll(bool ragdollFirst)
    {
        var root = Graph(300, Object(300, "hkbClipGenerator")) with { ClipGenerators = [Clip(300)] };
        var sources = Sources(root);
        var rig = sources[RigPath];
        var skeleton = rig.Skeletons[0];
        var ragdoll = skeleton with { Address = A(20), Name = "Ragdoll", Bones = [new("Ragdoll", false)] };
        sources[RigPath] = rig with { Skeletons = ragdollFirst ? [ragdoll, skeleton] : [skeleton, ragdoll] };
        var result = Prepare(Project(), sources, []);
        Assert.Equal(42f, Assert.Single(result.Transforms).Translation.X);
        Assert.Equal("Root", Assert.Single(result.BaseAnimation.AnimationBindings).OriginalSkeletonName);
        Assert.Same(sources[RigPath], result.Skeleton);
        Assert.Equal(2, result.Skeleton.Skeletons.Length);
    }

    /// <summary>A clip name does not disambiguate duplicate animation skeletons in the same source.</summary>
    [Fact]
    public void RejectsAmbiguousClipNamedSkeleton()
    {
        var root = Graph(300, Object(300, "hkbClipGenerator")) with { ClipGenerators = [Clip(300)] };
        var sources = Sources(root);
        var rig = sources[RigPath];
        sources[RigPath] = rig with { Skeletons = [rig.Skeletons[0], rig.Skeletons[0] with { Address = A(20) }] };
        Assert.Throws<InvalidDataException>(() => Prepare(Project(), sources, []));
    }

    /// <summary>An unresolved serialized assignment sentinel uses the exact qualified expression target rather than rejecting original storage.</summary>
    /// <param name="assignmentIndex">An unresolved source destination or its already resolved graph-local index.</param>
    [Theory]
    [InlineData(-1)]
    [InlineData(10)]
    public void EvaluatesBodyExpressionWithUnresolvedOrMatchingAssignment(int assignmentIndex)
    {
        var root = Graph(100, Object(100, "hkbModifierGenerator"), Object(200, "hkbEvaluateExpressionModifier"),
            Object(400, "hkbBlenderGenerator"), Object(300, "hkbClipGenerator"), Object(301, "hkbClipGenerator")) with
        {
            ModifierGenerators = [new(A(100), null, "body-weight", A(200), A(400))],
            ExpressionModifiers = [new(A(200), null, "muscular", true, A(210))],
            ExpressionArrays = [new(A(210), [new("bodyMorphMuscular = clamp((2 * weapAdj),0,1)", assignmentIndex, -1, 0)])],
            BlenderGenerators = [new(A(400), null, "layers", 0, 0, false, [A(500), A(501)])],
            BlenderChildren = [new(A(500), null, A(300), null, 1, 0), new(A(501), A(600), A(301), null, 0, 0)],
            VariableBindingSets = [new(A(600), [new("weight", 10, -1, 0)], -1)],
            ClipGenerators = [Clip(300), Clip(301, "add.hkx")]
        };
        root = root with { BehaviorGraphStrings = [root.BehaviorGraphStrings[0] with
            { VariableNames = root.BehaviorGraphStrings[0].VariableNames.SetItem(10, "bodyMorphMuscular") }] };
        var sources = Sources(root);
        sources[NormalPath] = Animation(2, 0);
        var result = Prepare(Project(), sources, []);
        Assert.Equal(10f, Assert.Single(result.Transforms).Translation.X); // 2 + 8 * clamp(2 * .5, 0, 1).
    }

    /// <summary>A graph's character-property index resolves by authored name into the character's different local ordering.</summary>
    [Fact]
    public void CharacterPropertyBindingUsesNamesRatherThanNumericPosition()
    {
        var root = Graph(100, Object(100, "hkbModifierGenerator"), Object(200, "hkbModifierList"),
            Object(300, "hkbClipGenerator")) with
        {
            ModifierGenerators = [new(A(100), null, "conditional", A(200), A(300))],
            ModifierLists = [new(A(200), A(500), "disabled-list", true, [A(999)])],
            VariableBindingSets = [new(A(500), [new("enable", 0, -1, 1)], 0)],
            ClipGenerators = [Clip(300)]
        };
        root = root with { BehaviorGraphStrings = [root.BehaviorGraphStrings[0] with
            { CharacterPropertyNames = ["enableLayer", "unrelated"] }] };
        var result = Prepare(Project(), Sources(root), []);
        Assert.Equal(42f, Assert.Single(result.Transforms).Translation.X);
        Assert.Empty(result.ExcludedModifiers);
    }

    /// <summary>Changing either retained project or character payload changes provenance even when the selected source set is identical.</summary>
    [Fact]
    public void ProvenanceIncludesProjectAndCharacterSources()
    {
        var root = Graph(300, Object(300, "hkbClipGenerator")) with { ClipGenerators = [Clip(300)] };
        var project = Project();
        var sources = Sources(root);
        var original = Prepare(project, sources, []);
        var projectChanged = Prepare(project with { ProjectFile = project.ProjectFile with { SourceBytes = [91] } }, sources, []);
        var characterChanged = Prepare(project with { CharacterFile = project.CharacterFile with { SourceBytes = [92] } }, sources, []);
        Assert.Equal(42f, original.Transforms[0].Translation.X);
        Assert.Equal(42f, projectChanged.Transforms[0].Translation.X);
        Assert.Equal(42f, characterChanged.Transforms[0].Translation.X);
        Assert.NotEqual(original.SourceDigest, projectChanged.SourceDigest);
        Assert.NotEqual(original.SourceDigest, characterChanged.SourceDigest);
    }

    /// <summary>Output-only activity bindings do not replace the authored startup input and remain a reported limitation.</summary>
    [Fact]
    public void StateActivityOutputDoesNotOverrideStartupBinding()
    {
        var root = Graph(100, Object(100, "hkbStateMachine"), Object(300, "hkbClipGenerator")) with
        {
            StateMachines = [new(A(100), A(500), "state", null, 4, -1, 0, [A(200), A(201)], null)],
            StateMachineStates = [State(200, 4, 999), State(201, 1, 300)],
            VariableBindingSets = [new(A(500), [new("isActive", 11, -1, 0), new("startStateId", 9, -1, 0)], -1)],
            ClipGenerators = [Clip(300)]
        };
        var result = Prepare(Project(), Sources(root), []);
        Assert.Equal(42f, result.Transforms[0].Translation.X);
        Assert.Contains("State-machine activity outputs", result.ExcludedModifiers);
    }

    /// <summary>A later selector cannot use a stored false default for an activity output whose runtime update was excluded.</summary>
    [Fact]
    public void RejectsSelectorDependingOnExcludedActivityModifierOutput()
    {
        var root = Graph(100, Object(100, "hkbModifierGenerator"),
            new(A(200), "BSIsActiveModifier", 0xb0fde45a), Object(250, "hkbManualSelectorGenerator"),
            Object(300, "hkbClipGenerator"), Object(301, "hkbClipGenerator")) with
        {
            ModifierGenerators = [new(A(100), null, "activity", A(200), A(250))],
            PointerFixups = [new(A(208), A(500))],
            VariableBindingSets = [new(A(500), [new("bIsActive0", 11, -1, 0)], -1),
                new(A(501), [new("selectedGeneratorIndex", 11, -1, 0)], -1)],
            ManualSelectors = [new(A(250), A(501), "activity-dependent", [A(300), A(301)], 0)],
            ClipGenerators = [Clip(300), Clip(301, "alternate.hkx")]
        };
        var reads = new List<string>();
        var error = Assert.Throws<NotSupportedException>(() => Prepare(Project(), Sources(root), reads));
        Assert.Contains("excluded gameplay output active", error.Message, StringComparison.Ordinal);
        Assert.Equal(new[] { RigPath, RootPath }, reads);
    }

    /// <summary>An expression that is not evaluated is named; a pose that depends on its variable is refused, whichever way the file names it.</summary>
    /// <param name="expression">The authored expression.</param>
    /// <param name="variable">Index of the assigned variable, -1 when only the text names it.</param>
    /// <param name="refused">Whether the selector reads the variable that the expression writes.</param>
    [Theory]
    [InlineData("choice = iState * 2", -1, true)]
    [InlineData("iState * 2", 9, true)]
    [InlineData("weight = 0.5", -1, false)]
    [InlineData("choice == 2", -1, false)]
    public void AnotherExpressionIsLeftOutUnlessThePoseNeedsIt(string expression, int variable, bool refused)
    {
        var root = Graph(100, Object(100, "hkbModifierGenerator"), Object(200, "hkbEvaluateExpressionModifier"),
            Object(250, "hkbManualSelectorGenerator"), Object(300, "hkbClipGenerator")) with
        {
            ModifierGenerators = [new(A(100), null, "creature", A(200), A(250))],
            ExpressionModifiers = [new(A(200), null, "state", true, A(210))],
            ExpressionArrays = [new(A(210), [new(expression, variable, -1, 0)])],
            VariableBindingSets = [new(A(500), [new("selectedGeneratorIndex", 9, -1, 0)], -1)],
            ManualSelectors = [new(A(250), A(500), "by state", [A(999), A(300)], 0)],
            ClipGenerators = [Clip(300)]
        };
        if (refused)
        {
            Assert.Contains("excluded gameplay output choice",
                Assert.Throws<NotSupportedException>(() => Prepare(Project(), Sources(root), [])).Message, StringComparison.Ordinal);
            return;
        }
        var result = Prepare(Project(), Sources(root), []);
        Assert.Equal(42f, Assert.Single(result.Transforms).Translation.X);
        Assert.Equal("hkbEvaluateExpressionModifier", Assert.Single(result.ExcludedModifiers));
    }

    /// <summary>Unsupported active nodes fail; an explicitly excluded modifier is reported rather than silently qualified.</summary>
    /// <param name="modifier">A modifier that needs the world, the time or an event.</param>
    [Theory]
    [InlineData("BSLookAtModifier")]
    [InlineData("hkbEventDrivenModifier")]
    [InlineData("BSGetTimeStepModifier")]
    [InlineData("BSModifyOnceModifier")]
    public void ReportsExcludedWorldModifierWithoutClaimingFinalEnginePose(string modifier)
    {
        var root = Graph(100, Object(100, "hkbModifierGenerator"), Object(200, modifier),
            Object(300, "hkbClipGenerator")) with
        {
            ModifierGenerators = [new(A(100), null, "world-dependent", A(200), A(300))],
            ClipGenerators = [Clip(300)]
        };
        var result = Prepare(Project(), Sources(root), []);
        Assert.Equal(42f, result.Transforms[0].Translation.X);
        Assert.Equal(new[] { modifier }, result.ExcludedModifiers);
    }

    /// <summary>Both local object cycles and cross-file graph cycles fail without repeatedly reading source payloads.</summary>
    /// <param name="acrossFiles">Whether the cycle traverses behavior references.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RejectsSelectedCyclesWithBoundedReads(bool acrossFiles)
    {
        var root = acrossFiles ? ReferenceGraph("child.hkx") : Graph(100, Object(100, "hkbManualSelectorGenerator")) with
            { ManualSelectors = [new(A(100), null, "cycle", [A(100)], 0)] };
        var sources = Sources(root, acrossFiles ? ReferenceGraph("root.hkx") : null);
        var reads = new List<string>();
        Assert.Throws<InvalidDataException>(() => Prepare(Project(), sources, reads));
        Assert.Equal(acrossFiles ? new[] { RigPath, RootPath, ChildPath } : new[] { RigPath, RootPath }, reads);
    }

    /// <summary>Behavior references cannot become physical paths or escape the virtual meshes root.</summary>
    /// <param name="reference">The invalid authored reference.</param>
    [Theory]
    [InlineData("..\\..\\..\\escape.hkx")]
    [InlineData("C:\\outside.hkx")]
    [InlineData("\\absolute.hkx")]
    public void RejectsEscapingReferencesBeforeReadingThem(string reference)
    {
        var reads = new List<string>();
        Assert.Throws<InvalidDataException>(() => Prepare(Project(), Sources(ReferenceGraph(reference)), reads));
        Assert.Equal(new[] { RigPath, RootPath }, reads);
    }

    /// <summary>Invalid authored member bindings are rejected rather than falling back to a stored selector default.</summary>
    /// <param name="mutation">The malformed binding relationship.</param>
    [Theory]
    [InlineData("wrong-member")]
    [InlineData("bad-index")]
    [InlineData("bit-binding")]
    [InlineData("unknown-kind")]
    [InlineData("duplicate-member")]
    [InlineData("missing-set")]
    public void RejectsMalformedSelectorBindings(string mutation)
    {
        var binding = new Havok2010VariableBinding("selectedGeneratorIndex", 9, -1, 0);
        binding = mutation switch
        {
            "wrong-member" => binding with { MemberPath = "selectedIndex" },
            "bad-index" => binding with { VariableIndex = 100 },
            "bit-binding" => binding with { BitIndex = 0 },
            "unknown-kind" => binding with { BindingType = 7 },
            _ => binding
        };
        var root = Graph(100, Object(100, "hkbManualSelectorGenerator"), Object(300, "hkbClipGenerator")) with
        {
            ManualSelectors = [new(A(100), A(500), "selector", [A(300), A(300)], 0)],
            VariableBindingSets = mutation == "missing-set" ? [] : [new(A(500),
                mutation == "duplicate-member" ? [binding, binding] : [binding], -1)],
            ClipGenerators = [Clip(300)]
        };
        var error = Record.Exception(() => Prepare(Project(), Sources(root), []));
        Assert.True(error is InvalidDataException or NotSupportedException, error?.ToString());
    }

    /// <summary>Ambiguous, disabled or unsupported startup states never resolve to the first available animation.</summary>
    /// <param name="mutation">The selected startup inconsistency.</param>
    [Theory]
    [InlineData("duplicate-id")]
    [InlineData("unknown-id")]
    [InlineData("disabled")]
    [InlineData("listener")]
    [InlineData("chooser")]
    [InlineData("random-ambiguous")]
    [InlineData("unknown-mode")]
    public void RejectsUnqualifiedStartupState(string mutation)
    {
        var machine = new Havok2010StateMachine(A(100), null, "state", null, 7, -1, 0, [A(200), A(201)], null);
        var state = State(201, 7, 300);
        machine = mutation switch
        {
            "unknown-id" => machine with { StartStateId = 8 },
            "chooser" => machine with { StartStateChooser = A(600) },
            "random-ambiguous" => machine with { StartStateMode = 2 },
            "unknown-mode" => machine with { StartStateMode = 7 },
            _ => machine
        };
        state = mutation switch
        {
            "disabled" => state with { Enable = false },
            "listener" => state with { Listeners = [A(600)] },
            _ => state
        };
        var root = Graph(100, Object(100, "hkbStateMachine"), Object(300, "hkbClipGenerator")) with
        {
            StateMachines = [machine],
            StateMachineStates = [State(200, mutation == "duplicate-id" ? 7 : 4, 300), state],
            ClipGenerators = [Clip(300)]
        };
        var error = Record.Exception(() => Prepare(Project(), Sources(root), []));
        Assert.True(error is InvalidDataException or NotSupportedException, error?.ToString());
    }

    /// <summary>A child graph cannot silently reinterpret the same linked variable using a different stored type.</summary>
    [Fact]
    public void RejectsConflictingLinkedVariableTypes()
    {
        var child = Graph(300, Object(300, "hkbClipGenerator")) with { ClipGenerators = [Clip(300)] };
        child = child with { BehaviorGraphData = [child.BehaviorGraphData[0] with
            { VariableInfos = child.BehaviorGraphData[0].VariableInfos.SetItem(9, new(0, 0, 4)) }] };
        Assert.Throws<InvalidDataException>(() => Prepare(Project(), Sources(ReferenceGraph("child.hkx"), child), []));
    }

    /// <summary>Source failures remain failures and do not select an alternate animation from the same character table.</summary>
    [Fact]
    public void PreservesSourceFailureWithoutTryingAnotherClip()
    {
        var root = Graph(300, Object(300, "hkbClipGenerator")) with { ClipGenerators = [Clip(300)] };
        var sources = Sources(root);
        var reads = new List<string>();
        var failure = new IOException("winning source unavailable");
        var actual = Assert.Throws<IOException>(() => OriginalSkyrimInitialPosePreparation.Prepare(Project(), path =>
        {
            reads.Add(path);
            return path == NormalPath ? throw failure : sources[path];
        }, .5f, 0, 0, TestContext.Current.CancellationToken));
        Assert.Same(failure, actual);
        Assert.Equal(new[] { RigPath, RootPath, NormalPath }, reads);
    }

    /// <summary>Cancellation before preparation prevents all source reads.</summary>
    [Fact]
    public void CancellationDoesNotReadSources()
    {
        var calls = 0;
        Assert.Throws<OperationCanceledException>(() => OriginalSkyrimInitialPosePreparation.Prepare(Project(), _ =>
        {
            calls++;
            throw new InvalidOperationException("No read was permitted.");
        }, .5f, 0, 0, new CancellationToken(true)));
        Assert.Equal(0, calls);
    }

    /// <summary>Ordered positive masks replace raw T/Q only; the default output owns scale and float tracks.</summary>
    [Fact]
    public void BoneSwitchPreservesDefaultScaleAndFloatsWithoutNormalizingChildRotation()
    {
        var root = BoneSwitch() with
        {
            BoneSwitchGenerators = [new(A(100), null, "switch", A(300), [A(200), A(201)])],
            BoneSwitchChildren = [new(A(200), null, A(301), A(600)), new(A(201), null, A(302), A(600))],
            Objects = [.. BoneSwitch().Objects, Object(302, "hkbClipGenerator")],
            ClipGenerators = [Clip(300), Clip(301, "alternate.hkx"),
                Clip(302, "add.hkx") with { CropStartAmountLocalTime = .5f }]
        };
        var sources = Sources(root);
        sources[NormalPath] = ScaledFloatAnimation(1, new(2, 3, 4), 7, false);
        sources[AdditivePath] = ScaledFloatAnimation(30, new(9, 10, 11), 99, true);
        var reads = new List<string>();
        var result = Prepare(Project(), sources, reads, leftHand: 10);
        Assert.Equal(new Vector4(30, 31, 32, 0), result.Transforms[0].Translation);
        Assert.Equal(new Quaternion(0, 0, 0, .5f), result.Transforms[0].Rotation);
        Assert.Equal(.25f, result.Transforms[0].Rotation.LengthSquared());
        Assert.Equal(new Vector4(2, 3, 4, 0), result.Transforms[0].Scale);
        Assert.Equal(new[] { 7f }, result.Floats);
        Assert.Same(sources[NormalPath], result.BaseAnimation);
        Assert.Equal(new[] { RigPath, RootPath, NormalPath, AlternatePath, AdditivePath }, reads);
    }

    /// <summary>A bound mask uses the named character property and its variant index, never the stored graph pointer.</summary>
    /// <param name="weight">The character-owned mask weight, opposed by a same-address graph decoy.</param>
    /// <param name="expected">The independent expected translation.</param>
    [Theory]
    [InlineData(0f, 42f)]
    [InlineData(1f, 13f)]
    public void BoneSwitchUsesCharacterOwnedMaskWithIndependentPropertyAndVariantIndices(float weight, float expected)
    {
        var (project, root) = BoundBoneSwitch(weight);
        var result = Prepare(project, Sources(root), [], leftHand: 10);
        Assert.Equal(expected, result.Transforms[0].Translation.X);
    }

    /// <summary>Unqualified pointer, binding or mask evidence cannot fall back to the stored all-one graph mask.</summary>
    /// <param name="mutation">The independently malformed relationship.</param>
    [Theory]
    [InlineData("null-pointer")]
    [InlineData("variant-range")]
    [InlineData("missing-mask")]
    [InlineData("duplicate-mask")]
    [InlineData("property-type")]
    [InlineData("property-name")]
    [InlineData("property-range")]
    [InlineData("binding-kind")]
    [InlineData("binding-member")]
    [InlineData("binding-bit")]
    [InlineData("duplicate-binding")]
    [InlineData("missing-binding")]
    [InlineData("short-mask")]
    [InlineData("fractional-mask")]
    [InlineData("negative-mask")]
    [InlineData("nonfinite-mask")]
    [InlineData("mask-binding")]
    public void BoneSwitchRejectsUnqualifiedMaskEvidence(string mutation)
    {
        var (project, root) = BoundBoneSwitch(1);
        var character = project.CharacterFile;
        var binding = root.VariableBindingSets[0].Bindings[0];
        binding = mutation switch
        {
            "property-range" => binding with { VariableIndex = 2 },
            "binding-kind" => binding with { BindingType = 0 },
            "binding-member" => binding with { MemberPath = "pBoneWeight" },
            "binding-bit" => binding with { BitIndex = 0 },
            _ => binding
        };
        root = root with { VariableBindingSets = mutation == "missing-binding" ? [] :
            [new(A(500), mutation == "duplicate-binding" ? [binding, binding] : [binding], -1)] };
        if (mutation == "property-name")
        {
            root = root with { BehaviorGraphStrings = [root.BehaviorGraphStrings[0] with
                { CharacterPropertyNames = ["missing", "unrelated"] }] };
        }
        if (mutation == "property-type")
        {
            character = character with { Characters = [character.Characters[0] with
                { CharacterPropertyInfos = [new(0, 0, 0), new(0, 0, 4)] }] };
        }
        if (mutation is "null-pointer" or "variant-range")
        {
            character = character with { VariableValueSets = [character.VariableValueSets[0] with
            {
                WordVariableValues = mutation == "variant-range" ? [0, 3] : [0, 2],
                VariantVariableValues = [null, A(999), mutation == "null-pointer" ? null : A(600)]
            }] };
        }
        var mask = character.BoneWeightArrays[0];
        mask = mask with { Weights = mutation switch
        {
            "short-mask" => [],
            "fractional-mask" => [.5f],
            "negative-mask" => [-1],
            "nonfinite-mask" => [float.NaN],
            _ => mask.Weights
        } };
        if (mutation == "mask-binding")
        {
            mask = mask with { VariableBindingSet = A(700) };
            character = character with { VariableBindingSets = [new(A(700), [new("weights", 0, -1, 0)], -1)] };
        }
        character = character with { BoneWeightArrays = mutation switch
        {
            "missing-mask" => [],
            "duplicate-mask" => [mask, mask],
            _ => [mask]
        } };
        var reads = new List<string>();
        var error = Record.Exception(() => Prepare(project with { CharacterFile = character }, Sources(root), reads, leftHand: 10));
        Assert.True(error is InvalidDataException or NotSupportedException, error?.ToString());
        Assert.DoesNotContain(AlternatePath, reads);
    }

    /// <summary>Only complete normal bone-order child poses qualify, including children whose masks are all zero.</summary>
    /// <param name="mutation">The child or default output that cannot establish valid bone correspondence.</param>
    [Theory]
    [InlineData("additive-child")]
    [InlineData("mapped-child")]
    [InlineData("incomplete-child")]
    [InlineData("masked-unsupported-child")]
    [InlineData("additive-default")]
    public void BoneSwitchRejectsUnqualifiedPoseOutputs(string mutation)
    {
        var root = BoneSwitch();
        if (mutation == "masked-unsupported-child")
        {
            root = root with { BoneWeightArrays = [new(A(600), null, [0])],
                Objects = root.Objects.Select(item => item.Address == A(301)
                    ? item with { ClassName = "unqualifiedGenerator" } : item).ToImmutableArray() };
        }
        var sources = Sources(root);
        var child = sources[AlternatePath];
        if (mutation is "additive-child" or "mapped-child")
        {
            sources[AlternatePath] = child with { AnimationBindings = [child.AnimationBindings[0] with
                { BlendHint = (sbyte)(mutation == "additive-child" ? 1 : 0),
                    TransformTrackToBoneIndices = mutation == "mapped-child" ? [0] : [] }] };
        }
        if (mutation == "incomplete-child")
        {
            sources[AlternatePath] = child with { SplineAnimations = [child.SplineAnimations[0] with { TransformTrackCount = 0 }] };
        }
        if (mutation == "additive-default") { sources[NormalPath] = Animation(42, 1); }
        var error = Record.Exception(() => Prepare(Project(), sources, [], leftHand: 10));
        Assert.True(error is InvalidDataException or NotSupportedException, error?.ToString());
    }

    /// <summary>A masked child's excluded world modifier remains disclosed even when its transforms do not replace the default.</summary>
    [Fact]
    public void BoneSwitchRetainsExcludedChildModifierEvidence()
    {
        var root = BoneSwitch() with
        {
            Objects = [.. BoneSwitch().Objects, Object(250, "hkbModifierGenerator"), Object(251, "BSLookAtModifier")],
            BoneSwitchChildren = [new(A(200), null, A(250), A(600))],
            BoneWeightArrays = [new(A(600), null, [0, 1])],
            ModifierGenerators = [new(A(250), null, "world-dependent", A(251), A(301))]
        };
        var result = Prepare(Project(), Sources(root), [], leftHand: 10);
        Assert.Equal(42f, result.Transforms[0].Translation.X);
        Assert.Equal(new[] { "BSLookAtModifier" }, result.ExcludedModifiers);
    }

    /// <summary>A reused source pointer is one clock and one sample, even under three authored blend edges.</summary>
    [Fact]
    public void NeutralPlaybackDeduplicatesSharedLeafAndOwnsSourceAfterReaderRetirement()
    {
        var root = Graph(100, Object(100, "hkbBlenderGenerator"), Object(300, "hkbClipGenerator")) with
        {
            BlenderGenerators = [new(A(100), null, "shared", 0, 0, false, [A(200), A(201), A(202)])],
            BlenderChildren = [new(A(200), null, A(300), null, 1, 0), new(A(201), null, A(300), null, 1, 0),
                new(A(202), null, A(300), null, 1, 0)],
            ClipGenerators = [Clip(300)]
        };
        var sources = Sources(root);
        sources[NormalPath] = MovingAnimation(2, 20, 0);
        var prepared = Prepare(Project(), sources, []);
        var definition = Assert.IsType<OriginalSkyrimPoseDefinition>(prepared.PreparedPlayback);
        Assert.Single(definition.Clips);
        sources.Clear(); // Prepared values own their bytes; updates must not reopen the supplied reader.
        var first = definition.CreatePlayback();
        var independent = definition.CreatePlayback();
        first.Advance(.5f);
        Assert.Equal(5f, first.CurrentSample.Transforms[0].Translation.X, 5);
        Assert.Equal(0f, independent.CurrentSample.Transforms[0].Translation.X);
        Assert.Equal(prepared.Transforms, independent.CurrentSample.Transforms);
        Assert.Equal(.5, first.ElapsedSeconds);
    }

    /// <summary>Short varying morphs use each real update, preserving native max-cycle behavior rather than elapsed modulo.</summary>
    [Fact]
    public void NeutralPlaybackAdvancesShortAdditiveLayerWithExplicitHistory()
    {
        var root = Graph(100, Object(100, "hkbBlenderGenerator"), Object(300, "hkbClipGenerator"),
            Object(301, "hkbClipGenerator")) with
        {
            BlenderGenerators = [new(A(100), null, "layers", 0, 0, false, [A(200), A(201)])],
            BlenderChildren = [new(A(200), null, A(300), null, 1, 0), new(A(201), null, A(301), null, 1, 0)],
            ClipGenerators = [Clip(300), Clip(301, "add.hkx") with { CropStartAmountLocalTime = .125f }]
        };
        var sources = Sources(root);
        sources[NormalPath] = Animation(0, 0);
        sources[AdditivePath] = MovingAnimation(.25f, 8, 1);
        var definition = Assert.IsType<OriginalSkyrimPoseDefinition>(Prepare(Project(), sources, []).PreparedPlayback);
        var oneUpdate = definition.CreatePlayback();
        var threeUpdates = definition.CreatePlayback();
        oneUpdate.Advance(.3f);
        foreach (var delta in new[] { .1f, .1f, .1f }) threeUpdates.Advance(delta);
        Assert.Equal(8f, oneUpdate.CurrentSample.Transforms[0].Translation.X, 5);
        Assert.Equal(5.6f, threeUpdates.CurrentSample.Transforms[0].Translation.X, 4);
        Assert.NotEqual(oneUpdate.CurrentSample.Transforms, threeUpdates.CurrentSample.Transforms);
    }

    /// <summary>Different leaf periods continue independently rather than restarting the whole composition at either horizon.</summary>
    [Fact]
    public void NeutralPlaybackContinuesAcrossIndependentLeafWraps()
    {
        var root = Graph(100, Object(100, "hkbBlenderGenerator"), Object(300, "hkbClipGenerator"),
            Object(301, "hkbClipGenerator")) with
        {
            BlenderGenerators = [new(A(100), null, "layers", 0, 0, false, [A(200), A(201)])],
            BlenderChildren = [new(A(200), null, A(300), null, 1, 0), new(A(201), null, A(301), null, 1, 0)],
            ClipGenerators = [Clip(300), Clip(301, "add.hkx")]
        };
        var sources = Sources(root);
        sources[NormalPath] = MovingAnimation(2, 20, 0);
        sources[AdditivePath] = MovingAnimation(3, 30, 1);
        var definition = Assert.IsType<OriginalSkyrimPoseDefinition>(Prepare(Project(), sources, []).PreparedPlayback);
        Assert.Equal(float.PositiveInfinity, definition.EndExclusive);
        Assert.Equal(3f, definition.PresentationDuration);
        var playback = definition.CreatePlayback();
        for (var step = 0; step < 5; step++) playback.Advance(.5f);
        Assert.Equal(2.5, playback.ElapsedSeconds);
        Assert.Equal(30f, playback.CurrentSample.Transforms[0].Translation.X, 4); // 5 + 25, not a shared restart.
        playback.Advance(.5f);
        playback.Advance(.5f);
        Assert.Equal(3.5, playback.ElapsedSeconds);
        Assert.Equal(20f, playback.CurrentSample.Transforms[0].Translation.X, 4); // 15 + 5 after only the 3s leaf wraps.
        Assert.Equal(0f, definition.CreatePlayback().CurrentSample.Transforms[0].Translation.X);
    }

    /// <summary>Literal Float32 expectations distinguish the idle request, shield wrap and idle wrap from whole-pose resets.</summary>
    [Fact]
    public void NeutralPlaybackRetainsIndependentClocksAcrossOriginalIdleBoundaries()
    {
        var definition = new OriginalSkyrimPoseDefinition([new ClockPairNode()],
            [new(9.133333206176758f, 0, 0), new(8.966666221618652f, 0, 0)],
            0, float.PositiveInfinity, [], []);
        var playback = definition.CreatePlayback();
        // 1/32 updates are exact until a leaf wraps. Each expected value then subtracts only that leaf's duration.
        (int Step, uint IdleBits, uint ShieldBits)[] expected =
        [
            (228, 0x40e40000, 0x40e40000), (229, 0x40e50000, 0x40e50000),
            (286, 0x410f0000, 0x410f0000), (287, 0x410f8000, 0x3b089000),
            (292, 0x41120000, 0x3e222240), (293, 0x3cbbbc00, 0x3e422240)
        ];
        foreach (var point in expected)
        {
            while (playback.Revision < point.Step) playback.Advance(.03125f);
            Assert.Equal(point.Step * .03125, playback.ElapsedSeconds);
            var clocks = playback.CurrentSample.Transforms[0].Translation;
            Assert.Equal(point.IdleBits, BitConverter.SingleToUInt32Bits(clocks.X));
            Assert.Equal(point.ShieldBits, BitConverter.SingleToUInt32Bits(clocks.Y));
        }
    }

    private sealed record ClockPairNode : OriginalSkyrimPoseDefinition.Node
    {
        internal override Havok2010SplineSample Evaluate(Havok2010SplineSample[] samples, float[] localTimes,
            CancellationToken cancellationToken) =>
            new([new(new(localTimes[0], localTimes[1], 0, 0), Quaternion.Identity, new(1, 1, 1, 0))], []);
    }

    /// <summary>Exact original identities admit the request; independent tuple or source changes cannot borrow its proof.</summary>
    /// <param name="change">The independently corrupted source identity or event field.</param>
    [Theory]
    [InlineData("graph")]
    [InlineData("animation")]
    [InlineData("section")]
    [InlineData("clip")]
    [InlineData("array")]
    [InlineData("event-name")]
    [InlineData("event-id")]
    [InlineData("time")]
    [InlineData("payload")]
    [InlineData("relative")]
    [InlineData("acyclic")]
    [InlineData("annotation")]
    [InlineData("crop-start")]
    [InlineData("crop-end")]
    [InlineData("duration")]
    [InlineData("extra-trigger")]
    public void FrozenIdleRequestRejectsIndependentNearMisses(string change)
    {
        const string graph = "8be23ddabb59ddda520ff10495d7aa6e3f3b6f26294d006ca8036b5c96d1a54d";
        const string male = "18cb036b010e6fadd9dc382e29bd9d5e1c19a26c6468056600e8e021141e9e89";
        const string female = "348e928bc36a4410f61157d8110666ab8d7e4d684fa49c5ced22954c8b4ff835";
        const float duration = 9.133333206176758f;
        var clip = Clip(2864) with { Triggers = A(3120) };
        var trigger = new Havok2010ClipTrigger(-2, 2, null, true, false, false);
        var triggers = new Havok2010ClipTriggerArray(A(3120), [trigger]);
        Assert.True(OriginalSkyrimNeutralStateQualification.MatchesFrozenIdleRequest(graph, male, clip, triggers, duration, "PickNewIdle"));
        Assert.True(OriginalSkyrimNeutralStateQualification.MatchesFrozenIdleRequest(graph, female, clip, triggers, duration, "PickNewIdle"));
        var changedClip = clip with
        {
            Address = new(change == "section" ? 1 : 2, change == "clip" ? 2865 : 2864),
            CropStartAmountLocalTime = change == "crop-start" ? .1f : 0,
            CropEndAmountLocalTime = change == "crop-end" ? .1f : 0
        };
        var changedTrigger = trigger with
        {
            EventId = change == "event-id" ? 3 : 2, LocalTime = change == "time" ? -1 : -2,
            Payload = change == "payload" ? A(4000) : null, RelativeToEndOfClip = change != "relative",
            Acyclic = change == "acyclic", IsAnnotation = change == "annotation"
        };
        var changedTriggers = triggers with
        {
            Address = change == "array" ? A(3121) : A(3120),
            Triggers = change == "extra-trigger" ? [trigger, trigger] : [changedTrigger]
        };
        Assert.False(OriginalSkyrimNeutralStateQualification.MatchesFrozenIdleRequest(
            change == "graph" ? "0" + graph[1..] : graph,
            change == "animation" ? "0" + male[1..] : male,
            changedClip, changedTriggers, change == "duration" ? 10 : duration,
            change == "event-name" ? "Other" : "PickNewIdle"));
    }

    /// <summary>An event name alone never turns an edited or synthetic source into the qualified original request.</summary>
    [Fact]
    public void UnprovenPickNewIdleRetainsExclusiveBoundary()
    {
        var root = Graph(2864, Object(2864, "hkbClipGenerator")) with
        {
            ClipGenerators = [Clip(2864) with { Triggers = A(3120) }],
            ClipTriggerArrays = [new(A(3120), [new(-2, 2, null, true, false, false)])]
        };
        root = root with { BehaviorGraphStrings = [root.BehaviorGraphStrings[0] with { EventNames = [null, null, "PickNewIdle"] }] };
        var sources = Sources(root);
        sources[NormalPath] = MovingAnimation(9.133333206176758f, 20, 0);
        var definition = Assert.IsType<OriginalSkyrimPoseDefinition>(Prepare(Project(), sources, []).PreparedPlayback);
        Assert.Equal(7.133333206176758f, definition.EndExclusive);
        var playback = definition.CreatePlayback();
        for (var step = 0; step < 228; step++) playback.Advance(.03125f);
        var before = playback.CurrentSample;
        Assert.Throws<NotSupportedException>(() => playback.Advance(.03125f));
        Assert.Equal(7.125, playback.ElapsedSeconds);
        Assert.Same(before, playback.CurrentSample);
    }

    /// <summary>The source event boundary is exclusive and rejected/cancelled updates cannot mutate published clocks or poses.</summary>
    [Fact]
    public void NeutralPlaybackRejectsFirstEventAndCancellationBeforeMutation()
    {
        var root = Graph(300, Object(300, "hkbClipGenerator")) with
        {
            ClipGenerators = [Clip(300) with { Triggers = A(700) }],
            ClipTriggerArrays = [new(A(700), [new(-1.25f, 4, null, true, false, false)])]
        };
        var sources = Sources(root);
        sources[NormalPath] = MovingAnimation(2, 20, 0);
        var definition = Assert.IsType<OriginalSkyrimPoseDefinition>(Prepare(Project(), sources, []).PreparedPlayback);
        Assert.Equal(.75f, definition.EndExclusive);
        var playback = definition.CreatePlayback();
        playback.Advance(.5f);
        var previous = playback.CurrentSample;
        Assert.Throws<NotSupportedException>(() => playback.Advance(.25f));
        Assert.Throws<ArgumentOutOfRangeException>(() => playback.Advance(float.NaN));
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        Assert.Throws<OperationCanceledException>(() => playback.Advance(.1f, cancelled.Token));
        Assert.Same(previous, playback.CurrentSample);
        Assert.Equal(.5, playback.ElapsedSeconds);
        Assert.Equal(1, playback.Revision);
    }

    /// <summary>Static startup remains usable when a different authored synchronization master prevents timed qualification.</summary>
    [Fact]
    public void NeutralPlaybackRefusesUnqualifiedMasterWithoutChangingStaticPose()
    {
        var root = Graph(100, Object(100, "hkbBlenderGenerator"), Object(300, "hkbClipGenerator")) with
        {
            BlenderGenerators = [new(A(100), null, "master", 0, 0, false, [A(200)], 0)],
            BlenderChildren = [new(A(200), null, A(300), null, 1, 0)],
            ClipGenerators = [Clip(300)]
        };
        var prepared = Prepare(Project(), Sources(root), []);
        Assert.Equal(42f, prepared.Transforms[0].Translation.X);
        Assert.Null(prepared.PreparedPlayback);
        Assert.Contains("synchronization master", prepared.PlaybackUnavailableReason, StringComparison.Ordinal);
    }

    /// <summary>Untraced transitions keep the valid static result but cannot inherit a retail pre-event qualification.</summary>
    [Fact]
    public void NeutralPlaybackRequiresSourceBoundTransitionProof()
    {
        var root = Graph(100, Object(100, "hkbStateMachine"), Object(300, "hkbClipGenerator")) with
        {
            StateMachines = [new(A(100), null, "state", null, 4, -1, 0, [A(200)], A(800))],
            StateMachineStates = [State(200, 4, 300)],
            ClipGenerators = [Clip(300)]
        };
        var prepared = Prepare(Project(), Sources(root), []);
        Assert.Equal(42f, prepared.Transforms[0].Translation.X);
        Assert.Null(prepared.PreparedPlayback);
        Assert.Contains("state transitions", prepared.PlaybackUnavailableReason, StringComparison.Ordinal);
    }

    /// <summary>Changing source bytes, section, selected state or machine cannot borrow an otherwise matching proof row.</summary>
    [Theory]
    [InlineData("hash")]
    [InlineData("section")]
    [InlineData("state")]
    [InlineData("machine")]
    public void NeutralStateProofRejectsIndependentNearMisses(string change)
    {
        const string verified = "f4e0e6b856ec66d8232a866723c7dc087040c0a27610437e918b62de20635449";
        Assert.True(OriginalSkyrimNeutralStateQualification.MatchesSourceProof(verified, A(9296), 1));
        Assert.False(OriginalSkyrimNeutralStateQualification.MatchesSourceProof(
            change == "hash" ? "0" + verified[1..] : verified,
            new(change == "section" ? 1 : 2, change == "machine" ? 9297 : 9296), change == "state" ? 0 : 1));
    }

    /// <summary>Literal degree-one X controls provide an independent motion oracle without a production encoder.</summary>
    private static Havok2010Packfile MovingAnimation(float duration, float endX, sbyte blend)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(new byte[] { 0x45, 0x10, 0, 0 });
        writer.Write((ushort)1); writer.Write((byte)1); writer.Write(new byte[] { 0, 0, 2, 2 });
        Align(writer);
        writer.Write(0f); writer.Write(endX);
        writer.Write((ushort)0); writer.Write(ushort.MaxValue);
        Align(writer);
        var bytes = stream.ToArray().ToImmutableArray();
        var animation = new Havok2010SplineAnimation(A(100), 5, duration, 1, 0, null, [], 3, 1, 3, 4,
            duration, 1 / duration, duration / 2, [0], [], [], [], bytes, 0);
        return Pack(5) with { SourceBytes = bytes, SplineAnimations = [animation],
            AnimationBindings = [new(A(200), "Root", animation.Address, [], [], blend)] };
    }

    /// <summary>The files of one person belong to one edition of the game: a file of the other edition is refused.</summary>
    /// <param name="source">Which file comes from Special Edition.</param>
    /// <param name="privateCharacter">Whether the private-character entry point is used.</param>
    [Theory]
    [InlineData("project", false)]
    [InlineData("character", false)]
    [InlineData("rig", false)]
    [InlineData("graph", false)]
    [InlineData("project", true)]
    [InlineData("character", true)]
    [InlineData("rig", true)]
    [InlineData("graph", true)]
    public void RefusesFilesOfBothEditionsInOnePerson(string source, bool privateCharacter)
    {
        var wide = Havok2010PackfileReader.Read(Havok2010X64BehaviorFixture.Create().Bytes,
            TestContext.Current.CancellationToken);
        var project = Project();
        var sources = Sources(Graph(100, Object(100, "BSSyntheticUnsupported")));
        var reads = new List<string>();
        switch (source)
        {
            case "project": project = project with { ProjectFile = wide }; break;
            case "character": project = project with { CharacterFile = wide }; break;
            case "rig": sources[RigPath] = wide; break;
            case "graph": sources[RootPath] = wide; break;
            default: throw new InvalidOperationException("Unknown test source.");
        }
        var error = Assert.Throws<NotSupportedException>(() =>
        {
            if (privateCharacter)
            {
                OriginalSkyrimInitialPosePreparation.PreparePrivate(project,
                    path => { reads.Add(path); return sources[path]; }, TestContext.Current.CancellationToken);
            }
            else
            {
                Prepare(project, sources, reads);
            }
        });
        Assert.Contains("other edition of Skyrim", error.Message, StringComparison.Ordinal);
        var expectedReads = source switch { "project" or "character" => 0, "rig" => 1, _ => 2 };
        Assert.Equal(expectedReads, reads.Count);
    }

    private static OriginalSkyrimInitialPose Prepare(Havok2010CharacterProject project,
        Dictionary<string, Havok2010Packfile> sources, List<string> reads, int rightHand = 0, int leftHand = 0) =>
        OriginalSkyrimInitialPosePreparation.Prepare(project, path => { reads.Add(path); return sources[path]; },
            .5f, rightHand, leftHand, TestContext.Current.CancellationToken);

    private static Havok2010Packfile BoneSwitch() => Graph(100, Object(100, "BSBoneSwitchGenerator"),
        Object(300, "hkbClipGenerator"), Object(301, "hkbClipGenerator")) with
    {
        BoneSwitchGenerators = [new(A(100), null, "switch", A(300), [A(200)])],
        BoneSwitchChildren = [new(A(200), null, A(301), A(600))],
        BoneWeightArrays = [new(A(600), null, [1])],
        ClipGenerators = [Clip(300), Clip(301, "alternate.hkx")]
    };

    private static (Havok2010CharacterProject Project, Havok2010Packfile Root) BoundBoneSwitch(float weight)
    {
        var project = Project();
        var character = project.CharacterFile with
        {
            Characters = [project.CharacterFile.Characters[0] with { CharacterPropertyInfos = [new(0, 0, 0), new(0, 0, 5)] }],
            CharacterStrings = [project.CharacterFile.CharacterStrings[0] with { CharacterPropertyNames = ["unrelated", "boneMask"] }],
            VariableValueSets = [new(A(30), [0, 2], [], [null, A(999), A(600)])],
            BoneWeightArrays = [new(A(600), null, [weight])]
        };
        var root = BoneSwitch();
        root = root with
        {
            BehaviorGraphStrings = [root.BehaviorGraphStrings[0] with { CharacterPropertyNames = ["boneMask", "unrelated"] }],
            BoneSwitchChildren = [new(A(200), A(500), A(301), A(601))],
            VariableBindingSets = [new(A(500), [new("spBoneWeight", 0, -1, 1)], -1)],
            BoneWeightArrays = [new(A(601), null, [1]), new(A(600), null, [1 - weight])]
        };
        return (project with { CharacterFile = character }, root);
    }

    /// <summary>Literal one-bone controls retain a raw half-length quaternion at time .5 and a separate static float.</summary>
    private static Havok2010Packfile ScaledFloatAnimation(float x, Vector3 scale, float value, bool rawRotation)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(new byte[] { 0x45, 7, (byte)(rawRotation ? 0xF0 : 0), 7, 3 });
        Align(writer);
        var masks = checked((int)stream.Position);
        writer.Write(x); writer.Write(x + 1); writer.Write(x + 2);
        if (rawRotation)
        {
            writer.Write((ushort)1); writer.Write((byte)1); writer.Write(new byte[] { 0, 0, 4, 4 });
            const ulong positive = 2047UL | (2047UL << 12) | (2047UL << 24) | (3UL << 36);
            foreach (var packed in new[] { positive, positive | (1UL << 38) })
            {
                for (var index = 0; index < 5; index++) { writer.Write((byte)(packed >> (index * 8))); }
            }
            Align(writer);
        }
        writer.Write(scale.X); writer.Write(scale.Y); writer.Write(scale.Z);
        Align(writer);
        var floats = checked((uint)stream.Position);
        writer.Write(value);
        var bytes = stream.ToArray().ToImmutableArray();
        var animation = new Havok2010SplineAnimation(A(100), 5, 2, 1, 1, null, [], 5, 1, 5, masks,
            2, .5f, .5f, [0], [floats], [], [], bytes, 0);
        return Pack(5) with { SourceBytes = bytes, SplineAnimations = [animation],
            AnimationBindings = [new(A(200), "Root", A(100), [], [], 0)] };
    }

    private static void Align(BinaryWriter writer)
    {
        while (writer.BaseStream.Position % 4 != 0) { writer.Write((byte)0); }
    }

    /// <summary>Supplies distinct root defaults; engine-initialized inputs deliberately start with incorrect values.</summary>
    private static Havok2010Packfile Graph(int generator, params Havok2010Object[] objects) => Pack(3) with
    {
        Objects = [Object(10, "hkbBehaviorGraph"), .. objects],
        NamedVariants = [new("graph", "hkbBehaviorGraph", A(10))],
        BehaviorGraphs = [new(A(10), null, "graph", 0, A(generator), A(20))],
        BehaviorGraphData = [new(A(20), [.. Enumerable.Range(0, 12).Select(index =>
            new Havok2010VariableInfo(0, 0, (sbyte)(index is 8 or 10 ? 4 : index == 11 ? 0 : 3)))], A(40), A(30))],
        BehaviorGraphStrings = [new(A(30), [], [], ["i1stPerson", "currentDefaultState", "iDrunkVariable",
            "iSyncIdleLocomotion", "iIsInSneak", "iSyncTurnState", "iRightHandType", "iLeftHandType", "weapAdj",
            "choice", "weight", "active"], [])],
        VariableValueSets = [new(A(40), [99, 99, 99, 99, 99, 99, 99, 99,
            BitConverter.SingleToUInt32Bits(.9f), 1, BitConverter.SingleToUInt32Bits(.25f), 0], [], [])]
    };

    private static Havok2010Packfile ReferenceGraph(string path) => Graph(100, Object(100, "hkbBehaviorReferenceGenerator")) with
        { BehaviorReferences = [new(A(100), null, "reference", path)] };

    private static Havok2010Packfile Words(Havok2010Packfile graph, ImmutableArray<uint> words) => graph with
        { VariableValueSets = [graph.VariableValueSets[0] with { WordVariableValues = words }] };

    private static Havok2010CharacterProject Project()
    {
        var character = Pack(2) with
        {
            Objects = [Object(10, "hkbCharacterData")],
            NamedVariants = [new("character", "hkbCharacterData", A(10))],
            Characters = [new(A(10), A(20)) { CharacterPropertyInfos = [new(0, 0, 0), new(0, 0, 0)], CharacterPropertyValues = A(30) }],
            CharacterStrings = [new(A(20), [], [], "synthetic", "rig.hkx", null, "root.hkx")
                { CharacterPropertyNames = ["unrelated", "enableLayer"] }],
            VariableValueSets = [new(A(30), [1, 0], [], [])]
        };
        return new("meshes/actors/test/project.hkx", "meshes/actors/test/character.hkx", RigPath, RootPath,
            Pack(1), character, [new(0, "normal.hkx", NormalPath), new(1, "add.hkx", AdditivePath),
                new(2, "alternate.hkx", AlternatePath)], []);
    }

    private static Dictionary<string, Havok2010Packfile> Sources(Havok2010Packfile root, Havok2010Packfile? child = null)
    {
        var sources = new Dictionary<string, Havok2010Packfile>(StringComparer.OrdinalIgnoreCase)
        {
            [RigPath] = Pack(4) with { Skeletons = [new(A(10), "Root", [-1], [new("Root", false)],
                [new(Vector3.Zero, 0, Quaternion.Identity, Vector3.One, 0)], [], [], [])] },
            [RootPath] = root,
            [NormalPath] = Animation(42, 0),
            [AdditivePath] = Animation(8, 1),
            [AlternatePath] = Animation(13, 0)
        };
        if (child is not null) { sources.Add(ChildPath, child); }
        return sources;
    }

    /// <summary>A single literal static X translation, identity quaternion and unit scale; no production encoder creates the oracle.</summary>
    private static Havok2010Packfile Animation(float translation, sbyte blend)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(new byte[] { 0x45, 1, 0, 0 });
        writer.Write(translation);
        var bytes = stream.ToArray().ToImmutableArray();
        var animation = new Havok2010SplineAnimation(A(100), 5, 2, 1, 0, null, [], 3, 1, 3, 4,
            2, .5f, 1, [0], [], [], [], bytes, 0);
        return Pack(5) with { SourceBytes = bytes.Add((byte)blend), SplineAnimations = [animation],
            AnimationBindings = [new(A(200), "Root", animation.Address, [], [], blend)] };
    }

    private static Havok2010ClipGenerator Clip(int address, string name = "normal.hkx") =>
        new(A(address), null, "clip", name, null, 0, 0, 0, 1, 0, 0, -1, 1, 0);

    private static Havok2010StateMachineStateInfo State(int address, int id, int generator) =>
        new(A(address), null, [], null, null, null, A(generator), "state", id, 1, true);

    private static Havok2010Object Object(int address, string name) => new(A(address), name, 0);
    private static Havok2010Address A(int offset) => new(2, offset);
    private static Havok2010Packfile Pack(byte source) => new([source], [], [], [], default, [], [], [], [], []);
}
