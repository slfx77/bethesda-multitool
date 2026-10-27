// SPDX-License-Identifier: 0BSD
using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Havok;
using Xunit;
using Fixture = BethesdaMultitool.Tests.Core.Formats.Havok.Havok2010BehaviorFixture;

namespace BethesdaMultitool.Tests.Core.Formats.Havok;

/// <summary>Independent ordered graph relationships, raw scalar preservation and hostile structural boundaries.</summary>
public sealed class Havok2010BehaviorReaderTests
{
    /// <summary>Original fixed fields retain ordered nullable references, bindings and owned mask storage.</summary>
    [Fact]
    public void ReadsBoneSwitchRelationshipsWithoutExecutingThem()
    {
        var fixture = Fixture.Create(includeBoneSwitch: true);
        var file = Havok2010PackfileReader.Read(fixture.Bytes, TestContext.Current.CancellationToken);
        Array.Clear(fixture.Bytes);
        var generator = Assert.Single(file.BoneSwitchGenerators);
        var child = Assert.Single(file.BoneSwitchChildren);
        Assert.Equal(new Havok2010Address(1, Fixture.BoneSwitch), generator.Address);
        Assert.Equal("AuthoredBoneSwitch", generator.Name);
        Assert.Equal(new Havok2010Address(1, Fixture.FirstBindings), generator.VariableBindingSet);
        Assert.Equal(new Havok2010Address(1, Fixture.BaseGenerator), generator.DefaultGenerator);
        Assert.Equal(new Havok2010Address?[] { child.Address, null, child.Address }, generator.Children);
        Assert.Equal(new Havok2010Address(1, Fixture.BoneSwitchChild), child.Address);
        Assert.Equal(new Havok2010Address(1, Fixture.SecondBindings), child.VariableBindingSet);
        Assert.Equal(new Havok2010Address(1, Fixture.FirstClip), child.Generator);
        Assert.Equal(new Havok2010Address(1, Fixture.FirstMask), child.BoneWeights);
        Assert.Equal(new[] { 0f, 1f, 0f }, Assert.Single(file.BoneWeightArrays,
            mask => mask.Address == child.BoneWeights).Weights);
        Assert.NotEqual((byte)0, file.SourceBytes[0]);
    }

    /// <summary>Both interpreted switch classes require their exact signatures, extents and bounded child arrays.</summary>
    /// <param name="defect">The independently corrupted serialized boundary.</param>
    [Theory]
    [InlineData("generator-signature")]
    [InlineData("child-signature")]
    [InlineData("generator-extent")]
    [InlineData("child-extent")]
    [InlineData("children-count")]
    public void RejectsMalformedBoneSwitchStorage(string defect)
    {
        var fixture = Fixture.Create(includeBoneSwitch: true);
        if (defect.EndsWith("signature", StringComparison.Ordinal))
        {
            var name = defect.StartsWith("generator", StringComparison.Ordinal)
                ? "BSBoneSwitchGenerator" : "BSBoneSwitchGeneratorBoneData";
            Fixture.Put(fixture.Bytes, fixture.Signatures[name], 1);
            Assert.Throws<NotSupportedException>(() => Havok2010PackfileReader.Read(fixture.Bytes,
                TestContext.Current.CancellationToken));
            return;
        }
        if (defect == "children-count")
        {
            Fixture.Put(fixture.Bytes, fixture.DataStart + Fixture.BoneSwitch + 0x38, 4);
        }
        else
        {
            var address = defect.StartsWith("generator", StringComparison.Ordinal)
                ? Fixture.BoneSwitch : Fixture.BoneSwitchChild;
            foreach (var offset in fixture.PointerFixups.Values)
            {
                if (BinaryPrimitives.ReadInt32LittleEndian(fixture.Bytes.AsSpan(offset + 4)) == address)
                {
                    Fixture.Put(fixture.Bytes, offset + 4, Fixture.PayloadLength - 4);
                }
            }
            Fixture.Put(fixture.Bytes, fixture.VirtualFixups[address], Fixture.PayloadLength - 4);
        }
        Assert.Throws<InvalidDataException>(() => Havok2010PackfileReader.Read(fixture.Bytes,
            TestContext.Current.CancellationToken));
    }

    /// <summary>Adding original-PC graph classes does not admit a big-endian layout as little-endian data.</summary>
    [Fact]
    public void RejectsBigEndianBoneSwitchProfile()
    {
        var fixture = Fixture.Create(includeBoneSwitch: true);
        fixture.Bytes[17] = 0;
        var error = Assert.Throws<NotSupportedException>(() => Havok2010PackfileReader.Read(fixture.Bytes,
            TestContext.Current.CancellationToken));
        Assert.Contains("little-endian", error.Message, StringComparison.Ordinal);
    }

    /// <summary>Retains all four children, masks, bound weights and exact expressions without selecting a pose.</summary>
    [Fact]
    public void ReadsOrderedRelationshipsIncludingZeroWeightChild()
    {
        var file = Havok2010PackfileReader.Read(Fixture.Create().Bytes, TestContext.Current.CancellationToken);
        var blend = Assert.Single(file.BlenderGenerators);
        Assert.Equal("BodyWeightBlend", blend.Name);
        Assert.Equal(0f, blend.ReferencePoseWeightThreshold);
        Assert.Equal((short)0, blend.Flags);
        Assert.Equal((short)-1, blend.IndexOfSyncMasterChild);
        Assert.False(blend.SubtractLastChild);
        Assert.Equal(4, blend.Children.Length);
        var children = blend.Children.Select(address => Assert.Single(file.BlenderChildren,
            child => child.Address == address)).ToArray();
        Assert.Equal(new[] { 1f, 0f, 0f, 0f }, children.Select(child => child.Weight));
        Assert.Null(children[0].BoneWeights);
        Assert.Equal(new Havok2010Address(1, Fixture.BaseGenerator), children[0].Generator);
        Assert.Equal("hkbStateMachine", Assert.Single(file.Objects,
            item => item.Address == children[0].Generator).ClassName);
        Assert.Equal(children[1].BoneWeights, children[3].BoneWeights);
        Assert.NotEqual(children[1].BoneWeights, children[2].BoneWeights);
        Assert.Null(children[3].VariableBindingSet);
        Assert.Equal(new[] { 0f, 1f, .5f }, Assert.Single(file.BoneWeightArrays,
            mask => mask.Address == children[2].BoneWeights).Weights);
        var modifier = Assert.Single(file.ModifierGenerators);
        var expressionModifier = Assert.Single(file.ExpressionModifiers);
        var expressions = Assert.Single(file.ExpressionArrays);
        Assert.Equal(blend.Address, modifier.Generator);
        Assert.Equal(expressionModifier.Address, modifier.Modifier);
        Assert.Equal(expressions.Address, expressionModifier.Expressions);
        Assert.True(expressionModifier.Enable);
        Assert.Equal(new[]
        {
            "bodyMorphWeight = clamp((1 - 2*weapAdj), 0 , 1)",
            "bodyMorphMuscular = clamp((2*weapAdj), 0 , 1)"
        }, expressions.Expressions.Select(expression => expression.Expression));
        Assert.All(expressions.Expressions, expression =>
        {
            Assert.Equal(-1, expression.AssignmentVariableIndex);
            Assert.Equal(-1, expression.AssignmentEventIndex);
        });
        Assert.Empty(file.SplineAnimations);
        Assert.Empty(file.Skeletons);
        Assert.Equal(@"Behaviors\MT_Behavior.hkx", Assert.Single(file.BehaviorReferences).BehaviorName);
    }

    /// <summary>Sync-master indices retain signed source values rather than silently selecting a default.</summary>
    /// <param name="master">The independently authored signed child index.</param>
    [Theory]
    [InlineData(-1)]
    [InlineData(2)]
    [InlineData(-32768)]
    public void PreservesAuthoredSyncMasterIndex(int master)
    {
        var fixture = Fixture.Create();
        BinaryPrimitives.WriteInt16LittleEndian(fixture.Bytes.AsSpan(fixture.DataStart + Fixture.Blender + 0x38),
            checked((short)master));
        var file = Havok2010PackfileReader.Read(fixture.Bytes, TestContext.Current.CancellationToken);
        Assert.Equal((short)master, Assert.Single(file.BlenderGenerators).IndexOfSyncMasterChild);
    }

    /// <summary>Clip events retain source order, end-relative time, signed IDs and opaque payload identity.</summary>
    [Fact]
    public void ReadsOwnedClipTriggersWithoutDispatchingEvents()
    {
        var fixture = Fixture.Create(includeTriggers: true);
        var file = Havok2010PackfileReader.Read(fixture.Bytes, TestContext.Current.CancellationToken);
        Array.Clear(fixture.Bytes);
        var array = Assert.Single(file.ClipTriggerArrays);
        Assert.Equal(new Havok2010Address(1, Fixture.ClipTriggers), array.Address);
        Assert.Equal(array.Address, Assert.Single(file.ClipGenerators,
            clip => clip.Address.Offset == Fixture.FirstClip).Triggers);
        Assert.Collection(array.Triggers,
            trigger => Assert.Equal(new Havok2010ClipTrigger(-1, 26, null, true, false, false), trigger),
            trigger => Assert.Equal(new Havok2010ClipTrigger(.5f, -1,
                new Havok2010Address(1, Fixture.TriggerPayload), false, true, true), trigger));
    }

    /// <summary>Typed trigger arrays retain the reader's signature, array, pointer and Boolean boundaries.</summary>
    /// <param name="defect">One independently malformed field.</param>
    [Theory]
    [InlineData("signature")]
    [InlineData("count")]
    [InlineData("payload")]
    [InlineData("boolean")]
    public void RejectsMalformedClipTriggerStorage(string defect)
    {
        var fixture = Fixture.Create(includeTriggers: true);
        if (defect == "signature")
        {
            Fixture.Put(fixture.Bytes, fixture.Signatures["hkbClipTriggerArray"], 1);
            Assert.Throws<NotSupportedException>(() => Havok2010PackfileReader.Read(fixture.Bytes,
                TestContext.Current.CancellationToken));
            return;
        }
        var triggerStart = BinaryPrimitives.ReadInt32LittleEndian(fixture.Bytes.AsSpan(
            fixture.PointerFixups[Fixture.ClipTriggers + 8] + 4));
        if (defect == "count")
        {
            Fixture.Put(fixture.Bytes, fixture.DataStart + Fixture.ClipTriggers + 12, 3);
        }
        else if (defect == "payload")
        {
            Fixture.Put(fixture.Bytes, fixture.PointerFixups[triggerStart + 24] + 4, Fixture.TriggerPayload + 4);
        }
        else
        {
            fixture.Bytes[fixture.DataStart + triggerStart + 12] = 2;
        }
        Assert.Throws<InvalidDataException>(() => Havok2010PackfileReader.Read(fixture.Bytes,
            TestContext.Current.CancellationToken));
    }

    /// <summary>Raw crops, unresolved binding indices and numeric modes remain distinct from playback behavior.</summary>
    [Fact]
    public void PreservesAuthoredTimingAndVariableIndices()
    {
        var file = Havok2010PackfileReader.Read(Fixture.Create().Bytes, TestContext.Current.CancellationToken);
        var clips = file.ClipGenerators.OrderBy(clip => clip.Address.Offset).ToArray();
        Assert.Equal(3, clips.Length);
        Assert.Equal(0x3e1ba5e3u, BitConverter.SingleToUInt32Bits(clips[0].CropStartAmountLocalTime));
        Assert.Equal(.2f, clips[1].CropStartAmountLocalTime);
        Assert.All(clips, clip =>
        {
            Assert.Equal((short)-1, clip.AnimationBindingIndex);
            Assert.Equal(1f, clip.PlaybackSpeed);
            Assert.Equal((byte)0, clip.Flags);
        });
        Assert.Equal(new byte[] { 1, 1, 2 }, clips.Select(clip => clip.Mode));
        var names = Assert.Single(file.BehaviorGraphStrings).VariableNames;
        Assert.Equal(29, names.Length);
        Assert.Null(names[0]);
        foreach (var (address, index, name) in new[]
        {
            (Fixture.FirstBindings, 28, "bodyMorphMuscular"), (Fixture.SecondBindings, 16, "bodyMorphWeight")
        })
        {
            var set = Assert.Single(file.VariableBindingSets, set => set.Address.Offset == address);
            Assert.Equal(-1, set.IndexOfBindingToEnable);
            var binding = Assert.Single(set.Bindings);
            Assert.Equal("weight", binding.MemberPath);
            Assert.Equal(index, binding.VariableIndex);
            Assert.Equal((sbyte)-1, binding.BitIndex);
            Assert.Equal((sbyte)0, binding.BindingType);
            Assert.Equal(name, names[binding.VariableIndex]);
        }
    }

    /// <summary>Structural reads own their output and preserve raw mask numbers for later semantic admission.</summary>
    [Fact]
    public void OwnsStorageAndPreservesUninterpretedMaskBits()
    {
        var fixture = Fixture.Create();
        var maskPointer = fixture.PointerFixups[Fixture.FirstMask + 0x1c];
        var maskStart = fixture.DataStart + BinaryPrimitives.ReadInt32LittleEndian(fixture.Bytes.AsSpan(maskPointer + 4));
        Fixture.Put(fixture.Bytes, maskStart, 0x80000000);
        Fixture.Put(fixture.Bytes, maskStart + 4, 0x7fc01234);
        var file = Havok2010PackfileReader.Read(fixture.Bytes, TestContext.Current.CancellationToken);
        Array.Fill(fixture.Bytes, (byte)0);
        var mask = Assert.Single(file.BoneWeightArrays, value => value.Address.Offset == Fixture.FirstMask);
        Assert.Equal(0x80000000u, BitConverter.SingleToUInt32Bits(mask.Weights[0]));
        Assert.Equal(0x7fc01234u, BitConverter.SingleToUInt32Bits(mask.Weights[1]));
        Assert.Equal("BodyWeightBlend", Assert.Single(file.BlenderGenerators).Name);
        Assert.NotEqual((byte)0, file.SourceBytes[0]);
    }

    /// <summary>Signed enum storage remains raw; unknown semantic values do not turn into a different positive kind.</summary>
    [Fact]
    public void PreservesSignedBindingAndExpressionKinds()
    {
        var fixture = Fixture.Create();
        var bindingPointer = fixture.PointerFixups[Fixture.FirstBindings + 8];
        var bindingStart = fixture.DataStart + BinaryPrimitives.ReadInt32LittleEndian(fixture.Bytes.AsSpan(bindingPointer + 4));
        fixture.Bytes[bindingStart + 0x19] = 0xfe;
        var expressionPointer = fixture.PointerFixups[Fixture.ExpressionArray + 8];
        var expressionStart = fixture.DataStart + BinaryPrimitives.ReadInt32LittleEndian(fixture.Bytes.AsSpan(expressionPointer + 4));
        fixture.Bytes[expressionStart + 0x0c] = 0xff;
        var file = Havok2010PackfileReader.Read(fixture.Bytes, TestContext.Current.CancellationToken);
        Assert.Equal((sbyte)-2, Assert.Single(Assert.Single(file.VariableBindingSets,
            set => set.Address.Offset == Fixture.FirstBindings).Bindings).BindingType);
        Assert.Equal((sbyte)-1, Assert.Single(file.ExpressionArrays).Expressions[0].EventMode);
    }

    /// <summary>Every newly interpreted class requires the exact original profile signature.</summary>
    /// <param name="className">The single class whose independent signature is changed.</param>
    [Theory]
    [InlineData("hkbBlenderGenerator")]
    [InlineData("hkbBlenderGeneratorChild")]
    [InlineData("hkbBoneWeightArray")]
    [InlineData("hkbClipGenerator")]
    [InlineData("hkbVariableBindingSet")]
    [InlineData("hkbBehaviorGraphStringData")]
    [InlineData("hkbModifierGenerator")]
    [InlineData("hkbEvaluateExpressionModifier")]
    [InlineData("hkbExpressionDataArray")]
    [InlineData("hkbBehaviorReferenceGenerator")]
    public void RejectsChangedClassSignature(string className)
    {
        var fixture = Fixture.Create();
        Fixture.Put(fixture.Bytes, fixture.Signatures[className], 1);
        Assert.Throws<NotSupportedException>(() => Havok2010PackfileReader.Read(fixture.Bytes,
            TestContext.Current.CancellationToken));
    }

    /// <summary>Counts and capacities cannot extend masks, bindings or child lists beyond their source.</summary>
    /// <param name="field">Array header offset within the independent data section.</param>
    /// <param name="count">Malformed count before any allocation or traversal.</param>
    [Theory]
    [InlineData(Fixture.FirstMask + 0x1c, 0x80000000u)]
    [InlineData(Fixture.FirstBindings + 8, 0x7fffffffu)]
    [InlineData(Fixture.Blender + 0x40, 5u)]
    public void RejectsMalformedArrayExtent(int field, uint count)
    {
        var fixture = Fixture.Create();
        Fixture.Put(fixture.Bytes, fixture.DataStart + field + 4, count);
        Assert.Throws<InvalidDataException>(() => Havok2010PackfileReader.Read(fixture.Bytes,
            TestContext.Current.CancellationToken));
    }

    /// <summary>Mask data still requires a complete readable range after its count passes capacity admission.</summary>
    [Fact]
    public void RejectsMaskArrayThatEscapesDataSection()
    {
        var fixture = Fixture.Create();
        Fixture.Put(fixture.Bytes, fixture.PointerFixups[Fixture.FirstMask + 0x1c] + 4, Fixture.PayloadLength - 4);
        Assert.Throws<InvalidDataException>(() => Havok2010PackfileReader.Read(fixture.Bytes,
            TestContext.Current.CancellationToken));
    }

    /// <summary>Known objects must contain their complete fixed fields even when their virtual identities are valid.</summary>
    /// <param name="address">The source object moved to the final four bytes of the data section.</param>
    [Theory]
    [InlineData(Fixture.FirstMask)]
    [InlineData(Fixture.FirstClip)]
    public void RejectsTruncatedFixedObject(int address)
    {
        var fixture = Fixture.Create();
        foreach (var offset in fixture.PointerFixups.Values)
        {
            if (BinaryPrimitives.ReadInt32LittleEndian(fixture.Bytes.AsSpan(offset + 4)) == address)
            {
                Fixture.Put(fixture.Bytes, offset + 4, Fixture.PayloadLength - 4);
            }
        }
        Fixture.Put(fixture.Bytes, fixture.VirtualFixups[address], Fixture.PayloadLength - 4);
        Assert.Throws<InvalidDataException>(() => Havok2010PackfileReader.Read(fixture.Bytes,
            TestContext.Current.CancellationToken));
    }

    /// <summary>A valid in-range pointer cannot substitute undeclared bytes for a graph object.</summary>
    [Fact]
    public void RejectsUndeclaredGeneratorIdentity()
    {
        var fixture = Fixture.Create();
        Fixture.Put(fixture.Bytes, fixture.PointerFixups[Fixture.FirstChild + 0x20] + 4, 1800);
        var error = Assert.Throws<InvalidDataException>(() => Havok2010PackfileReader.Read(fixture.Bytes,
            TestContext.Current.CancellationToken));
        Assert.Contains("virtual object", error.Message, StringComparison.Ordinal);
    }

    /// <summary>Nullable and duplicate child entries are preserved rather than filtered or reordered.</summary>
    [Fact]
    public void PreservesNullAndRepeatedChildren()
    {
        var fixture = Fixture.Create();
        var pointer = fixture.PointerFixups[Fixture.Blender + 0x40];
        var array = BinaryPrimitives.ReadInt32LittleEndian(fixture.Bytes.AsSpan(pointer + 4));
        Fixture.Put(fixture.Bytes, fixture.PointerFixups[array + 12] + 4, Fixture.FirstChild);
        // A null pointer has no relocation; padding may only follow the remaining complete entries.
        var removedFixup = fixture.PointerFixups[array + 4];
        var localEnd = fixture.VirtualFixups.Values.Min();
        fixture.Bytes.AsSpan(removedFixup + 8, localEnd - removedFixup - 8)
            .CopyTo(fixture.Bytes.AsSpan(removedFixup));
        fixture.Bytes.AsSpan(localEnd - 8, 8).Fill(0xff);
        var children = Assert.Single(Havok2010PackfileReader.Read(fixture.Bytes,
            TestContext.Current.CancellationToken).BlenderGenerators).Children;
        Assert.Equal(4, children.Length);
        Assert.Null(children[1]);
        Assert.Equal(children[0], children[3]);
    }

    /// <summary>Serialized Boolean fields reject values outside hkBool without coercion.</summary>
    /// <param name="field">The Boolean field to corrupt.</param>
    [Theory]
    [InlineData(Fixture.Blender + 0x3c)]
    [InlineData(Fixture.ExpressionModifier + 0x28)]
    public void RejectsInvalidBoolean(int field)
    {
        var fixture = Fixture.Create();
        fixture.Bytes[fixture.DataStart + field] = 2;
        Assert.Throws<InvalidDataException>(() => Havok2010PackfileReader.Read(fixture.Bytes,
            TestContext.Current.CancellationToken));
    }

    /// <summary>Repeated valid references cannot evade the existing decoded-storage budget.</summary>
    [Fact]
    public void RejectsAliasedBindingStringExpansion()
    {
        var fixture = Fixture.Create(aliasedBindings: 128);
        var error = Assert.Throws<InvalidDataException>(() => Havok2010PackfileReader.Read(fixture.Bytes,
            TestContext.Current.CancellationToken));
        Assert.Contains("budget", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Preparation cancellation wins before graph parsing or output allocation.</summary>
    [Fact]
    public void ObservesCancellationBeforeGraphDecode()
    {
        var fixture = Fixture.Create();
        Assert.Throws<OperationCanceledException>(() => Havok2010PackfileReader.Read(fixture.Bytes,
            new CancellationToken(true)));
    }
}
