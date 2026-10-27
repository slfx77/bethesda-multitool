// SPDX-License-Identifier: 0BSD
using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Havok;
using Xunit;
using Fixture = BethesdaMultitool.Tests.Core.Formats.Havok.Havok2010BehaviorFixture;

namespace BethesdaMultitool.Tests.Core.Formats.Havok;

/// <summary>Authored startup storage, raw values and malformed boundaries without executing a behavior graph.</summary>
public sealed class Havok2010StartupReaderTests
{
    /// <summary>Preserves graph/state linkage, duplicate slots and uninterpreted callbacks without state activation.</summary>
    [Fact]
    public void ReadsRootStateAndOpaqueRelationships()
    {
        var file = Read(Fixture.Create(includeStartup: true));
        var graph = Assert.Single(file.BehaviorGraphs);
        var data = Assert.Single(file.BehaviorGraphData);
        var machine = Assert.Single(file.StateMachines);
        var state = Assert.Single(file.StateMachineStates);
        var opaque = new Havok2010Address(1, Fixture.StartupOpaque);
        Assert.Equal(graph.Address, Assert.Single(file.NamedVariants).Object);
        Assert.Equal("AuthoredStartupGraph", graph.Name);
        Assert.Equal(new Havok2010Address(1, Fixture.FirstBindings), graph.VariableBindingSet);
        Assert.Equal(data.Address, graph.Data);
        Assert.Equal(Assert.Single(file.VariableValueSets).Address, data.VariableInitialValues);
        Assert.Equal(Assert.Single(file.BehaviorGraphStrings).Address, data.StringData);
        Assert.Equal(machine.Address, graph.RootGenerator);
        Assert.Equal("StartupStateMachine", machine.Name);
        Assert.Equal(graph.VariableBindingSet, machine.VariableBindingSet);
        Assert.Equal(42, machine.StartStateId);
        Assert.Equal(-1, machine.SyncVariableIndex);
        Assert.Equal((sbyte)2, machine.StartStateMode);
        Assert.Equal(opaque, machine.StartStateChooser);
        Assert.Equal(opaque, machine.WildcardTransitions);
        Assert.Equal(new Havok2010Address?[] { state.Address, null, state.Address }, machine.States);
        Assert.Equal(new Havok2010Address?[] { opaque, null, opaque }, state.Listeners);
        Assert.Equal(new Havok2010Address(1, Fixture.SecondBindings), state.VariableBindingSet);
        Assert.Equal(opaque, state.EnterNotifyEvents);
        Assert.Equal(opaque, state.ExitNotifyEvents);
        Assert.Equal(opaque, state.Transitions);
        Assert.Equal(Assert.Single(file.ManualSelectors).Address, state.Generator);
        Assert.Equal("StoredState", state.Name);
        Assert.Equal(42, state.StateId);
        Assert.Equal(.25f, state.Probability);
        Assert.True(state.Enable);
        Assert.Equal("FixtureUninterpretedModifier", Assert.Single(file.Objects,
            item => item.Address == opaque).ClassName);
    }

    /// <summary>Stored selector/offset inputs and modifier order remain distinct from runtime caches.</summary>
    [Fact]
    public void ReadsSelectorsOffsetsAndOrderedModifiers()
    {
        var file = Read(Fixture.Create(includeStartup: true));
        var selector = Assert.Single(file.ManualSelectors);
        var offset = Assert.Single(file.OffsetGenerators);
        var modifiers = Assert.Single(file.ModifierLists);
        var opaque = new Havok2010Address(1, Fixture.StartupOpaque);
        Assert.Equal("StoredSelector", selector.Name);
        Assert.Equal(new Havok2010Address(1, Fixture.FirstBindings), selector.VariableBindingSet);
        Assert.Equal((sbyte)2, selector.SelectedGeneratorIndex);
        Assert.Equal(new Havok2010Address?[] { offset.Address, null, offset.Address }, selector.Generators);
        Assert.Equal("StoredOffset", offset.Name);
        Assert.Equal(new Havok2010Address(1, Fixture.SecondBindings), offset.VariableBindingSet);
        Assert.Equal(Assert.Single(file.BlenderGenerators).Address, offset.DefaultGenerator);
        Assert.Equal(new Havok2010Address(1, Fixture.FirstClip), offset.OffsetClipGenerator);
        Assert.Equal(0x80000000u, BitConverter.SingleToUInt32Bits(offset.OffsetVariable));
        Assert.Equal(-1f, offset.OffsetRangeStart);
        Assert.Equal(2f, offset.OffsetRangeEnd);
        Assert.Equal("StoredModifiers", modifiers.Name);
        Assert.Equal(selector.VariableBindingSet, modifiers.VariableBindingSet);
        Assert.True(modifiers.Enable);
        Assert.Equal(new Havok2010Address?[]
        {
            new(1, Fixture.ExpressionModifier), opaque, null, opaque
        }, modifiers.Modifiers);
        // The stored generator references form a cycle; structural decoding must not execute or recurse through it.
        Assert.Equal(Assert.Single(file.StateMachines).Address,
            Assert.Single(file.BlenderChildren, child => child.Address.Offset == Fixture.FirstChild).Generator);
    }

    /// <summary>Six-byte info entries, all word bits and quad components are copied without type inference.</summary>
    [Fact]
    public void OwnsRawValuesAndPreservesSixByteMetadata()
    {
        var fixture = Fixture.Create(includeStartup: true);
        var file = Read(fixture);
        Array.Fill(fixture.Bytes, (byte)0);
        var infos = Assert.Single(file.BehaviorGraphData).VariableInfos;
        Assert.Equal(2, infos.Length);
        Assert.Equal(new Havok2010VariableInfo(-2, 0x8001, -3), infos[0]);
        Assert.Equal(new Havok2010VariableInfo(4, 0x1234, 5), infos[1]);
        var values = Assert.Single(file.VariableValueSets);
        Assert.Equal(new uint[] { uint.MaxValue, 0x80000000, 0x7fc01234, 0x3f000000 }, values.WordVariableValues);
        var quad = Assert.Single(values.QuadVariableValues);
        Assert.Equal(0x80000000u, BitConverter.SingleToUInt32Bits(quad.X));
        Assert.Equal(1f, quad.Y);
        Assert.Equal(0x7fc01234u, BitConverter.SingleToUInt32Bits(quad.Z));
        Assert.Equal(-2f, quad.W);
        var opaque = new Havok2010Address(1, Fixture.StartupOpaque);
        Assert.Equal(new Havok2010Address?[] { opaque, null, opaque }, values.VariantVariableValues);
        Assert.Equal("StoredState", Assert.Single(file.StateMachineStates).Name);
        Assert.NotEqual((byte)0, file.SourceBytes[0]);
    }

    /// <summary>Unknown signed kinds and nonfinite scalars remain data for later semantic admission.</summary>
    [Fact]
    public void PreservesUninterpretedModesAndScalars()
    {
        var fixture = Fixture.Create(includeStartup: true);
        fixture.Bytes[fixture.DataStart + Fixture.BaseGenerator + 0x56] = 0xff;
        fixture.Bytes[fixture.DataStart + Fixture.StartupSelector + 0x34] = 0x80;
        Fixture.Put(fixture.Bytes, fixture.DataStart + Fixture.StartupState + 0x40, 0x7fc01234);
        Fixture.Put(fixture.Bytes, fixture.DataStart + Fixture.StartupOffset + 0x4c, 0x7f800000);
        var file = Read(fixture);
        Assert.Equal((sbyte)-2, Assert.Single(file.BehaviorGraphs).VariableMode);
        Assert.Equal((sbyte)-1, Assert.Single(file.StateMachines).StartStateMode);
        Assert.Equal((sbyte)-128, Assert.Single(file.ManualSelectors).SelectedGeneratorIndex);
        Assert.Equal(0x7fc01234u, BitConverter.SingleToUInt32Bits(Assert.Single(file.StateMachineStates).Probability));
        Assert.True(float.IsPositiveInfinity(Assert.Single(file.OffsetGenerators).OffsetRangeEnd));
    }

    /// <summary>Stored current-state, selected-child and cached-offset values cannot replace authored inputs.</summary>
    [Fact]
    public void DoesNotSubstituteSerializedRuntimeState()
    {
        var fixture = Fixture.Create(includeStartup: true);
        var file = Read(fixture);
        Assert.Equal(42, Assert.Single(file.StateMachines).StartStateId);
        Assert.Equal((sbyte)2, Assert.Single(file.ManualSelectors).SelectedGeneratorIndex);
        Assert.Equal(0x80000000u, BitConverter.SingleToUInt32Bits(Assert.Single(file.OffsetGenerators).OffsetVariable));
        Assert.Equal(99u, BinaryPrimitives.ReadUInt32LittleEndian(
            file.SourceBytes.AsSpan(fixture.DataStart + Fixture.BaseGenerator + 0x50, 4)));
        Assert.Equal(77u, BinaryPrimitives.ReadUInt32LittleEndian(
            file.SourceBytes.AsSpan(fixture.DataStart + Fixture.BaseGenerator + 0xac, 4)));
        Assert.Equal((byte)0x7f, file.SourceBytes[fixture.DataStart + Fixture.StartupSelector + 0x35]);
        Assert.Equal(999u, BinaryPrimitives.ReadUInt32LittleEndian(
            file.SourceBytes.AsSpan(fixture.DataStart + Fixture.StartupOffset + 0x6c, 4)));
    }

    /// <summary>Every newly interpreted virtual class requires the exact original-profile signature.</summary>
    /// <param name="className">Class whose stored signature is corrupted independently.</param>
    [Theory]
    [InlineData("hkbBehaviorGraph")]
    [InlineData("hkbBehaviorGraphData")]
    [InlineData("hkbVariableValueSet")]
    [InlineData("hkbStateMachine")]
    [InlineData("hkbStateMachineStateInfo")]
    [InlineData("hkbManualSelectorGenerator")]
    [InlineData("BSOffsetAnimationGenerator")]
    [InlineData("hkbModifierList")]
    public void RejectsChangedClassSignature(string className)
    {
        var fixture = Fixture.Create(includeStartup: true);
        Fixture.Put(fixture.Bytes, fixture.Signatures[className], 1);
        Assert.Throws<NotSupportedException>(() => Read(fixture));
    }

    /// <summary>Complete fixed layout admission precedes decoding even for otherwise valid object relocations.</summary>
    /// <param name="address">Virtual object moved to the last four bytes of the data section.</param>
    [Theory]
    [InlineData(Fixture.StartupGraph)]
    [InlineData(Fixture.StartupData)]
    [InlineData(Fixture.StartupValues)]
    [InlineData(Fixture.BaseGenerator)]
    [InlineData(Fixture.StartupState)]
    [InlineData(Fixture.StartupSelector)]
    [InlineData(Fixture.StartupOffset)]
    [InlineData(Fixture.StartupModifiers)]
    public void RejectsTruncatedFixedObject(int address)
    {
        var fixture = Fixture.Create(includeStartup: true);
        foreach (var entry in fixture.PointerFixups.Values)
        {
            if (BinaryPrimitives.ReadInt32LittleEndian(fixture.Bytes.AsSpan(entry + 4)) == address)
            {
                Fixture.Put(fixture.Bytes, entry + 4, Fixture.PayloadLength - 4);
            }
        }
        Fixture.Put(fixture.Bytes, fixture.VirtualFixups[address], Fixture.PayloadLength - 4);
        Assert.Throws<InvalidDataException>(() => Read(fixture));
    }

    /// <summary>Counts cannot exceed authored capacities for raw values or graph relationship arrays.</summary>
    /// <param name="field">Array header within the independent fixture data.</param>
    [Theory]
    [InlineData(Fixture.StartupData + 0x14)]
    [InlineData(Fixture.StartupValues + 0x08)]
    [InlineData(Fixture.StartupValues + 0x14)]
    [InlineData(Fixture.StartupValues + 0x20)]
    [InlineData(Fixture.BaseGenerator + 0x5c)]
    [InlineData(Fixture.StartupState + 0x1c)]
    [InlineData(Fixture.StartupSelector + 0x28)]
    [InlineData(Fixture.StartupModifiers + 0x2c)]
    public void RejectsArrayCountBeyondCapacity(int field)
    {
        var fixture = Fixture.Create(includeStartup: true);
        Fixture.Put(fixture.Bytes, fixture.DataStart + field + 4, int.MaxValue);
        Assert.Throws<InvalidDataException>(() => Read(fixture));
    }

    /// <summary>Accepted counts still require complete six-byte metadata, words and four-component values.</summary>
    /// <param name="field">Array header whose relocation is moved near the end of source data.</param>
    [Theory]
    [InlineData(Fixture.StartupData + 0x14)]
    [InlineData(Fixture.StartupValues + 0x08)]
    [InlineData(Fixture.StartupValues + 0x14)]
    [InlineData(Fixture.StartupValues + 0x20)]
    public void RejectsIncompleteArrayStorage(int field)
    {
        var fixture = Fixture.Create(includeStartup: true);
        Fixture.Put(fixture.Bytes, fixture.PointerFixups[field] + 4, Fixture.PayloadLength - 4);
        Assert.Throws<InvalidDataException>(() => Read(fixture));
    }

    /// <summary>Opaque does not mean unchecked: referenced generators and callback containers need declared identities.</summary>
    /// <param name="field">Object-pointer field to replace with undeclared data.</param>
    [Theory]
    [InlineData(Fixture.StartupGraph + 0x50)]
    [InlineData(Fixture.BaseGenerator + 0x34)]
    [InlineData(Fixture.BaseGenerator + 0x68)]
    [InlineData(Fixture.StartupState + 0x30)]
    [InlineData(Fixture.StartupOffset + 0x30)]
    public void RejectsUndeclaredReferencedObject(int field)
    {
        var fixture = Fixture.Create(includeStartup: true);
        Fixture.Put(fixture.Bytes, fixture.PointerFixups[field] + 4, 1800);
        var error = Assert.Throws<InvalidDataException>(() => Read(fixture));
        Assert.Contains("virtual object", error.Message, StringComparison.Ordinal);
    }

    /// <summary>State and modifier enable fields remain strict hkBool values.</summary>
    /// <param name="field">Boolean field to corrupt.</param>
    [Theory]
    [InlineData(Fixture.StartupState + 0x44)]
    [InlineData(Fixture.StartupModifiers + 0x28)]
    public void RejectsInvalidBoolean(int field)
    {
        var fixture = Fixture.Create(includeStartup: true);
        fixture.Bytes[fixture.DataStart + field] = 2;
        Assert.Throws<InvalidDataException>(() => Read(fixture));
    }

    /// <summary>Uses the current test cancellation token for each independent structural read.</summary>
    /// <param name="fixture">Owned synthetic input with separately authored layouts.</param>
    /// <returns>Parsed storage; no graph evaluation is requested.</returns>
    private static Havok2010Packfile Read(Fixture fixture) =>
        Havok2010PackfileReader.Read(fixture.Bytes, TestContext.Current.CancellationToken);
}
