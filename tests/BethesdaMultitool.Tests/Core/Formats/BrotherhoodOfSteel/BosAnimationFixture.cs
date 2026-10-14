using System.Buffers.Binary;
using System.Text;

namespace BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     Builds synthetic .anm (type 4) sections from the layout TestOutput/bos-anm-re-20261013 and its verification state:
///     a 0x60-byte header, the depth table at 0x60, the offsets at align16(0x60 + n), the initial pose at align16(offsets +
///     8n), the key stream right after the pose ending FF 7F, zero padding to 4, and optionally the 40-byte block, the
///     sound-name table at the padded stream + 0x28, its strings and the sound-key table ending 0x7FFFFFFF. Every byte is
///     written here from the reports, never read back from the code under test; S9c scratch/scripts/synthetic_expect.py
///     builds the same bytes and parses them with the verifier's own parser.
/// </summary>
internal static class BosAnimationFixture
{
    /// <summary>One key: the u8 delta, the bone, rotation (4 values) or position (3), s8 or s16 values.</summary>
    /// <param name="Delta">Frames after the previous key.</param>
    /// <param name="Bone">The bone (flags bits 0..5).</param>
    /// <param name="Rotation">Flags bit 7.</param>
    /// <param name="Compact">Flags bit 6 (s8 values).</param>
    /// <param name="Values">3 or 4 values.</param>
    internal sealed record Key(int Delta, int Bone, bool Rotation, bool Compact, int[] Values);

    /// <summary>A whole animation's specification.</summary>
    /// <param name="Duration">The duration in frames.</param>
    /// <param name="Depths">Each bone's depth.</param>
    /// <param name="Offsets">Each bone's four offset words.</param>
    /// <param name="Poses">Each bone's seven initial-pose words (x, y, z, w, qx, qy, qz).</param>
    /// <param name="Keys">The keys, in stream order.</param>
    /// <param name="SoundNames">The sound names, or null for no sound tables.</param>
    /// <param name="SoundKeyFrames">The sound keys' frames.</param>
    internal sealed record Spec(
        int Duration,
        int[] Depths,
        short[][] Offsets,
        short[][] Poses,
        Key[] Keys,
        string[]? SoundNames = null,
        int[]? SoundKeyFrames = null);

    /// <summary>
    ///     "Walk": n 3, duration 30, depths (0, 1, 1), offsets bone 1 (0, -128, 0) and bone 2 (64, 0, -64); initial poses
    ///     bone 0 at (64, 0, 128) identity, bone 1 at (0, 128, 0) turned (2896, 0, 0, 2896) (w first: 90 degrees about z),
    ///     bone 2 at (-64, 0, 0) identity; keys at frame 0 bone 0 position s16 (512, 0, -256) and bone 1 rotation s8
    ///     (0, 0, 0, 64), at frame 7 bone 0 position s8 (-16, 32, 0) and bone 2 rotation s16 (0, 1024, 0, 0); one sound name
    ///     "step" and one sound key at frame 5; sound class 7, mode 2. 316 bytes: stream at 0xBA, terminator at 0xD7, names at
    ///     0x104, keys at 0x11C.
    /// </summary>
    public static Spec Walk { get; } = new(30, [0, 1, 1],
        [[0, 0, 0, 0], [0, -128, 0, 0], [64, 0, -64, 0]],
        [[64, 0, 128, 4096, 0, 0, 0], [0, 128, 0, 2896, 0, 0, 2896], [-64, 0, 0, 4096, 0, 0, 0]],
        [
            new Key(0, 0, false, false, [512, 0, -256]), new Key(0, 1, true, true, [0, 0, 0, 64]),
            new Key(7, 0, false, true, [-16, 32, 0]), new Key(0, 2, true, false, [0, 1024, 0, 0])
        ],
        ["step"], [5]);

    /// <summary>
    ///     "DepthStack": n 4, depths (0, 1, 2, 1), no key: bone 0 at (0, 0, 640) turned 90 degrees about z, bones 1, 2 and 3 at
    ///     (64, 0, 0), (128, 0, 0) and (0, 192, 0) unturned. Under the depth stack bone 3's parent is bone 0; read as
    ///     "previous bone as parent" it is bone 2, read as a parent index (+0x10 = 1) bone 1, so the three readings put
    ///     bone 3 at (-3, 0, 10), (-3, 3, 10) and (-3, 1, 10).
    /// </summary>
    public static Spec DepthStack { get; } = new(1, [0, 1, 2, 1],
        [[0, 0, 0, 0], [0, 0, 0, 0], [0, 0, 0, 0], [0, 0, 0, 0]],
        [[0, 0, 640, 2896, 0, 0, 2896], [64, 0, 0, 4096, 0, 0, 0], [128, 0, 0, 4096, 0, 0, 0], [0, 192, 0, 4096, 0, 0, 0]],
        []);

    /// <summary>"Idle": n 3, duration 59, depths (0, 1, 1), no key: bone 0 raised to (0, 0, 256), every bone unturned.</summary>
    public static Spec Idle { get; } = new(59, [0, 1, 1],
        [[0, 0, 0, 0], [0, 0, 0, 0], [0, 0, 0, 0]],
        [[0, 0, 256, 4096, 0, 0, 0], [0, 0, 0, 4096, 0, 0, 0], [0, 0, 0, 4096, 0, 0, 0]],
        []);

    /// <summary>"Small": n 1, duration 1, one unturned bone at the origin, no key.</summary>
    public static Spec Small { get; } = new(1, [0], [[0, 0, 0, 0]], [[0, 0, 0, 4096, 0, 0, 0]], []);

    /// <summary>The depth table's offset.</summary>
    public static int DepthsAt => 0x60;

    /// <summary>The offset table's offset for <paramref name="n" /> bones.</summary>
    public static int OffsetsAt(int n)
    {
        return Align(0x60 + n, 16);
    }

    /// <summary>The initial pose's offset for <paramref name="n" /> bones.</summary>
    public static int PoseAt(int n)
    {
        return Align(OffsetsAt(n) + 8 * n, 16);
    }

    /// <summary>Builds the section of <paramref name="spec" /> (see the type summary).</summary>
    public static byte[] Build(Spec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        var n = spec.Depths.Length;
        var stream = new List<byte>();
        foreach (var key in spec.Keys)
        {
            stream.Add((byte)key.Delta);
            stream.Add((byte)(key.Bone | (key.Rotation ? 0x80 : 0) | (key.Compact ? 0x40 : 0)));
            foreach (var value in key.Values)
            {
                if (key.Compact)
                {
                    stream.Add(unchecked((byte)(sbyte)value));
                }
                else
                {
                    stream.Add((byte)(value & 0xFF));
                    stream.Add((byte)((value >> 8) & 0xFF));
                }
            }
        }

        stream.Add(0xFF);
        stream.Add(0x7F);
        var streamAt = PoseAt(n) + 14 * n;
        var padded = Align(streamAt + stream.Count, 4);
        var tail = new List<byte>();
        var namesAt = 0;
        var keysAt = 0;
        if (spec.SoundNames is { } names)
        {
            namesAt = padded + 0x28;
            var block = new byte[0x28];
            BinaryPrimitives.WriteUInt32LittleEndian(block, 0x28);
            BinaryPrimitives.WriteUInt32LittleEndian(block.AsSpan(4), 48);
            BinaryPrimitives.WriteUInt32LittleEndian(block.AsSpan(8), 7 | (2 << 8));
            tail.AddRange(block);
            var stringsAt = namesAt + 8 * (names.Length + 1);
            var strings = new List<byte>();
            var table = new byte[8 * (names.Length + 1)];
            for (var i = 0; i < names.Length; i++)
            {
                BinaryPrimitives.WriteInt32LittleEndian(table.AsSpan(8 * i), stringsAt + strings.Count);
                strings.AddRange(Encoding.Latin1.GetBytes(names[i]));
                strings.Add(0);
            }

            while (strings.Count % 4 != 0)
            {
                strings.Add(0);
            }

            tail.AddRange(table);
            tail.AddRange(strings);
            keysAt = stringsAt + strings.Count;
            foreach (var frame in spec.SoundKeyFrames ?? [])
            {
                var entry = new byte[0x1C];
                BinaryPrimitives.WriteInt32LittleEndian(entry, frame);
                tail.AddRange(entry);
            }

            var end = new byte[4];
            BinaryPrimitives.WriteInt32LittleEndian(end, 0x7FFFFFFF);
            tail.AddRange(end);
        }

        var section = new byte[padded + tail.Count];
        BinaryPrimitives.WriteInt32LittleEndian(section, n);
        BinaryPrimitives.WriteInt32LittleEndian(section.AsSpan(4), spec.Duration);
        BinaryPrimitives.WriteInt32LittleEndian(section.AsSpan(8), PoseAt(n));
        BinaryPrimitives.WriteInt32LittleEndian(section.AsSpan(0x0C), OffsetsAt(n));
        BinaryPrimitives.WriteInt32LittleEndian(section.AsSpan(0x10), DepthsAt);
        BinaryPrimitives.WriteInt32LittleEndian(section.AsSpan(0x34), namesAt);
        BinaryPrimitives.WriteInt32LittleEndian(section.AsSpan(0x38), keysAt);
        if (spec.SoundNames is not null)
        {
            section[0x3C] = 7;
            section[0x3D] = 2;
        }

        for (var b = 0; b < n; b++)
        {
            section[DepthsAt + b] = unchecked((byte)(sbyte)spec.Depths[b]);
            for (var w = 0; w < 4; w++)
            {
                BinaryPrimitives.WriteInt16LittleEndian(section.AsSpan(OffsetsAt(n) + 8 * b + 2 * w), spec.Offsets[b][w]);
            }

            for (var w = 0; w < 7; w++)
            {
                BinaryPrimitives.WriteInt16LittleEndian(section.AsSpan(PoseAt(n) + 14 * b + 2 * w), spec.Poses[b][w]);
            }
        }

        stream.CopyTo(section, streamAt);
        tail.CopyTo(section, padded);
        return section;
    }

    private static int Align(int value, int alignment)
    {
        return (value + alignment - 1) / alignment * alignment;
    }
}
