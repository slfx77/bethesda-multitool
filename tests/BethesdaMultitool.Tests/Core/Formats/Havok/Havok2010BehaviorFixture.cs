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
    internal const int BaseGenerator = 1600;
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
    internal const int BoneSwitch = 1808;
    internal const int BoneSwitchChild = 1872;
    internal const int ClipTriggers = 1936;
    internal const int TriggerPayload = 1968;
    internal const int StartupGraph = 2048;
    internal const int StartupData = 2240;
    internal const int StartupValues = 2336;
    internal const int StartupState = 2400;
    internal const int StartupSelector = 2480;
    internal const int StartupOffset = 2544;
    internal const int StartupModifiers = 2688;
    internal const int StartupOpaque = 2768;
    internal const int PayloadLength = 32768;

    /// <summary>Creates four ordered children, partial masks, bound weights and exact raw timing fields.</summary>
    /// <param name="aliasedBindings">Optional count of bindings sharing a long string, for decoded-budget coverage.</param>
    /// <param name="includeStartup">Adds authored root, state, selector and offset records with opaque modifier identities.</param>
    /// <param name="includeBoneSwitch">Adds an original bone switch with null and repeated child references.</param>
    /// <param name="includeTriggers">Adds ordered clip events with null and declared opaque payloads.</param>
    internal static Havok2010BehaviorFixture Create(int aliasedBindings = 0, bool includeStartup = false,
        bool includeBoneSwitch = false, bool includeTriggers = false)
    {
        const int classStart = 160;
        const int classLength = 1024;
        const int dataStart = classStart + classLength;
        var classes = new byte[classLength];
        var data = new byte[PayloadLength];
        var classOffsets = new Dictionary<string, int>();
        var classCursor = 0;
        var declaredClasses = new List<(string, uint)>
        {
            ("hkRootLevelContainer", 0x2772c11e), ("hkbBlenderGenerator", 0x22df7147),
            ("hkbStateMachine", 0x816c1dcb), ("hkbBlenderGeneratorChild", 0xe2b384b0),
            ("hkbBoneWeightArray", 0xcd902b77), ("hkbClipGenerator", 0x333b85b9),
            ("hkbVariableBindingSet", 0x338ad4ff), ("hkbEvaluateExpressionModifier", 0xf900f6be),
            ("hkbExpressionDataArray", 0x4b9ee1a2), ("hkbModifierGenerator", 0x1f81fae6),
            ("hkbBehaviorGraphStringData", 0xc713064e), ("hkbBehaviorReferenceGenerator", 0x0fcb5423)
        };
        if (includeStartup)
        {
            declaredClasses.AddRange(new (string, uint)[]
            {
                ("hkbBehaviorGraph", 0xb1218f86), ("hkbBehaviorGraphData", 0x095aca5d),
                ("hkbVariableValueSet", 0x27812d8d), ("hkbStateMachineStateInfo", 0x0ed7f9d0),
                ("hkbManualSelectorGenerator", 0xd932fab8), ("BSOffsetAnimationGenerator", 0xb8571122),
                ("hkbModifierList", 0xa4180ca1), ("FixtureUninterpretedModifier", 0x12345678)
            });
        }
        if (includeBoneSwitch)
        {
            declaredClasses.Add(("BSBoneSwitchGenerator", 0xf33d3eea));
            declaredClasses.Add(("BSBoneSwitchGeneratorBoneData", 0xc1215be6));
        }
        if (includeTriggers)
        {
            declaredClasses.Add(("hkbClipTriggerArray", 0x59c23a0f));
            declaredClasses.Add(("FixtureUninterpretedTriggerPayload", 0x12345679));
        }
        foreach (var (name, signature) in declaredClasses)
        {
            Put(classes, classCursor, signature);
            classes[classCursor + 4] = 9;
            classOffsets.Add(name, classCursor + 5);
            classCursor += 5 + Encoding.UTF8.GetBytes(name + "\0", classes.AsSpan(classCursor + 5));
        }
        var local = new List<(int Source, int Target)>();
        var cursor = includeStartup ? 4096 : 2048;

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
        Text(root + 4, includeStartup ? "hkbBehaviorGraph" : "hkbModifierGenerator");
        local.Add((root + 8, includeStartup ? StartupGraph : ModifierGenerator));
        Text(ModifierGenerator + 0x20, "BodyWeightBlendModifier");
        local.Add((ModifierGenerator + 0x28, ExpressionModifier));
        local.Add((ModifierGenerator + 0x2c, Blender));
        Text(Blender + 0x20, "BodyWeightBlend");
        BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(Blender + 0x38), -1);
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
        if (includeTriggers)
        {
            local.Add((FirstClip + 0x2c, ClipTriggers));
            var triggers = Array(ClipTriggers + 8, 2, 16);
            Put(data, triggers, 0xbf800000);
            Put(data, triggers + 4, 26);
            data[triggers + 12] = 1;
            Put(data, triggers + 16, 0x3f000000);
            Put(data, triggers + 20, uint.MaxValue);
            local.Add((triggers + 24, TriggerPayload));
            data[triggers + 29] = 1;
            data[triggers + 30] = 1;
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
        if (includeBoneSwitch)
        {
            Text(BoneSwitch + 0x20, "AuthoredBoneSwitch");
            local.Add((BoneSwitch + 8, FirstBindings));
            local.Add((BoneSwitch + 0x30, BaseGenerator));
            var switchChildren = Array(BoneSwitch + 0x34, 3, 4);
            local.Add((switchChildren, BoneSwitchChild));
            local.Add((switchChildren + 8, BoneSwitchChild));
            local.Add((BoneSwitchChild + 8, SecondBindings));
            local.Add((BoneSwitchChild + 0x20, FirstClip));
            local.Add((BoneSwitchChild + 0x24, FirstMask));
        }
        if (includeStartup)
        {
            Text(StartupGraph + 0x20, "AuthoredStartupGraph");
            data[StartupGraph + 0x28] = 0xfe;
            local.Add((StartupGraph + 8, FirstBindings));
            local.Add((StartupGraph + 0x4c, BaseGenerator));
            local.Add((StartupGraph + 0x50, StartupData));
            local.Add((StartupData + 0x50, StartupValues));
            local.Add((StartupData + 0x54, GraphStrings));
            var propertyNames = Array(GraphStrings + 0x2c, 1, 4);
            Text(propertyNames, "IsMale");
            var infos = Array(StartupData + 0x14, 2, 6);
            BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(infos), -2);
            BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(infos + 2), 0x8001);
            data[infos + 4] = 0xfd;
            data[infos + 5] = 0xa5;
            BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(infos + 6), 4);
            BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(infos + 8), 0x1234);
            data[infos + 10] = 5;
            data[infos + 11] = 0x5a;
            var words = Array(StartupValues + 8, 4, 4);
            Put(data, words, uint.MaxValue);
            Put(data, words + 4, 0x80000000);
            Put(data, words + 8, 0x7fc01234);
            Put(data, words + 12, 0x3f000000);
            var quads = Array(StartupValues + 0x14, 1, 16);
            Put(data, quads, 0x80000000);
            Put(data, quads + 4, 0x3f800000);
            Put(data, quads + 8, 0x7fc01234);
            Put(data, quads + 12, 0xc0000000);
            var variants = Array(StartupValues + 0x20, 3, 4);
            local.Add((variants, StartupOpaque));
            local.Add((variants + 8, StartupOpaque));
            Text(BaseGenerator + 0x20, "StartupStateMachine");
            local.Add((BaseGenerator + 8, FirstBindings));
            local.Add((BaseGenerator + 0x34, StartupOpaque));
            Put(data, BaseGenerator + 0x38, 42);
            Put(data, BaseGenerator + 0x4c, uint.MaxValue);
            Put(data, BaseGenerator + 0x50, 99);
            data[BaseGenerator + 0x56] = 2;
            Put(data, BaseGenerator + 0xac, 77);
            var states = Array(BaseGenerator + 0x5c, 3, 4);
            local.Add((states, StartupState));
            local.Add((states + 8, StartupState));
            local.Add((BaseGenerator + 0x68, StartupOpaque));
            local.Add((StartupState + 8, SecondBindings));
            var listeners = Array(StartupState + 0x1c, 3, 4);
            local.Add((listeners, StartupOpaque));
            local.Add((listeners + 8, StartupOpaque));
            local.Add((StartupState + 0x28, StartupOpaque));
            local.Add((StartupState + 0x2c, StartupOpaque));
            local.Add((StartupState + 0x30, StartupOpaque));
            local.Add((StartupState + 0x34, StartupSelector));
            Text(StartupState + 0x38, "StoredState");
            Put(data, StartupState + 0x3c, 42);
            Put(data, StartupState + 0x40, 0x3e800000);
            data[StartupState + 0x44] = 1;
            Text(StartupSelector + 0x20, "StoredSelector");
            local.Add((StartupSelector + 8, FirstBindings));
            var generators = Array(StartupSelector + 0x28, 3, 4);
            local.Add((generators, StartupOffset));
            local.Add((generators + 8, StartupOffset));
            data[StartupSelector + 0x34] = 2;
            data[StartupSelector + 0x35] = 0x7f;
            Text(StartupOffset + 0x20, "StoredOffset");
            local.Add((StartupOffset + 8, SecondBindings));
            local.Add((StartupOffset + 0x30, Blender));
            local.Add((StartupOffset + 0x40, FirstClip));
            Put(data, StartupOffset + 0x44, 0x80000000);
            Put(data, StartupOffset + 0x48, 0xbf800000);
            Put(data, StartupOffset + 0x4c, 0x40000000);
            Put(data, StartupOffset + 0x68, 0x3f800000);
            Put(data, StartupOffset + 0x6c, 999);
            Text(StartupModifiers + 0x20, "StoredModifiers");
            local.Add((StartupModifiers + 8, FirstBindings));
            data[StartupModifiers + 0x28] = 1;
            var modifiers = Array(StartupModifiers + 0x2c, 4, 4);
            local.Add((modifiers, ExpressionModifier));
            local.Add((modifiers + 4, StartupOpaque));
            local.Add((modifiers + 12, StartupOpaque));
        }
        var objects = new List<(int Address, string Class)>
        {
            (0, "hkRootLevelContainer"), (Blender, "hkbBlenderGenerator"), (BaseGenerator, "hkbStateMachine"),
            (FirstMask, "hkbBoneWeightArray"), (SecondMask, "hkbBoneWeightArray"),
            (FirstBindings, "hkbVariableBindingSet"), (SecondBindings, "hkbVariableBindingSet"),
            (ExpressionModifier, "hkbEvaluateExpressionModifier"), (ExpressionArray, "hkbExpressionDataArray"),
            (ModifierGenerator, "hkbModifierGenerator"), (GraphStrings, "hkbBehaviorGraphStringData"),
            (BehaviorReference, "hkbBehaviorReferenceGenerator")
        };
        if (includeStartup)
        {
            objects.AddRange(new (int, string)[]
            {
                (StartupGraph, "hkbBehaviorGraph"), (StartupData, "hkbBehaviorGraphData"),
                (StartupValues, "hkbVariableValueSet"), (StartupState, "hkbStateMachineStateInfo"),
                (StartupSelector, "hkbManualSelectorGenerator"), (StartupOffset, "BSOffsetAnimationGenerator"),
                (StartupModifiers, "hkbModifierList"), (StartupOpaque, "FixtureUninterpretedModifier")
            });
        }
        if (includeBoneSwitch)
        {
            objects.Add((BoneSwitch, "BSBoneSwitchGenerator"));
            objects.Add((BoneSwitchChild, "BSBoneSwitchGeneratorBoneData"));
        }
        if (includeTriggers)
        {
            objects.Add((ClipTriggers, "hkbClipTriggerArray"));
            objects.Add((TriggerPayload, "FixtureUninterpretedTriggerPayload"));
        }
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
