// SPDX-License-Identifier: 0BSD
using System.Buffers.Binary;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Havok;
using Xunit;
using Fixture = BethesdaMultitool.Tests.Core.Formats.Havok.Havok2010X64BehaviorFixture;

namespace BethesdaMultitool.Tests.Core.Formats.Havok;

/// <summary>Independent structural x64 behavior coverage; never chooses or evaluates an actor startup pose.</summary>
public sealed class Havok2010X64BehaviorReaderTests
{
    /// <summary>Preserves authored project/character strings, nullable 8-byte elements and six-byte variable records.</summary>
    [Fact]
    public void ReadsProjectAndCharacterInputsWithoutResolvingAlternatePaths()
    {
        var fixture = Fixture.Create();
        var file = Read(fixture);
        fixture.Bytes.AsSpan().Clear();
        Assert.Equal(27, file.Objects.Length);
        Assert.Equal(3, file.NamedVariants.Length);
        Assert.Equal(Address(Fixture.Project), file.NamedVariants[0].Object);
        Assert.Equal(Address(Fixture.Character), file.NamedVariants[1].Object);
        Assert.Equal(Address(Fixture.Graph), file.NamedVariants[2].Object);
        Assert.Equal(Address(Fixture.ProjectStrings), Assert.Single(file.Projects).StringData);
        var project = Assert.Single(file.ProjectStrings);
        Assert.Equal(new string?[] { "anim-a", null, "anim-c" }, project.AnimationFilenames);
        Assert.Equal(new[] { "behavior-a", "behavior-b" }, project.BehaviorFilenames);
        Assert.Equal(new[] { "character-a", "character-b" }, project.CharacterFilenames);
        Assert.Equal(new[] { "event-a", "event-b" }, project.EventNames);
        Assert.Equal("animations", project.AnimationPath);
        Assert.Equal("behaviors", project.BehaviorPath);
        Assert.Equal("characters", project.CharacterPath);
        Assert.Equal("source", project.FullPathToSource);
        Assert.Equal("root", project.RootPath);
        var character = Assert.Single(file.Characters);
        Assert.Equal(Address(Fixture.CharacterStrings), character.StringData);
        Assert.Equal(Address(Fixture.Values), character.CharacterPropertyValues);
        AssertInfos(character.CharacterPropertyInfos);
        var strings = Assert.Single(file.CharacterStrings);
        Assert.Equal(new[] { "clip-a", "clip-b" }, strings.AnimationNames);
        Assert.Equal(new[] { "a.hkx", "b.hkx" }, strings.AnimationFilenames);
        Assert.Equal(new[] { "IsFemale", "IsMale" }, strings.CharacterPropertyNames);
        Assert.Equal(new string?[] { "mapper-a", null }, strings.RetargetingSkeletonMapperFilenames);
        Assert.Equal("character-name", strings.Name);
        Assert.Equal("rig.hkx", strings.RigName);
        Assert.Equal("ragdoll.hkx", strings.RagdollName);
        Assert.Equal("graph.hkx", strings.BehaviorFilename);
        Assert.NotEqual((byte)0, file.SourceBytes[0]);
    }

    /// <summary>Reads authored graph/state roots and raw scalar values without picking a state or clip.</summary>
    [Fact]
    public void PreservesGraphStateAndVariableRelationships()
    {
        var file = Read(Fixture.Create());
        Assert.Equal(new Havok2010BehaviorGraph(Address(Fixture.Graph), Address(Fixture.Bindings), "node-2560", -2,
            Address(Fixture.Machine), Address(Fixture.GraphData)), Assert.Single(file.BehaviorGraphs));
        var data = Assert.Single(file.BehaviorGraphData);
        Assert.Equal(Address(Fixture.Values), data.VariableInitialValues);
        Assert.Equal(Address(Fixture.GraphStrings), data.StringData);
        AssertInfos(data.VariableInfos);
        var values = Assert.Single(file.VariableValueSets);
        Assert.Equal(new uint[] { 0x80000001, 0x12345678 }, values.WordVariableValues);
        Assert.Equal(new[] { new Vector4(.25f, 1.25f, 2.25f, 3.25f), new Vector4(4.25f, 5.25f, 6.25f, 7.25f) },
            values.QuadVariableValues);
        AssertPointers(values.VariantVariableValues, Fixture.Opaque);
        var machine = Assert.Single(file.StateMachines);
        Assert.Equal(Address(Fixture.Bindings), machine.VariableBindingSet);
        Assert.Equal("node-4096", machine.Name);
        Assert.Equal(Address(Fixture.Opaque), machine.StartStateChooser);
        Assert.Equal(70001, machine.StartStateId);
        Assert.Equal(-9, machine.SyncVariableIndex);
        Assert.Equal((sbyte)-3, machine.StartStateMode);
        AssertPointers(machine.States, Fixture.State);
        Assert.Equal(Address(Fixture.Opaque), machine.WildcardTransitions);
        var state = Assert.Single(file.StateMachineStates);
        Assert.Equal(Address(Fixture.Bindings), state.VariableBindingSet);
        AssertPointers(state.Listeners, Fixture.Opaque);
        Assert.Equal(Address(Fixture.Opaque), state.EnterNotifyEvents);
        Assert.Equal(Address(Fixture.Opaque), state.ExitNotifyEvents);
        Assert.Equal(Address(Fixture.Opaque), state.Transitions);
        Assert.Equal(Address(Fixture.Selector), state.Generator);
        Assert.Equal("state-name", state.Name);
        Assert.Equal(70001, state.StateId);
        Assert.Equal(.375f, state.Probability);
        Assert.True(state.Enable);
        var strings = Assert.Single(file.BehaviorGraphStrings);
        Assert.Equal(new[] { "event-0", "event-1" }, strings.EventNames);
        Assert.Equal(new string?[] { "attribute-0", null }, strings.AttributeNames);
        Assert.Equal(new[] { "variable-0", "variable-1" }, strings.VariableNames);
        Assert.Equal(new[] { "property-0", "property-1" }, strings.CharacterPropertyNames);
    }

    /// <summary>All already-supported generator classes retain ordered pointers and distinct fields at x64 offsets.</summary>
    [Fact]
    public void PreservesGeneratorBranchesAndRawBlendFields()
    {
        var file = Read(Fixture.Create());
        var selector = Assert.Single(file.ManualSelectors);
        Assert.Equal(Address(Fixture.Bindings), selector.VariableBindingSet);
        Assert.Equal("node-5120", selector.Name);
        AssertPointers(selector.Generators, Fixture.Offset);
        Assert.Equal((sbyte)-2, selector.SelectedGeneratorIndex);
        Assert.Equal(new Havok2010OffsetAnimationGenerator(Address(Fixture.Offset), Address(Fixture.Bindings), "node-5632",
            Address(Fixture.BoneSwitch), Address(Fixture.Clip), .125f, -.5f, 1.25f), Assert.Single(file.OffsetGenerators));
        var boneSwitch = Assert.Single(file.BoneSwitchGenerators);
        Assert.Equal(Address(Fixture.Bindings), boneSwitch.VariableBindingSet);
        Assert.Equal("node-6144", boneSwitch.Name);
        Assert.Equal(Address(Fixture.Blender), boneSwitch.DefaultGenerator);
        AssertPointers(boneSwitch.Children, Fixture.BoneChild);
        Assert.Equal(new Havok2010BoneSwitchGeneratorBoneData(Address(Fixture.BoneChild), Address(Fixture.Bindings),
            Address(Fixture.Clip), Address(Fixture.Weights)), Assert.Single(file.BoneSwitchChildren));
        var modifiers = Assert.Single(file.ModifierLists);
        Assert.Equal(Address(Fixture.Bindings), modifiers.VariableBindingSet);
        Assert.Equal("node-7168", modifiers.Name);
        Assert.True(modifiers.Enable);
        AssertPointers(modifiers.Modifiers, Fixture.ExpressionModifier);
        var blender = Assert.Single(file.BlenderGenerators);
        Assert.Equal(Address(Fixture.Bindings), blender.VariableBindingSet);
        Assert.Equal("node-7680", blender.Name);
        Assert.Equal(.0625f, blender.ReferencePoseWeightThreshold);
        Assert.Equal((short)-7, blender.IndexOfSyncMasterChild);
        Assert.Equal((short)0x1234, blender.Flags);
        Assert.True(blender.SubtractLastChild);
        AssertPointers(blender.Children, Fixture.BlendChild);
        Assert.Equal(new Havok2010BlenderGeneratorChild(Address(Fixture.BlendChild), Address(Fixture.Bindings),
            Address(Fixture.Clip), Address(Fixture.Weights), .25f, .75f), Assert.Single(file.BlenderChildren));
        var mask = Assert.Single(file.BoneWeightArrays);
        Assert.Equal(Address(Fixture.Bindings), mask.VariableBindingSet);
        Assert.Equal(new[] { 0f, .25f, 1f }, mask.Weights);
        var modifier = Assert.Single(file.ModifierGenerators);
        Assert.Equal(Address(Fixture.Bindings), modifier.VariableBindingSet);
        Assert.Equal("node-10752", modifier.Name);
        Assert.Equal(Address(Fixture.Modifiers), modifier.Modifier);
        Assert.Equal(Address(Fixture.Blender), modifier.Generator);
        var reference = Assert.Single(file.BehaviorReferences);
        Assert.Equal(Address(Fixture.Bindings), reference.VariableBindingSet);
        Assert.Equal("node-11264", reference.Name);
        Assert.Equal("nested-graph.hkx", reference.BehaviorName);
    }

    /// <summary>Distinct second entries discriminate 32-byte triggers, 24-byte expressions and 40-byte bindings.</summary>
    [Fact]
    public void PreservesClipTimingAndNestedRecordStrides()
    {
        var file = Read(Fixture.Create());
        Assert.Equal(new Havok2010ClipGenerator(Address(Fixture.Clip), Address(Fixture.Bindings), "node-9216", "authored.hkx",
            Address(Fixture.Triggers), .125f, 1.125f, 2.125f, 3.125f, 4.125f, 5.125f, -17, 2, 0x81),
            Assert.Single(file.ClipGenerators));
        Assert.Equal(new[]
        {
            new Havok2010ClipTrigger(-.5f, 70003, null, true, false, false),
            new Havok2010ClipTrigger(1.25f, -1, Address(Fixture.Opaque), false, true, true)
        }, Assert.Single(file.ClipTriggerArrays).Triggers);
        var modifier = Assert.Single(file.ExpressionModifiers);
        Assert.Equal(Address(Fixture.Bindings), modifier.VariableBindingSet);
        Assert.Equal("node-11776", modifier.Name);
        Assert.True(modifier.Enable);
        Assert.Equal(Address(Fixture.Expressions), modifier.Expressions);
        Assert.Equal(new[]
        {
            new Havok2010ExpressionData("a = 1", -3, 70005, -2),
            new Havok2010ExpressionData("b = 2", 11, -1, 3)
        }, Assert.Single(file.ExpressionArrays).Expressions);
        var bindings = Assert.Single(file.VariableBindingSets);
        Assert.Equal(-1, bindings.IndexOfBindingToEnable);
        Assert.Equal(new[]
        {
            new Havok2010VariableBinding("weight", 70007, -1, 2),
            new Havok2010VariableBinding("enable", 13, 7, -2)
        }, bindings.Bindings);
    }

    /// <summary>Both Havok and Bethesda behavior classes retain exact signature validation.</summary>
    /// <param name="name">Known class signature to corrupt independently.</param>
    [Theory]
    [InlineData("hkbProjectData")]
    [InlineData("BSBoneSwitchGenerator")]
    public void RejectsChangedKnownBehaviorSignatures(string name)
    {
        var fixture = Fixture.Create();
        Fixture.Put(fixture.Bytes, fixture.Signatures[name], 1);
        Assert.Throws<NotSupportedException>(() => Read(fixture));
    }

    /// <summary>Known class extents must fit even when every unrelocated field would otherwise be zero.</summary>
    /// <param name="address">Object to relocate to a four-byte tail.</param>
    [Theory]
    [InlineData(Fixture.Project)]
    [InlineData(Fixture.BoneSwitch)]
    [InlineData(Fixture.Clip)]
    public void RejectsTruncatedBehaviorObjects(int address)
    {
        var fixture = Fixture.Create();
        foreach (var offset in fixture.PointerFixups.Values)
        {
            if (BinaryPrimitives.ReadInt32LittleEndian(fixture.Bytes.AsSpan(offset + 4)) == address)
                Fixture.Put(fixture.Bytes, offset + 4, Fixture.PayloadLength - 4);
        }
        Fixture.Put(fixture.Bytes, fixture.VirtualFixups[address], Fixture.PayloadLength - 4);
        Assert.Throws<InvalidDataException>(() => Read(fixture));
    }

    /// <summary>Nested arrays use x64 framing and cannot expand beyond their authored capacity or payload.</summary>
    /// <param name="owner">Owner of the array at offset 16.</param>
    [Theory]
    [InlineData(Fixture.Triggers)]
    [InlineData(Fixture.Expressions)]
    [InlineData(Fixture.Bindings)]
    public void RejectsNestedArrayCountBeyondCapacity(int owner)
    {
        var fixture = Fixture.Create();
        Fixture.Put(fixture.Bytes, fixture.DataStart + owner + 24, 3);
        Assert.Throws<InvalidDataException>(() => Read(fixture));
    }

    /// <summary>A null nested object pointer has eight bytes, including the otherwise invisible upper half.</summary>
    [Fact]
    public void RejectsUnresolvedUpperHalfOfNestedTriggerPointer()
    {
        var fixture = Fixture.Create();
        var triggerStart = BinaryPrimitives.ReadInt32LittleEndian(
            fixture.Bytes.AsSpan(fixture.PointerFixups[Fixture.Triggers + 16] + 4));
        Fixture.Put(fixture.Bytes, fixture.DataStart + triggerStart + 20, 1);
        Assert.Throws<InvalidDataException>(() => Read(fixture));
    }

    /// <summary>Admission remains little-endian and honors cancellation before reading malformed data.</summary>
    [Fact]
    public void PreservesProfileAndCancellationRefusals()
    {
        var fixture = Fixture.Create();
        fixture.Bytes[17] = 0;
        Assert.Throws<NotSupportedException>(() => Read(fixture));
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => Havok2010PackfileReader.Read(fixture.Bytes, cancellation.Token));
    }

    private static Havok2010Packfile Read(Fixture fixture) =>
        Havok2010PackfileReader.Read(fixture.Bytes, TestContext.Current.CancellationToken);

    private static Havok2010Address Address(int offset) => new(1, offset);

    private static void AssertPointers(IEnumerable<Havok2010Address?> actual, int address) =>
        Assert.Equal(new Havok2010Address?[] { Address(address), null, Address(address) }, actual);

    private static void AssertInfos(IEnumerable<Havok2010VariableInfo> actual) =>
        Assert.Equal(new[] { new Havok2010VariableInfo(-3, 0x8001, 2), new Havok2010VariableInfo(7, 0x102, -1) }, actual);
}
