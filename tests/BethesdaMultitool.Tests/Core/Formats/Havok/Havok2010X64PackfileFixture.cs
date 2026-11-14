// SPDX-License-Identifier: MIT
using System.Buffers.Binary;
using System.Text;

namespace BethesdaMultitool.Tests.Core.Formats.Havok;

/// <summary>Independent x64 animation-storage bytes, including cross-section strings and both relocation forms.</summary>
/// <remarks>Offsets and strides come from serde-hkx revision 3f53c0596dd916c964d7efe71fb514cc74430a51,
/// crates/havok_classes/src/generated/{hkRootLevelContainer,hkaAnimationContainer,hkaAnimation,
/// hkaSplineCompressedAnimation,hkaAnimationBinding,hkaSkeleton,hkaBone,hkaAnnotationTrack}_.rs
/// and their nested record declarations. The same revision's serde_hkx/src/bytes/de/parser/type_kind.rs
/// array_meta independently specifies the 8-byte pointer followed by Int32 count and capacity.
/// These are literal fixture layouts, never offsets obtained from the production reader.</remarks>
/// <param name="Bytes">Owned encoded packfile.</param>
/// <param name="DataStart">Absolute start of section one.</param>
/// <param name="DataLength">Payload extent before relocation records.</param>
/// <param name="LocalStart">Absolute start of 8-byte local relocation records.</param>
/// <param name="GlobalStart">Absolute start of 12-byte global relocation records.</param>
/// <param name="VirtualStart">Absolute start of 12-byte virtual class records.</param>
/// <param name="BindingSignature">Absolute class-signature field for corruption tests.</param>
internal sealed record Havok2010X64PackfileFixture(byte[] Bytes, int DataStart, int DataLength,
    int LocalStart, int GlobalStart, int VirtualStart, int BindingSignature)
{
    /// <summary>Independent object placement; these are not serialized member offsets.</summary>
    internal const int Container = 32, Spline = 160, Binding = 352, Skeleton = 448, Opaque = 576;
    /// <summary>Independent storage placement for arrays with x64 element strides.</summary>
    internal const int Variants = 640, ContainerPointers = 704, Tracks = 800, Annotations = 864;
    /// <summary>Independent compressed data and skeleton storage placement.</summary>
    internal const int CompressedData = 992, Bones = 1056, FloatSlots = 1296, LocalFrames = 1344;

    /// <summary>Builds an x64 fixture with distinct fields and optional bounded or excessive annotation aliases.</summary>
    /// <param name="aliasedTracks">Zero selects the ordinary two distinct annotation tracks.</param>
    /// <param name="annotationsPerTrack">Entries shared by each optional alias track.</param>
    /// <param name="opaqueClass">Class identity of the otherwise uninterpreted sixth object.</param>
    /// <param name="opaqueSignature">Its signature; behavior-refusal tests use the correct existing x86 signature.</param>
    /// <returns>Complete bytes with unchanged 32-bit section offsets and fixup records.</returns>
    internal static Havok2010X64PackfileFixture Create(int aliasedTracks = 0, int annotationsPerTrack = 0,
        string opaqueClass = "hkSyntheticOpaque", uint opaqueSignature = 0x12345678)
    {
        const int classStart = 64 + 3 * 48;
        const int classLength = 512;
        const int dataStart = classStart + classLength;
        var data = new byte[2048 + aliasedTracks * 24 + annotationsPerTrack * 16];
        var classes = new byte[classLength];
        var strings = new byte[256];
        var classOffsets = new Dictionary<string, int>();
        var classCursor = 0;
        (string Name, uint Signature)[] definitions =
        [
            ("hkRootLevelContainer", 0x2772c11e), ("hkaAnimationContainer", 0x8dc20333),
            ("hkaSplineCompressedAnimation", 0x792ee0bb), ("hkaAnimationBinding", 0x66eac971),
            ("hkaSkeleton", 0x366e8220), (opaqueClass, opaqueSignature)
        ];
        foreach (var (name, signature) in definitions)
        {
            Put(classes, classCursor, signature);
            classes[classCursor + 4] = 9;
            classOffsets.Add(name, classCursor + 5);
            classCursor += 5 + Encoding.UTF8.GetBytes(name + "\0", classes.AsSpan(classCursor + 5));
        }

        string[] textValues = ["", "animation-set", "rig-x64", "track-a", "track-b", "event-a", "event-b",
            "event-c", "root-bone", "child-bone", "tip-bone", "slot-a", "slot-c"];
        var texts = new Dictionary<string, int>();
        var textCursor = 0;
        foreach (var text in textValues)
        {
            texts.Add(text, textCursor);
            textCursor += Encoding.UTF8.GetBytes(text + "\0", strings.AsSpan(textCursor));
        }

        var local = new List<(int Source, int Target)>();
        // Keep this first global record separately identifiable in malformed-reference tests.
        var global = new List<(int Source, int Section, int Target)> { (Binding + 24, 1, Spline) };
        Array(data, local, 0, Variants, 2);
        global.Add((Variants, 2, texts["animation-set"]));
        global.Add((Variants + 8, 0, classOffsets["hkaAnimationContainer"]));
        local.Add((Variants + 16, Container));
        global.Add((Variants + 24 + 8, 2, texts[""]));
        // The second variant preserves null name/object independently of its non-null empty class name.
        for (var index = 0; index < 5; index++)
        {
            Array(data, local, Container + 16 + index * 16, ContainerPointers + index * 16, 2);
        }
        local.Add((ContainerPointers, Skeleton));
        local.Add((ContainerPointers + 16, Spline));
        local.Add((ContainerPointers + 32, Binding));
        local.Add((ContainerPointers + 48, Opaque));
        local.Add((ContainerPointers + 64 + 8, Opaque));

        Put(data, Spline + 16, 5);
        Float(data, Spline + 20, 1.75f);
        Put(data, Spline + 24, 2);
        Put(data, Spline + 28, 3);
        local.Add((Spline + 32, Opaque));
        if (aliasedTracks == 0)
        {
            Array(data, local, Spline + 40, Tracks, 2);
            global.Add((Tracks, 2, texts["track-a"]));
            global.Add((Tracks + 24, 2, texts["track-b"]));
            Array(data, local, Tracks + 8, Annotations, 2);
            Array(data, local, Tracks + 24 + 8, Annotations + 32, 1);
            for (var index = 0; index < 3; index++)
            {
                Float(data, Annotations + index * 16, 0.25f + index * 0.5f);
                global.Add((Annotations + index * 16 + 8, 2, texts[textValues[5 + index]]));
            }
        }
        else
        {
            Array(data, local, Spline + 40, 2048, aliasedTracks);
            var sharedAnnotations = 2048 + aliasedTracks * 24;
            for (var index = 0; index < aliasedTracks; index++)
            {
                Array(data, local, 2048 + index * 24 + 8, sharedAnnotations, annotationsPerTrack);
            }
        }

        Put(data, Spline + 56, 11);
        Put(data, Spline + 60, 2);
        Put(data, Spline + 64, 7);
        Put(data, Spline + 68, 13);
        Float(data, Spline + 72, 0.75f);
        Float(data, Spline + 76, 1.3333334f);
        Float(data, Spline + 80, 0.125f);
        for (var index = 0; index < 4; index++)
        {
            Array(data, local, Spline + 88 + index * 16, 944 + index * 8, 2);
            Put(data, 944 + index * 8, (uint)(17 + index * 19));
            Put(data, 948 + index * 8, (uint)(29 + index * 23));
        }
        Array(data, local, Spline + 152, CompressedData, 24);
        for (var index = 0; index < 24; index++)
        {
            data[CompressedData + index] = (byte)(128 + index);
        }
        Put(data, Spline + 168, 0x1020304);

        global.Add((Binding + 16, 2, texts["rig-x64"]));
        Array(data, local, Binding + 32, 1024, 2);
        Short(data, 1024, -1);
        Short(data, 1026, 37);
        Array(data, local, Binding + 48, 1032, 3);
        Short(data, 1032, -7);
        Short(data, 1034, 1);
        Short(data, 1036, 99);
        data[Binding + 64] = 0xfe;

        global.Add((Skeleton + 16, 2, texts["rig-x64"]));
        Array(data, local, Skeleton + 24, 1040, 3);
        Short(data, 1040, -1);
        Short(data, 1042, 0);
        Short(data, 1044, 1);
        Array(data, local, Skeleton + 40, Bones, 3);
        for (var index = 0; index < 3; index++)
        {
            global.Add((Bones + index * 16, 2, texts[textValues[8 + index]]));
            data[Bones + index * 16 + 8] = (byte)(index == 1 ? 0 : 1);
        }
        Array(data, local, Skeleton + 56, 1120, 3);
        for (var index = 0; index < 36; index++)
        {
            Float(data, 1120 + index * 4, 101 + index);
        }
        Array(data, local, Skeleton + 72, 1280, 3);
        Float(data, 1280, -2.5f);
        Float(data, 1284, 3.25f);
        Float(data, 1288, 8.5f);
        Array(data, local, Skeleton + 88, FloatSlots, 3);
        global.Add((FloatSlots, 2, texts["slot-a"]));
        global.Add((FloatSlots + 16, 2, texts["slot-c"]));
        Array(data, local, Skeleton + 104, LocalFrames, 2);
        local.Add((LocalFrames, Opaque));
        Put(data, LocalFrames + 8, 70000);
        Put(data, LocalFrames + 16 + 8, unchecked((uint)-3));

        int[] addresses = [0, Container, Spline, Binding, Skeleton, Opaque];
        var localOffset = data.Length;
        var globalOffset = localOffset + local.Count * 8;
        var virtualOffset = globalOffset + global.Count * 12 + 4;
        var end = virtualOffset + addresses.Length * 12 + 4;
        var stringsStart = dataStart + end;
        var bytes = new byte[stringsStart + strings.Length];
        Put(bytes, 0, 0x57e0e057);
        Put(bytes, 4, 0x10c0c010);
        Put(bytes, 12, 8);
        bytes[16] = 8;
        bytes[17] = 1;
        bytes[19] = 1;
        Put(bytes, 20, 3);
        Put(bytes, 24, 1);
        Put(bytes, 36, (uint)classOffsets["hkRootLevelContainer"]);
        Encoding.UTF8.GetBytes("hk_2010.2.0-r1\0", bytes.AsSpan(40));
        Section(bytes, 0, "__classnames__", classStart, classLength, classLength, classLength, classLength);
        Section(bytes, 1, "__data__", dataStart, localOffset, globalOffset, virtualOffset, end);
        Section(bytes, 2, "__strings__", stringsStart, strings.Length, strings.Length, strings.Length, strings.Length);
        classes.CopyTo(bytes, classStart);
        data.CopyTo(bytes, dataStart);
        strings.CopyTo(bytes, stringsStart);
        var cursor = dataStart + localOffset;
        foreach (var (source, target) in local)
        {
            Put(bytes, cursor, (uint)source);
            Put(bytes, cursor + 4, (uint)target);
            cursor += 8;
        }
        foreach (var (source, section, target) in global)
        {
            Put(bytes, cursor, (uint)source);
            Put(bytes, cursor + 4, (uint)section);
            Put(bytes, cursor + 8, (uint)target);
            cursor += 12;
        }
        bytes.AsSpan(cursor, 4).Fill(0xff);
        cursor += 4;
        for (var index = 0; index < addresses.Length; index++)
        {
            Put(bytes, cursor, (uint)addresses[index]);
            Put(bytes, cursor + 4, 0);
            Put(bytes, cursor + 8, (uint)classOffsets[definitions[index].Name]);
            cursor += 12;
        }
        bytes.AsSpan(cursor, 4).Fill(0xff);
        return new(bytes, dataStart, data.Length, dataStart + localOffset, dataStart + globalOffset,
            dataStart + virtualOffset, classStart + classOffsets["hkaAnimationBinding"] - 5);
    }

    /// <summary>Locates a fixture relocation so tests can corrupt its independent source or target extent.</summary>
    /// <param name="source">Section-relative pointer field to locate.</param>
    /// <returns>The absolute offset of its 8-byte local fixup record.</returns>
    internal int LocalFixupFor(int source)
    {
        for (var cursor = LocalStart; cursor < GlobalStart; cursor += 8)
        {
            if (BinaryPrimitives.ReadUInt32LittleEndian(Bytes.AsSpan(cursor, 4)) == source)
            {
                return cursor;
            }
        }
        throw new InvalidOperationException("The synthetic pointer has no local relocation.");
    }

    /// <summary>Writes independently documented x64 hkArray framing and one local pointer relocation.</summary>
    /// <param name="data">Section payload to populate.</param>
    /// <param name="local">Relocations collecting exact array pointers.</param>
    /// <param name="field">Section-relative array header.</param>
    /// <param name="target">Section-relative element storage.</param>
    /// <param name="count">Declared count and capacity, with the existing ownership flag retained.</param>
    private static void Array(byte[] data, List<(int Source, int Target)> local, int field, int target, int count)
    {
        Put(data, field + 8, (uint)count);
        Put(data, field + 12, (uint)count | 0x80000000);
        local.Add((field, target));
    }

    /// <summary>Writes the unchanged 48-byte section header with 32-bit offset fields.</summary>
    /// <param name="bytes">Complete packfile being assembled.</param>
    /// <param name="index">Section-table ordinal.</param>
    /// <param name="name">Short section tag.</param>
    /// <param name="start">Absolute data start.</param>
    /// <param name="payload">Payload length and local-fixup start.</param>
    /// <param name="globals">Relative global-fixup start.</param>
    /// <param name="virtuals">Relative class-fixup start.</param>
    /// <param name="end">Common export/import/end boundary; no external symbols are emitted.</param>
    private static void Section(byte[] bytes, int index, string name, int start, int payload,
        int globals, int virtuals, int end)
    {
        var header = 64 + index * 48;
        Encoding.UTF8.GetBytes(name + "\0", bytes.AsSpan(header, 19));
        Put(bytes, header + 20, (uint)start);
        Put(bytes, header + 24, (uint)payload);
        Put(bytes, header + 28, (uint)globals);
        Put(bytes, header + 32, (uint)virtuals);
        Put(bytes, header + 36, (uint)end);
        Put(bytes, header + 40, (uint)end);
        Put(bytes, header + 44, (uint)end);
    }

    /// <summary>Writes one literal unsigned field without consulting reader layout helpers.</summary>
    /// <param name="bytes">Fixture storage to populate.</param>
    /// <param name="offset">Field offset within that storage.</param>
    /// <param name="value">Raw unsigned bits.</param>
    private static void Put(byte[] bytes, int offset, uint value) =>
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(offset, 4), value);

    /// <summary>Writes one signed array element at its independent encoded width.</summary>
    /// <param name="bytes">Fixture storage to populate.</param>
    /// <param name="offset">Field offset within that storage.</param>
    /// <param name="value">Signed 16-bit element.</param>
    private static void Short(byte[] bytes, int offset, short value) =>
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(offset, 2), value);

    /// <summary>Preserves each floating-point fixture lane's exact bits.</summary>
    /// <param name="bytes">Fixture storage to populate.</param>
    /// <param name="offset">Lane offset within that storage.</param>
    /// <param name="value">Distinct finite lane value.</param>
    private static void Float(byte[] bytes, int offset, float value) => Put(bytes, offset, BitConverter.SingleToUInt32Bits(value));
}
