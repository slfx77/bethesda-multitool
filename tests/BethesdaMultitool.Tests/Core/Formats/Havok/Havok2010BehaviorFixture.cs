// SPDX-License-Identifier: 0BSD
using System.Buffers.Binary;
using System.Text;

namespace BethesdaMultitool.Tests.Core.Formats.Havok;

/// <summary>Independent fixed graph records and relocation tables; no production writer or retail payload.</summary>
internal sealed record Havok2010BehaviorFixture(byte[] Bytes, int DataStart,
    IReadOnlyDictionary<string, int> Signatures, IReadOnlyDictionary<int, int> PointerFixups,
    IReadOnlyDictionary<int, int> VirtualFixups)
{
    internal const int Blender = 64;
    internal const int BaseGenerator = 192;
    internal const int FirstChild = 256;
    internal const int FirstMask = 448;
    internal const int SecondMask = 496;
    internal const int FirstClip = 576;
    internal const int FirstBindings = 1200;
    internal const int SecondBindings = 1232;
    internal const int ExpressionModifier = 1264;
    internal const int ExpressionArray = 1328;
    internal const int ModifierGenerator = 1360;
    internal const int GraphStrings = 1408;
    internal const int BehaviorReference = 1488;
    internal const int PayloadLength = 32768;

    /// <summary>Creates four ordered children, partial masks, bound weights and exact raw timing fields.</summary>
    /// <param name="aliasedBindings">Optional count of bindings sharing a long string, for decoded-budget coverage.</param>
    internal static Havok2010BehaviorFixture Create(int aliasedBindings = 0)
    {
        const int classStart = 160;
        const int classLength = 1024;
        const int dataStart = classStart + classLength;
        var classes = new byte[classLength];
        var data = new byte[PayloadLength];
        var classOffsets = new Dictionary<string, int>();
        var classCursor = 0;
        foreach (var (name, signature) in new (string, uint)[]
        {
            ("hkRootLevelContainer", 0x2772c11e), ("hkbBlenderGenerator", 0x22df7147),
            ("hkbStateMachine", 0x816c1dcb), ("hkbBlenderGeneratorChild", 0xe2b384b0),
            ("hkbBoneWeightArray", 0xcd902b77), ("hkbClipGenerator", 0x333b85b9),
            ("hkbVariableBindingSet", 0x338ad4ff), ("hkbEvaluateExpressionModifier", 0xf900f6be),
            ("hkbExpressionDataArray", 0x4b9ee1a2), ("hkbModifierGenerator", 0x1f81fae6),
            ("hkbBehaviorGraphStringData", 0xc713064e), ("hkbBehaviorReferenceGenerator", 0x0fcb5423)
        })
        {
            Put(classes, classCursor, signature);
            classes[classCursor + 4] = 9;
            classOffsets.Add(name, classCursor + 5);
            classCursor += 5 + Encoding.UTF8.GetBytes(name + "\0", classes.AsSpan(classCursor + 5));
        }
        var local = new List<(int Source, int Target)>();
        var cursor = 2048;

        // Allocate one independent string and attach a serialized pointer to its exact bytes.
        void Text(int field, string? value)
        {
            if (value is null)
            {
                return;
            }
            local.Add((field, cursor));
            cursor += Encoding.UTF8.GetBytes(value + "\0", data.AsSpan(cursor));
        }

        // Allocate an array without invoking the reader's layout or range helpers.
        int Array(int field, int count, int stride)
        {
            Put(data, field + 4, (uint)count);
            Put(data, field + 8, (uint)count | 0x80000000);
            var start = cursor;
            if (count != 0)
            {
                local.Add((field, start));
                cursor += count * stride;
            }
            return start;
        }

        var root = Array(0, 1, 12);
        Text(root, "FixtureGraph");
        Text(root + 4, "hkbModifierGenerator");
        local.Add((root + 8, ModifierGenerator));
        Text(ModifierGenerator + 0x20, "BodyWeightBlendModifier");
        local.Add((ModifierGenerator + 0x28, ExpressionModifier));
        local.Add((ModifierGenerator + 0x2c, Blender));
        Text(Blender + 0x20, "BodyWeightBlend");
        var children = Array(Blender + 0x40, 4, 4);
        for (var index = 0; index < 4; index++)
        {
            var child = FirstChild + index * 48;
            local.Add((children + index * 4, child));
            local.Add((child + 0x20, index == 0 ? BaseGenerator : FirstClip + (index - 1) * 208));
            if (index != 0)
            {
                local.Add((child + 0x24, index == 2 ? SecondMask : FirstMask));
            }
            Put(data, child + 0x28, index == 0 ? 0x3f800000u : 0u);
            Put(data, child + 0x2c, index == 0 ? 0x3f800000u : 0u);
        }
        local.Add((FirstChild + 48 + 8, FirstBindings));
        local.Add((FirstChild + 96 + 8, SecondBindings));
        foreach (var mask in new[] { FirstMask, SecondMask })
        {
            var values = Array(mask + 0x1c, 3, 4);
            Put(data, values, 0u);
            Put(data, values + 4, 0x3f800000);
            Put(data, values + 8, mask == FirstMask ? 0u : 0x3f000000u);
        }
        for (var index = 0; index < 3; index++)
        {
            var clip = FirstClip + index * 208;
            Text(clip + 0x20, $"Clip{index}");
            Text(clip + 0x28, $"Animations\\Authored{index}.hkx");
            Put(data, clip + 0x30, index == 0 ? 0x3e1ba5e3u : index == 1 ? 0x3e4ccccdu : 0u);
            Put(data, clip + 0x3c, 0x3f800000);
            BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(clip + 0x48), -1);
            data[clip + 0x4a] = index == 2 ? (byte)2 : (byte)1;
        }
        foreach (var binding in new[] { FirstBindings, SecondBindings })
        {
            var count = binding == FirstBindings && aliasedBindings != 0 ? aliasedBindings : 1;
            var entries = Array(binding + 8, count, 32);
            Put(data, binding + 0x14, uint.MaxValue);
            var stringStart = cursor;
            Text(entries, aliasedBindings != 0 && binding == FirstBindings ? new string('x', 8192) : "weight");
            for (var index = 0; index < count; index++)
            {
                var entry = entries + index * 32;
                if (index != 0)
                {
                    local.Add((entry, stringStart));
                }
                Put(data, entry + 0x14, binding == FirstBindings ? 28u : 16u);
                data[entry + 0x18] = 0xff;
            }
        }
        Text(ExpressionModifier + 0x20, "BodyMorphWeightExpressionModifier");
        data[ExpressionModifier + 0x28] = 1;
        local.Add((ExpressionModifier + 0x2c, ExpressionArray));
        var expressions = Array(ExpressionArray + 8, 2, 16);
        Text(expressions, "bodyMorphWeight = clamp((1 - 2*weapAdj), 0 , 1)");
        Text(expressions + 16, "bodyMorphMuscular = clamp((2*weapAdj), 0 , 1)");
        foreach (var entry in new[] { expressions, expressions + 16 })
        {
            Put(data, entry + 4, uint.MaxValue);
            Put(data, entry + 8, uint.MaxValue);
        }
        var variables = Array(GraphStrings + 0x20, 29, 4);
        Text(variables + 16 * 4, "bodyMorphWeight");
        Text(variables + 22 * 4, "weapAdj");
        Text(variables + 28 * 4, "bodyMorphMuscular");
        Text(BehaviorReference + 0x20, "AuthoredBehavior");
        Text(BehaviorReference + 0x28, @"Behaviors\MT_Behavior.hkx");
        var objects = new List<(int Address, string Class)>
        {
            (0, "hkRootLevelContainer"), (Blender, "hkbBlenderGenerator"), (BaseGenerator, "hkbStateMachine"),
            (FirstMask, "hkbBoneWeightArray"), (SecondMask, "hkbBoneWeightArray"),
            (FirstBindings, "hkbVariableBindingSet"), (SecondBindings, "hkbVariableBindingSet"),
            (ExpressionModifier, "hkbEvaluateExpressionModifier"), (ExpressionArray, "hkbExpressionDataArray"),
            (ModifierGenerator, "hkbModifierGenerator"), (GraphStrings, "hkbBehaviorGraphStringData"),
            (BehaviorReference, "hkbBehaviorReferenceGenerator")
        };
        for (var index = 0; index < 4; index++)
        {
            objects.Add((FirstChild + index * 48, "hkbBlenderGeneratorChild"));
        }
        for (var index = 0; index < 3; index++)
        {
            objects.Add((FirstClip + index * 208, "hkbClipGenerator"));
        }
        var virtualStart = PayloadLength + local.Count * 8;
        var end = virtualStart + objects.Count * 12;
        var bytes = new byte[dataStart + end];
        Put(bytes, 0, 0x57e0e057);
        Put(bytes, 4, 0x10c0c010);
        Put(bytes, 12, 8);
        new byte[] { 4, 1, 0, 1 }.CopyTo(bytes, 16);
        Put(bytes, 20, 2);
        Put(bytes, 24, 1);
        Put(bytes, 36, (uint)classOffsets["hkRootLevelContainer"]);
        Encoding.UTF8.GetBytes("hk_2010.2.0-r1\0", bytes.AsSpan(40));
        for (var section = 0; section < 2; section++)
        {
            var header = 64 + section * 48;
            Encoding.UTF8.GetBytes(section == 0 ? "__classnames__\0" : "__data__\0", bytes.AsSpan(header, 19));
            Put(bytes, header + 20, (uint)(section == 0 ? classStart : dataStart));
            foreach (var (offset, value) in new (int, int)[]
            {
                (24, PayloadLength), (28, virtualStart), (32, virtualStart), (36, end), (40, end), (44, end)
            })
            {
                Put(bytes, header + offset, (uint)(section == 0 ? classLength : value));
            }
        }
        classes.CopyTo(bytes, classStart);
        data.CopyTo(bytes, dataStart);
        cursor = dataStart + PayloadLength;
        var pointerOffsets = new Dictionary<int, int>();
        foreach (var (source, target) in local)
        {
            pointerOffsets.Add(source, cursor);
            Put(bytes, cursor, (uint)source);
            Put(bytes, cursor + 4, (uint)target);
            cursor += 8;
        }
        var virtualOffsets = new Dictionary<int, int>();
        foreach (var (address, type) in objects)
        {
            virtualOffsets.Add(address, cursor);
            Put(bytes, cursor, (uint)address);
            Put(bytes, cursor + 8, (uint)classOffsets[type]);
            cursor += 12;
        }
        return new(bytes, dataStart, classOffsets.ToDictionary(pair => pair.Key, pair => classStart + pair.Value - 5),
            pointerOffsets, virtualOffsets);
    }

    /// <summary>Writes one independent little-endian word, including deliberate malformed fixture fields.</summary>
    internal static void Put(byte[] bytes, int offset, uint value) =>
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(offset, 4), value);
}
