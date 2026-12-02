// SPDX-License-Identifier: MIT
using System.Buffers.Binary;
using System.Text;

namespace BethesdaMultitool.Tests.Core.Formats.Havok;

// Synthetic independent byte layout, including cross-section strings, both pointer-fixup
// forms and virtual class fixups. No retail data or reader writer-roundtrip is used.
/// <summary>Independent synthetic packfile bytes with local, global and virtual fixups.</summary>
internal sealed record Havok2010PackfileFixture(byte[] Bytes, int DataStart, int LocalStart, int GlobalStart,
    int VirtualStart, int BindingSignature)
{
    /// <summary>Builds one complete structural fixture and optional zero-length section-table entries.</summary>
    /// <param name="emptySections">Number of empty ranges sharing the class/data boundary.</param>
    /// <param name="aliasedAnnotationTracks">Optional track count sharing one annotation array; zero keeps the ordinary fixture.</param>
    /// <param name="annotationsPerTrack">Number of entries in that shared annotation array.</param>
    /// <returns>Owned bytes and offsets used to corrupt one independent invariant per test.</returns>
    public static Havok2010PackfileFixture Create(int emptySections = 0,
        int aliasedAnnotationTracks = 0, int annotationsPerTrack = 0, bool bigEndian = false)
    {
        void Put(byte[] bytes, int offset, uint value)
        {
            if (bigEndian)
            {
                BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(offset, 4), value);
            }
            else
            {
                BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(offset, 4), value);
            }
        }
        void PutShort(Span<byte> bytes, short value)
        {
            if (bigEndian)
            {
                BinaryPrimitives.WriteInt16BigEndian(bytes, value);
            }
            else
            {
                BinaryPrimitives.WriteInt16LittleEndian(bytes, value);
            }
        }
        var classStart = 64 + (3 + emptySections) * 48;
        const int classLength = 512;
        var dataStart = classStart + classLength;
        var data = new byte[1024 + aliasedAnnotationTracks * 16 + annotationsPerTrack * 8];
        var classes = new byte[classLength];
        var strings = new byte[32];
        Encoding.UTF8.GetBytes("rig\0track\0event\0", strings);
        var classOffsets = new Dictionary<string, int>();
        var classCursor = 0;
        foreach (var (name, signature) in new (string, uint)[]
        {
            ("hkRootLevelContainer", 0x2772c11e), ("hkaAnimationContainer", 0x8dc20333),
            ("hkaSplineCompressedAnimation", 0x792ee0bb), ("hkaAnimationBinding", 0x66eac971),
            ("hkaSkeleton", 0x366e8220)
        })
        {
            Put(classes, classCursor, signature);
            classes[classCursor + 4] = 9;
            classOffsets.Add(name, classCursor + 5);
            classCursor += 5 + Encoding.UTF8.GetBytes(name + "\0", classes.AsSpan(classCursor + 5));
        }

        var local = new List<(int Source, int Target)>();
        var global = new List<(int Source, int Section, int Target)> { (268, 1, 112) };
        void Array(int field, int target, int count)
        {
            Put(data, field + 4, (uint)count);
            Put(data, field + 8, (uint)count | 0x80000000);
            local.Add((field, target));
        }

        void Float(int offset, float value) => Put(data, offset, BitConverter.SingleToUInt32Bits(value));
        void Text(int field, int target) => global.Add((field, 2, target));
        Array(0, 512, 1);
        Text(512, 0);
        global.Add((516, 0, classOffsets["hkaAnimationContainer"]));
        local.Add((520, 32));
        Array(40, 528, 1);
        Array(52, 532, 1);
        Array(64, 536, 1);
        local.Add((528, 320));
        local.Add((532, 112));
        local.Add((536, 256));
        Put(data, 120, 5);
        Float(124, 1.5f);
        Put(data, 128, 2);
        Put(data, 132, 2);
        if (aliasedAnnotationTracks == 0)
        {
            Array(140, 544, 1);
        }
        else
        {
            Array(140, 1024, aliasedAnnotationTracks);
            var sharedAnnotations = 1024 + aliasedAnnotationTracks * 16;
            for (var index = 0; index < aliasedAnnotationTracks; index++)
            {
                // Distinct valid pointer fields refer to one in-range array of zero-time/null-text annotations.
                Array(1024 + index * 16 + 4, sharedAnnotations, annotationsPerTrack);
            }
        }
        Text(544, 4);
        Array(548, 560, 1);
        Float(560, 0.5f);
        Text(564, 10);
        Put(data, 152, 3);
        Put(data, 156, 2);
        Put(data, 160, 2);
        Put(data, 164, 8);
        Float(168, 0.75f);
        Float(172, 1.3333334f);
        Float(176, 0.5f);
        foreach (var (field, target, first, second) in new (int, int, uint, uint)[]
        {
            (180, 568, 0, 12), (192, 576, 8, 20), (204, 584, 1, 2), (216, 592, 3, 4)
        })
        {
            Array(field, target, 2);
            Put(data, target, first);
            Put(data, target + 4, second);
        }

        Array(228, 600, 24);
        for (var index = 0; index < 24; index++)
        {
            data[600 + index] = (byte)index;
        }

        Text(264, 0);
        Array(284, 624, 2);
        PutShort(data.AsSpan(624, 2), -1);
        PutShort(data.AsSpan(626, 2), 7);
        data[296] = 0xff;
        Text(328, 0);
        Array(332, 628, 2);
        PutShort(data.AsSpan(628, 2), -1);
        Array(344, 632, 2);
        Text(632, 0);
        data[636] = 1;
        Array(356, 648, 2);
        for (var index = 0; index < 24; index++)
        {
            Float(648 + index * 4, index + 1);
        }

        Array(368, 744, 2);
        Float(744, -2.5f);
        Float(748, 3.25f);
        Array(380, 752, 2);
        Text(752, 0);
        Array(392, 760, 1);
        Put(data, 764, 70000);
        var virtualObjects = new (int Address, string Class)[]
        {
            (0, "hkRootLevelContainer"), (32, "hkaAnimationContainer"),
            (112, "hkaSplineCompressedAnimation"), (256, "hkaAnimationBinding"), (320, "hkaSkeleton")
        };
        var localOffset = data.Length;
        var globalOffset = localOffset + local.Count * 8;
        var virtualOffset = globalOffset + global.Count * 12 + 4;
        var end = virtualOffset + virtualObjects.Length * 12 + 4;
        var stringsStart = dataStart + end;
        var bytes = new byte[stringsStart + strings.Length];
        Put(bytes, 0, 0x57e0e057);
        Put(bytes, 4, 0x10c0c010);
        Put(bytes, 12, 8);
        new byte[] { 4, bigEndian ? (byte)0 : (byte)1, 0, 1 }.CopyTo(bytes, 16);
        Put(bytes, 20, (uint)(3 + emptySections));
        Put(bytes, 24, 1);
        Put(bytes, 36, (uint)classOffsets["hkRootLevelContainer"]);
        Encoding.UTF8.GetBytes("hk_2010.2.0-r1\0", bytes.AsSpan(40));
        void Section(int index, string name, int start, int payload, int globals, int virtuals, int endOffset)
        {
            var header = 64 + index * 48;
            Encoding.UTF8.GetBytes(name + "\0", bytes.AsSpan(header, 19));
            foreach (var (offset, value) in new (int, int)[]
            {
                (20, start), (24, payload), (28, globals), (32, virtuals),
                (36, endOffset), (40, endOffset), (44, endOffset)
            })
            {
                Put(bytes, header + offset, (uint)value);
            }
        }

        Section(0, "__classnames__", classStart, classLength, classLength, classLength, classLength);
        Section(1, "__data__", dataStart, localOffset, globalOffset, virtualOffset, end);
        Section(2, "__strings__", stringsStart, strings.Length, strings.Length, strings.Length, strings.Length);
        for (var index = 0; index < emptySections; index++)
        {
            Section(index + 3, "__empty__", dataStart, 0, 0, 0, 0);
        }

        classes.CopyTo(bytes, classStart);
        data.CopyTo(bytes, dataStart);
        strings.CopyTo(bytes, stringsStart);
        var cursor = dataStart + localOffset;
        foreach (var fixup in local)
        {
            Put(bytes, cursor, (uint)fixup.Source);
            Put(bytes, cursor + 4, (uint)fixup.Target);
            cursor += 8;
        }

        foreach (var fixup in global)
        {
            Put(bytes, cursor, (uint)fixup.Source);
            Put(bytes, cursor + 4, (uint)fixup.Section);
            Put(bytes, cursor + 8, (uint)fixup.Target);
            cursor += 12;
        }

        bytes.AsSpan(cursor, 4).Fill(0xff);
        cursor += 4;
        foreach (var item in virtualObjects)
        {
            Put(bytes, cursor, (uint)item.Address);
            Put(bytes, cursor + 4, 0);
            Put(bytes, cursor + 8, (uint)classOffsets[item.Class]);
            cursor += 12;
        }

        bytes.AsSpan(cursor, 4).Fill(0xff);
        return new Havok2010PackfileFixture(bytes, dataStart, dataStart + localOffset, dataStart + globalOffset,
            dataStart + virtualOffset, classStart + classOffsets["hkaAnimationBinding"] - 5);
    }
}
