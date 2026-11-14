// SPDX-License-Identifier: 0BSD
using System.Buffers.Binary;
using System.Text;

namespace BethesdaMultitool.Tests.Core.Formats.Havok;

/// <summary>Hand-laid x64 behavior records; literal offsets and values never consult production layout helpers.</summary>
internal sealed record Havok2010X64BehaviorFixture(byte[] Bytes, int DataStart,
    IReadOnlyDictionary<string, int> Signatures, IReadOnlyDictionary<int, int> PointerFixups,
    IReadOnlyDictionary<int, int> VirtualFixups)
{
    internal const int Project = 512, ProjectStrings = 1024, Character = 1536, CharacterStrings = 2048;
    internal const int Graph = 2560, GraphData = 3072, Values = 3584, Machine = 4096, State = 4608;
    internal const int Selector = 5120, Offset = 5632, BoneSwitch = 6144, BoneChild = 6656;
    internal const int Modifiers = 7168, Blender = 7680, BlendChild = 8192, Weights = 8704;
    internal const int Clip = 9216, Triggers = 9728, GraphStrings = 10240, ModifierGenerator = 10752;
    internal const int Reference = 11264, ExpressionModifier = 11776, Expressions = 12288, Bindings = 12800;
    internal const int Opaque = 13312, PayloadLength = 32768;

    /// <summary>Creates all 25 admitted behavior classes plus an uninterpreted non-behavior object.</summary>
    internal static Havok2010X64BehaviorFixture Create()
    {
        const int classStart = 160, classLength = 2048, dataStart = classStart + classLength;
        var classes = new byte[classLength];
        var data = new byte[PayloadLength];
        (string Name, uint Signature, int Address)[] definitions =
        [
            ("hkRootLevelContainer", 0x2772c11e, 0),
            ("hkbProjectData", 0x13a39ba7, Project), ("hkbProjectStringData", 0x076ad60a, ProjectStrings),
            ("hkbCharacterData", 0x300d6808, Character), ("hkbCharacterStringData", 0x655b42bc, CharacterStrings),
            ("hkbBehaviorGraph", 0xb1218f86, Graph), ("hkbBehaviorGraphData", 0x095aca5d, GraphData),
            ("hkbVariableValueSet", 0x27812d8d, Values), ("hkbStateMachine", 0x816c1dcb, Machine),
            ("hkbStateMachineStateInfo", 0x0ed7f9d0, State), ("hkbManualSelectorGenerator", 0xd932fab8, Selector),
            ("BSOffsetAnimationGenerator", 0xb8571122, Offset), ("BSBoneSwitchGenerator", 0xf33d3eea, BoneSwitch),
            ("BSBoneSwitchGeneratorBoneData", 0xc1215be6, BoneChild), ("hkbModifierList", 0xa4180ca1, Modifiers),
            ("hkbBlenderGenerator", 0x22df7147, Blender), ("hkbBlenderGeneratorChild", 0xe2b384b0, BlendChild),
            ("hkbBoneWeightArray", 0xcd902b77, Weights), ("hkbClipGenerator", 0x333b85b9, Clip),
            ("hkbClipTriggerArray", 0x59c23a0f, Triggers), ("hkbBehaviorGraphStringData", 0xc713064e, GraphStrings),
            ("hkbModifierGenerator", 0x1f81fae6, ModifierGenerator),
            ("hkbBehaviorReferenceGenerator", 0x0fcb5423, Reference),
            ("hkbEvaluateExpressionModifier", 0xf900f6be, ExpressionModifier),
            ("hkbExpressionDataArray", 0x4b9ee1a2, Expressions), ("hkbVariableBindingSet", 0x338ad4ff, Bindings),
            ("FixtureOpaque", 0x10203040, Opaque)
        ];
        var classOffsets = new Dictionary<string, int>();
        var classCursor = 0;
        foreach (var definition in definitions)
        {
            Put(classes, classCursor, definition.Signature);
            classes[classCursor + 4] = 9;
            classOffsets.Add(definition.Name, classCursor + 5);
            classCursor += 5 + Encoding.UTF8.GetBytes(definition.Name + "\0", classes.AsSpan(classCursor + 5));
        }
        var local = new List<(int Source, int Target)>();
        var cursor = 14336;
        void Pointer(int field, int target) => local.Add((field, target));
        void Text(int field, string? value)
        {
            if (value is null) return;
            Pointer(field, cursor);
            cursor += Encoding.UTF8.GetBytes(value + "\0", data.AsSpan(cursor));
        }
        int Array(int field, int count, int stride)
        {
            // x64 hkArray: pointer[8], signed count[4], capacity/flags[4].
            Put(data, field + 8, (uint)count);
            Put(data, field + 12, (uint)count | 0x80000000);
            cursor = (cursor + 15) & ~15;
            var start = cursor;
            if (count != 0) { Pointer(field, start); cursor += count * stride; }
            return start;
        }
        void Strings(int field, params string?[] values)
        {
            var start = Array(field, values.Length, 8);
            for (var index = 0; index < values.Length; index++) Text(start + index * 8, values[index]);
        }
        void Pointers(int field, int first)
        {
            var start = Array(field, 3, 8);
            Pointer(start, first);
            Pointer(start + 16, first); // middle element deliberately null
        }
        void Infos(int field)
        {
            var start = Array(field, 2, 6);
            Short(data, start, -3); Short(data, start + 2, unchecked((short)0x8001)); data[start + 4] = 2;
            Short(data, start + 6, 7); Short(data, start + 8, 0x102); data[start + 10] = 0xff;
        }
        var variants = Array(0, 3, 24);
        for (var index = 0; index < 3; index++)
        {
            var address = new[] { Project, Character, Graph }[index];
            Text(variants + index * 24, "root-" + index);
            Text(variants + index * 24 + 8, new[] { "hkbProjectData", "hkbCharacterData", "hkbBehaviorGraph" }[index]);
            Pointer(variants + index * 24 + 16, address);
        }
        Pointer(Project + 32, ProjectStrings); // same offset in both ABIs, not doubled
        Strings(ProjectStrings + 16, "anim-a", null, "anim-c");
        Strings(ProjectStrings + 32, "behavior-a", "behavior-b");
        Strings(ProjectStrings + 48, "character-a", "character-b");
        Strings(ProjectStrings + 64, "event-a", "event-b");
        Text(ProjectStrings + 80, "animations"); Text(ProjectStrings + 88, "behaviors");
        Text(ProjectStrings + 96, "characters"); Text(ProjectStrings + 104, "source"); Text(ProjectStrings + 112, "root");
        Pointer(Character + 152, CharacterStrings); Pointer(Character + 128, Values); Infos(Character + 96);
        Strings(CharacterStrings + 48, "clip-a", "clip-b"); Strings(CharacterStrings + 64, "a.hkx", "b.hkx");
        Strings(CharacterStrings + 80, "IsFemale", "IsMale"); Strings(CharacterStrings + 96, "mapper-a", null);
        Text(CharacterStrings + 160, "character-name"); Text(CharacterStrings + 168, "rig.hkx");
        Text(CharacterStrings + 176, "ragdoll.hkx"); Text(CharacterStrings + 184, "graph.hkx");
        foreach (var address in new[] { Graph, Machine, Selector, Offset, BoneSwitch, Modifiers, Blender,
                     Clip, ModifierGenerator, Reference, ExpressionModifier })
        {
            Pointer(address + 16, Bindings);
            Text(address + 56, "node-" + address);
        }
        foreach (var address in new[] { State, BoneChild, BlendChild, Weights }) Pointer(address + 16, Bindings);
        data[Graph + 72] = 0xfe; Pointer(Graph + 128, Machine); Pointer(Graph + 136, GraphData);
        Infos(GraphData + 32); Pointer(GraphData + 112, Values); Pointer(GraphData + 120, GraphStrings);
        var words = Array(Values + 16, 2, 4); Put(data, words, 0x80000001); Put(data, words + 4, 0x12345678);
        var quads = Array(Values + 32, 2, 16);
        for (var index = 0; index < 8; index++) Float(data, quads + index * 4, index + .25f);
        Pointers(Values + 48, Opaque);
        Pointer(Machine + 96, Opaque); Put(data, Machine + 104, 70001); Put(data, Machine + 124, unchecked((uint)-9));
        data[Machine + 134] = 0xfd; Pointers(Machine + 144, State); Pointer(Machine + 160, Opaque);
        Pointers(State + 48, Opaque); Pointer(State + 64, Opaque); Pointer(State + 72, Opaque);
        Pointer(State + 80, Opaque); Pointer(State + 88, Selector); Text(State + 96, "state-name");
        Put(data, State + 104, 70001); Float(data, State + 108, .375f); data[State + 112] = 1;
        Pointers(Selector + 72, Offset); data[Selector + 88] = 0xfe;
        Pointer(Offset + 80, BoneSwitch); Pointer(Offset + 96, Clip);
        Float(data, Offset + 104, .125f); Float(data, Offset + 108, -.5f); Float(data, Offset + 112, 1.25f);
        Pointer(BoneSwitch + 80, Blender); Pointers(BoneSwitch + 88, BoneChild);
        Pointer(BoneChild + 48, Clip); Pointer(BoneChild + 56, Weights);
        data[Modifiers + 72] = 1; Pointers(Modifiers + 80, ExpressionModifier);
        Float(data, Blender + 72, .0625f); Short(data, Blender + 88, -7); Short(data, Blender + 90, 0x1234);
        data[Blender + 92] = 1; Pointers(Blender + 96, BlendChild);
        Pointer(BlendChild + 48, Clip); Pointer(BlendChild + 56, Weights);
        Float(data, BlendChild + 64, .25f); Float(data, BlendChild + 68, .75f);
        var weights = Array(Weights + 48, 3, 4);
        Float(data, weights, 0f); Float(data, weights + 4, .25f); Float(data, weights + 8, 1f);
        Text(Clip + 72, "authored.hkx"); Pointer(Clip + 80, Triggers);
        for (var index = 0; index < 6; index++) Float(data, Clip + 88 + index * 4, index + .125f);
        Short(data, Clip + 112, -17); data[Clip + 114] = 2; data[Clip + 115] = 0x81;
        var triggers = Array(Triggers + 16, 2, 32);
        Float(data, triggers, -.5f); Put(data, triggers + 8, 70003); data[triggers + 24] = 1;
        Float(data, triggers + 32, 1.25f); Put(data, triggers + 40, uint.MaxValue);
        Pointer(triggers + 48, Opaque); data[triggers + 57] = 1; data[triggers + 58] = 1;
        Strings(GraphStrings + 16, "event-0", "event-1"); Strings(GraphStrings + 32, "attribute-0", null);
        Strings(GraphStrings + 48, "variable-0", "variable-1"); Strings(GraphStrings + 64, "property-0", "property-1");
        Pointer(ModifierGenerator + 72, Modifiers); Pointer(ModifierGenerator + 80, Blender);
        Text(Reference + 72, "nested-graph.hkx"); data[ExpressionModifier + 72] = 1;
        Pointer(ExpressionModifier + 80, Expressions);
        var expressions = Array(Expressions + 16, 2, 24);
        Text(expressions, "a = 1"); Put(data, expressions + 8, unchecked((uint)-3)); Put(data, expressions + 12, 70005);
        data[expressions + 16] = 0xfe;
        Text(expressions + 24, "b = 2"); Put(data, expressions + 32, 11); Put(data, expressions + 36, uint.MaxValue);
        data[expressions + 40] = 3;
        var bindings = Array(Bindings + 16, 2, 40); Put(data, Bindings + 32, uint.MaxValue);
        Text(bindings, "weight"); Put(data, bindings + 28, 70007); data[bindings + 32] = 0xff; data[bindings + 33] = 2;
        Text(bindings + 40, "enable"); Put(data, bindings + 68, 13); data[bindings + 72] = 7; data[bindings + 73] = 0xfe;

        var globalOffset = PayloadLength + local.Count * 8;
        var end = globalOffset + definitions.Length * 12;
        var bytes = new byte[dataStart + end];
        Put(bytes, 0, 0x57e0e057); Put(bytes, 4, 0x10c0c010); Put(bytes, 12, 8);
        bytes[16] = 8; bytes[17] = 1; bytes[19] = 1; Put(bytes, 20, 2); Put(bytes, 24, 1);
        Put(bytes, 36, (uint)classOffsets["hkRootLevelContainer"]);
        Encoding.UTF8.GetBytes("hk_2010.2.0-r1\0", bytes.AsSpan(40));
        Section(bytes, 0, "__classnames__", classStart, classLength, classLength, classLength);
        Section(bytes, 1, "__data__", dataStart, PayloadLength, globalOffset, end);
        classes.CopyTo(bytes, classStart); data.CopyTo(bytes, dataStart);
        cursor = dataStart + PayloadLength;
        var pointerFixups = new Dictionary<int, int>();
        foreach (var (source, target) in local)
        {
            pointerFixups.Add(source, cursor); Put(bytes, cursor, (uint)source); Put(bytes, cursor + 4, (uint)target); cursor += 8;
        }
        var virtualFixups = new Dictionary<int, int>();
        foreach (var definition in definitions)
        {
            virtualFixups.Add(definition.Address, cursor); Put(bytes, cursor, (uint)definition.Address);
            Put(bytes, cursor + 8, (uint)classOffsets[definition.Name]); cursor += 12;
        }
        return new(bytes, dataStart, classOffsets.ToDictionary(pair => pair.Key, pair => classStart + pair.Value - 5),
            pointerFixups, virtualFixups);
    }

    private static void Section(byte[] bytes, int index, string tag, int start, int payload, int globals, int end)
    {
        var header = 64 + index * 48;
        Encoding.UTF8.GetBytes(tag + "\0", bytes.AsSpan(header, 19));
        Put(bytes, header + 20, (uint)start); Put(bytes, header + 24, (uint)payload);
        Put(bytes, header + 28, (uint)globals); Put(bytes, header + 32, (uint)globals);
        Put(bytes, header + 36, (uint)end); Put(bytes, header + 40, (uint)end); Put(bytes, header + 44, (uint)end);
    }

    internal static void Put(byte[] bytes, int offset, uint value) =>
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(offset, 4), value);

    private static void Short(byte[] bytes, int offset, short value) =>
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(offset, 2), value);

    private static void Float(byte[] bytes, int offset, float value) => Put(bytes, offset, BitConverter.SingleToUInt32Bits(value));
}
