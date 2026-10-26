// SPDX-License-Identifier: 0BSD
using System.Buffers.Binary;
using System.Text;

namespace BethesdaMultitool.Tests.Core.Formats.Havok;

/// <summary>Independent synthetic project/character packfiles; no production serialization or retail bytes.</summary>
internal sealed record Havok2010ProjectFixture(byte[] Bytes, int DataStart, int StringSignature,
    int OwnerStringFixup, int StringVirtualFixup)
{
    internal const int StringObject = 208;
    internal const int PayloadLength = 4096;

    internal static Havok2010ProjectFixture Project(params string?[] characters) =>
        Create(true, characters.Length == 0 ? [@"Characters\authored.hkx"] : characters, [], [], null, null);

    internal static Havok2010ProjectFixture Character(string?[]? names = null, string?[]? filenames = null,
        string? rig = @"Character Assets\skeleton.hkx", string? behavior = @"Behaviors\master.hkx") =>
        Create(false, [], names ?? [@"Animations\male\Idle.hkx", @"Animations\Other.hkx"], filenames ?? [], rig, behavior);

    internal static Havok2010ProjectFixture EmptyProject() => Create(true, [], [], [], null, null);

    internal static Havok2010ProjectFixture DuplicateRootProject() =>
        Create(true, [@"Characters\authored.hkx"], [], [], null, null, duplicateRoot: true);

    internal static Havok2010ProjectFixture ProjectWithPathOverride() =>
        Create(true, [@"Characters\authored.hkx"], [], [], null, null, animationPath: "AlternateAnimations");

    /// <summary>Writes independently laid-out 32-bit little-endian records and relocation tables.</summary>
    private static Havok2010ProjectFixture Create(bool project, string?[] characters, string?[] names,
        string?[] filenames, string? rig, string? behavior, bool duplicateRoot = false, string? animationPath = null)
    {
        const int classStart = 160;
        const int classLength = 512;
        const int dataStart = classStart + classLength;
        var data = new byte[PayloadLength];
        var classes = new byte[classLength];
        var ownerName = project ? "hkbProjectData" : "hkbCharacterData";
        var stringsName = project ? "hkbProjectStringData" : "hkbCharacterStringData";
        var classOffsets = new Dictionary<string, int>();
        var classCursor = 0;
        foreach (var (name, signature) in new (string, uint)[]
        {
            ("hkRootLevelContainer", 0x2772c11e),
            (ownerName, project ? 0x13a39ba7u : 0x300d6808u),
            (stringsName, project ? 0x076ad60au : 0x655b42bcu)
        })
        {
            Put(classes, classCursor, signature);
            classes[classCursor + 4] = 9;
            classOffsets.Add(name, classCursor + 5);
            classCursor += 5 + Encoding.UTF8.GetBytes(name + "\0", classes.AsSpan(classCursor + 5));
        }
        var local = new List<(int Source, int Target)>();
        var cursor = 512;
        void Text(int field, string? value)
        {
            if (value is null) return;
            local.Add((field, cursor));
            cursor += Encoding.UTF8.GetBytes(value + "\0", data.AsSpan(cursor));
        }
        void Strings(int field, string?[] values)
        {
            Put(data, field + 4, (uint)values.Length);
            Put(data, field + 8, (uint)values.Length | 0x80000000);
            if (values.Length == 0) return;
            var array = cursor;
            cursor += values.Length * 4;
            local.Add((field, array));
            for (var index = 0; index < values.Length; index++) Text(array + index * 4, values[index]);
        }
        Put(data, 4, duplicateRoot ? 2u : 1u);
        Put(data, 8, duplicateRoot ? 0x80000002u : 0x80000001u);
        local.Add((0, 16));
        Text(16, ownerName);
        Text(20, ownerName);
        local.Add((24, 64));
        if (duplicateRoot)
        {
            Text(28, ownerName);
            Text(32, ownerName);
            local.Add((36, 64));
        }
        var ownerFixupIndex = local.Count;
        local.Add((64 + (project ? 0x20 : 0x74), StringObject));
        if (project)
        {
            Strings(StringObject + 0x20, characters);
            Text(StringObject + 0x38, animationPath);
        }
        else
        {
            Strings(StringObject + 0x20, names);
            Strings(StringObject + 0x2c, filenames);
            Text(StringObject + 0x74, "AuthoredCharacter");
            Text(StringObject + 0x78, rig);
            Text(StringObject + 0x80, behavior);
        }
        var virtualStart = PayloadLength + local.Count * 8;
        var end = virtualStart + 36;
        var bytes = new byte[dataStart + end];
        Put(bytes, 0, 0x57e0e057);
        Put(bytes, 4, 0x10c0c010);
        Put(bytes, 12, 8);
        new byte[] { 4, 1, 0, 1 }.CopyTo(bytes, 16);
        Put(bytes, 20, 2);
        Put(bytes, 24, 1);
        Put(bytes, 36, (uint)classOffsets["hkRootLevelContainer"]);
        Encoding.UTF8.GetBytes("hk_2010.2.0-r1\0", bytes.AsSpan(40));
        void Section(int index, string name, int start, int payload, int virtuals, int endOffset)
        {
            var header = 64 + index * 48;
            Encoding.UTF8.GetBytes(name + "\0", bytes.AsSpan(header, 19));
            foreach (var (offset, value) in new (int, int)[]
            {
                (20, start), (24, payload), (28, virtuals), (32, virtuals),
                (36, endOffset), (40, endOffset), (44, endOffset)
            }) Put(bytes, header + offset, (uint)value);
        }
        Section(0, "__classnames__", classStart, classLength, classLength, classLength);
        Section(1, "__data__", dataStart, PayloadLength, virtualStart, end);
        classes.CopyTo(bytes, classStart);
        data.CopyTo(bytes, dataStart);
        cursor = dataStart + PayloadLength;
        foreach (var (source, target) in local)
        {
            Put(bytes, cursor, (uint)source);
            Put(bytes, cursor + 4, (uint)target);
            cursor += 8;
        }
        foreach (var (address, type) in new[] { (0, "hkRootLevelContainer"), (64, ownerName), (StringObject, stringsName) })
        {
            Put(bytes, cursor, (uint)address);
            Put(bytes, cursor + 8, (uint)classOffsets[type]);
            cursor += 12;
        }
        return new(bytes, dataStart, classStart + classOffsets[stringsName] - 5,
            dataStart + PayloadLength + ownerFixupIndex * 8, dataStart + virtualStart + 24);
    }

    internal static void Put(byte[] bytes, int offset, uint value) =>
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(offset, 4), value);
}
