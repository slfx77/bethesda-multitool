using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

/// <summary>How much of a section an <see cref="BosAnimation" /> may leave after its own end.</summary>
internal enum BosAnimationTail
{
    /// <summary>The animation must end exactly at the section's end (8,310 of the 8,331 PS2 candidates).</summary>
    None,

    /// <summary>
    ///     A streaming <c>_T</c> section (21 on each disc): the animation parses strictly to its own end and the rest of the
    ///     section is kept as an undecoded tail. Nothing is required of the tail: on the PS2 a zero run reaches the next
    ///     2,048-byte boundary on 20 of 21 (LAB_3A_T's runs 16 bytes further), on the Xbox it does not (BRDG_1's 7,374 zero
    ///     bytes land at 1,098 mod 2,048), and non-anm data follows on both.
    /// </summary>
    Streaming
}

/// <summary>One bone's initial pose: position in 1/64 unit, rotation w, x, y, z in 1/4096, as stored.</summary>
/// <param name="X">The stored position x.</param>
/// <param name="Y">The stored position y.</param>
/// <param name="Z">The stored position z.</param>
/// <param name="W">The stored rotation w (the scalar: stored first).</param>
/// <param name="QX">The stored rotation x.</param>
/// <param name="QY">The stored rotation y.</param>
/// <param name="QZ">The stored rotation z.</param>
internal readonly record struct BosAnimationBonePose(short X, short Y, short Z, short W, short QX, short QY, short QZ);

/// <summary>One bone's offset words (1/64 unit), folded into its matrix as M = N T(o); the fourth word is unused.</summary>
/// <param name="X">The stored x.</param>
/// <param name="Y">The stored y.</param>
/// <param name="Z">The stored z.</param>
/// <param name="Unused">The fourth word (0 on all 80,456 retail PS2 bones).</param>
internal readonly record struct BosAnimationOffset(short X, short Y, short Z, short Unused);

/// <summary>One key of the stream: the channel's new velocity from <see cref="Frame" /> on.</summary>
/// <param name="Frame">The frame the key takes effect at (the running sum of the u8 deltas).</param>
/// <param name="Bone">The bone (flags bits 0..5).</param>
/// <param name="Rotation">Flags bit 7: a rotation key (4 values w, x, y, z), else a position key (3 values).</param>
/// <param name="Compact">Flags bit 6: the values are s8, else s16.</param>
/// <param name="V0">The first value (position x, or rotation w).</param>
/// <param name="V1">The second value.</param>
/// <param name="V2">The third value.</param>
/// <param name="V3">The fourth value (rotation z; 0 for a position key).</param>
internal readonly record struct BosAnimationKey(
    int Frame,
    int Bone,
    bool Rotation,
    bool Compact,
    short V0,
    short V1,
    short V2,
    short V3);

/// <summary>One of the four header triggers: a time in seconds and the flags the clock ORs into its return.</summary>
/// <param name="Seconds">The f32 time.</param>
/// <param name="Flags">The u8 flags (the three bytes after them are padding).</param>
internal readonly record struct BosAnimationTrigger(float Seconds, byte Flags);

/// <summary>
///     A type-4 (.anm) section of a <see cref="BosClumpFile" /> from Fallout: Brotherhood of Steel: an actor animation
///     (TestOutput/bos-anm-re-20261013, investigator, and TestOutput/bos-anm-re-verify-20261013, independent verifier,
///     binding where they differ). PS2 and Xbox store the same bytes. Everything is little-endian and section-relative.
/// </summary>
/// <remarks>
///     <para>
///         Header [C: the type-4 fix-up 0x00127AA0 (Xbox 0x00064760, the same body) rebases <c>+0x08</c>, <c>+0x0C</c>,
///         <c>+0x10</c>, then <c>+0x34</c> and each name pointer of its 8-byte entries, then <c>+0x38</c>]: i32 <c>+0x00</c>
///         the bone count n, 1 to 64 (the decoder cache 0xC14 = 0x14 + 64 x 0x30 and the pose cache 0x620 bound it);
///         i32 <c>+0x04</c> the duration in frames at 60 per second; u32 <c>+0x08</c> the initial pose (n x 7 s16:
///         position x, y, z in 1/64 unit, then rotation w, x, y, z in 1/4096, the scalar FIRST); u32 <c>+0x0C</c> the
///         offsets (n x 4 s16, 1/64 unit); u32 <c>+0x10</c> the depth table (n x s8, each bone's depth in a pre-order
///         hierarchy); <c>+0x14</c> four triggers {f32 seconds, u8 flags, 3 pad}; u32 <c>+0x34</c> the sound-name table
///         (8-byte {char* name, resolved} entries ended by a zero name; 0 for none); u32 <c>+0x38</c> the sound-key table
///         (0x1C-byte entries ended by 0x7FFFFFFF; 0 for none); u8 <c>+0x3C</c> and <c>+0x3D</c> the sound class and mode;
///         <c>+0x40</c>..<c>+0x5F</c> runtime fields, zero on disk.
///     </para>
///     <para>
///         The tables are read THROUGH the header pointers, as the code reads them; their placement after the 0x60-byte
///         header (depth at 0x60, offsets at align16(0x60 + n), initial pose at align16(offsets + 8n), zero padding
///         between) is a refusal gate only, held by all 8,331 PS2 and 8,553 Xbox candidates (verifier). The key stream
///         (0x001296D0) starts right after the initial pose: u8 delta frames, u8 flags (bits 0..5 bone, bit 6 s8 values,
///         bit 7 rotation), then 3 (position) or 4 (rotation) values; it ends with the bytes FF 7F, zero padding to 4. With
///         sound tables, an unreferenced 40-byte block follows the padded stream, the name table starts exactly 0x28 bytes
///         after it, and the key table ends the animation.
///     </para>
///     <para>
///         Refused: n outside 1..64, a negative duration, a table off the placement rule or its padding not zero, a
///         non-zero header byte in 0x40..0x5F, depth[0] not 0, a depth below 0 or more than one past the previous bone's
///         (the depth stack has no such parent), a key whose bone is n or more (the decoder has no such test, so a stored
///         one would write past the cache), a stream that runs past the section, non-zero stream padding, one sound table
///         without the other, names not at stream end + 0x28, a name pointer outside the section or without a NUL, keys
///         before the names end, a key table that runs past the section, and (<see cref="BosAnimationTail.None" />) any
///         byte after the animation's own end.
///     </para>
///     <para>
///         ⚑ Measured (verifier census_v.py and census_v2.py; the net: n 1..64 and the three pointers inside
///         [0x40, length)): PS2 227 clumps, 21,092 sections, 8,331 candidates, 8,310 strict, 21 streaming, 0 refused,
///         1,884 distinct strict contents, 2,044 tags, no tag with two contents, 100 distinct contents and 116 tags with no
///         key; Xbox 8,553 candidates, 8,532 strict, the same 21 streaming, 9 tags with two contents (all through the
///         Xbox-only <c>resx/c1/CRB_1a/CRB_1a_a.clp</c>). ⛔ Controls (verifier): identity is stored (4096, 0, 0, 0) on
///         10,898 bones and (0, 0, 0, 4096) on 1, so w is stored first.
///     </para>
/// </remarks>
internal sealed class BosAnimation
{
    /// <summary>Bytes of the header before the tables.</summary>
    public const int HeaderLength = 0x60;

    /// <summary>The most bones an animation holds.</summary>
    public const int MaximumBones = 64;

    /// <summary>Offset of the u32 initial-pose pointer.</summary>
    public const int InitialPosePointerOffset = 0x08;

    /// <summary>Offset of the u32 offset-table pointer.</summary>
    public const int OffsetsPointerOffset = 0x0C;

    /// <summary>Offset of the u32 depth-table pointer.</summary>
    public const int DepthPointerOffset = 0x10;

    /// <summary>Offset of the four triggers.</summary>
    public const int TriggersOffset = 0x14;

    /// <summary>Offset of the u32 sound-name table pointer.</summary>
    public const int SoundNamesPointerOffset = 0x34;

    /// <summary>Offset of the u32 sound-key table pointer.</summary>
    public const int SoundKeysPointerOffset = 0x38;

    /// <summary>Offset of the u8 sound class.</summary>
    public const int SoundClassOffset = 0x3C;

    /// <summary>Offset of the u8 sound mode.</summary>
    public const int SoundModeOffset = 0x3D;

    /// <summary>Offset of the raw u16 after the sound mode.</summary>
    public const int Word3EOffset = 0x3E;

    /// <summary>The first runtime byte; 0x40..0x5F are zero on disk.</summary>
    public const int RuntimeOffset = 0x40;

    /// <summary>Bytes per initial-pose entry (7 s16).</summary>
    public const int PoseEntryLength = 14;

    /// <summary>Bytes per offset entry (4 s16).</summary>
    public const int OffsetEntryLength = 8;

    /// <summary>The triggers in the header.</summary>
    public const int TriggerCount = 4;

    /// <summary>Bytes per trigger.</summary>
    public const int TriggerLength = 8;

    /// <summary>The stream terminator's first byte (a delta of 255).</summary>
    public const byte TerminatorDelta = 0xFF;

    /// <summary>The stream terminator's second byte (flags 0x7F).</summary>
    public const byte TerminatorFlags = 0x7F;

    /// <summary>Flags bit 7: a rotation key.</summary>
    public const byte RotationFlag = 0x80;

    /// <summary>Flags bit 6: s8 values.</summary>
    public const byte CompactFlag = 0x40;

    /// <summary>Flags bits 0..5: the bone.</summary>
    public const byte BoneMask = 0x3F;

    /// <summary>The unreferenced block between the padded stream and the sound-name table.</summary>
    public const int SoundBlockLength = 0x28;

    /// <summary>Bytes per sound-name entry ({char* name, resolved}).</summary>
    public const int SoundNameEntryLength = 8;

    /// <summary>Bytes per sound key.</summary>
    public const int SoundKeyLength = 0x1C;

    /// <summary>The frame value that ends the sound-key table.</summary>
    public const int SoundKeyEnd = 0x7FFFFFFF;

    /// <summary>Frames per second of the clock (0x00128F78; the tick 0x00180A50 passes timestep x 60 x speed).</summary>
    public const int FramesPerSecond = 60;

    /// <summary>
    ///     How far past the last key the terminator reaches: read as a key it takes effect 255 frames after it. The
    ///     decoder has no end test, so a clock at or past that frame reads it (reachable in 2 retail animations).
    /// </summary>
    public const int TerminatorReach = 255;

    private static readonly int[] PointerOffsets =
        [InitialPosePointerOffset, OffsetsPointerOffset, DepthPointerOffset];

    private BosAnimation()
    {
        // Built only by TryParse.
    }

    /// <summary>Source name, for messages.</summary>
    public string Name { get; private init; } = string.Empty;

    /// <summary>Bytes of the section.</summary>
    public int Length { get; private init; }

    /// <summary>The bone count n (1 to 64).</summary>
    public int BoneCount { get; private init; }

    /// <summary>The duration in frames at 60 per second.</summary>
    public int Duration { get; private init; }

    /// <summary>The initial-pose pointer (<c>+0x08</c>).</summary>
    public int InitialPoseAt { get; private init; }

    /// <summary>The offset-table pointer (<c>+0x0C</c>).</summary>
    public int OffsetsAt { get; private init; }

    /// <summary>The depth-table pointer (<c>+0x10</c>).</summary>
    public int DepthsAt { get; private init; }

    /// <summary>Each bone's depth in the pre-order hierarchy (s8 as stored; 0 for bone 0).</summary>
    public IReadOnlyList<int> Depths { get; private init; } = [];

    /// <summary>The deepest bone's depth (0 to 16 on retail).</summary>
    public int MaximumDepth => Depths.Max();

    /// <summary>Each bone's offset words.</summary>
    public IReadOnlyList<BosAnimationOffset> Offsets { get; private init; } = [];

    /// <summary>Each bone's initial pose.</summary>
    public IReadOnlyList<BosAnimationBonePose> InitialPose { get; private init; } = [];

    /// <summary>The keys, in stream order (frames non-decreasing).</summary>
    public IReadOnlyList<BosAnimationKey> Keys { get; private init; } = [];

    /// <summary>The frame of the last key, or 0 when the animation has none.</summary>
    public int LastKeyFrame => Keys.Count == 0 ? 0 : Keys[^1].Frame;

    /// <summary>True when the stream holds no key (every bone stays at its initial pose).</summary>
    public bool IsStatic => Keys.Count == 0;

    /// <summary>The stream's first byte (the initial pose's end).</summary>
    public int StreamOffset { get; private init; }

    /// <summary>Just past the FF 7F terminator.</summary>
    public int StreamEnd { get; private init; }

    /// <summary>The animation's own end: after the stream padding, or after the sound-key table's terminator.</summary>
    public int End { get; private init; }

    /// <summary>Bytes after <see cref="End" /> (0 unless parsed with <see cref="BosAnimationTail.Streaming" />).</summary>
    public int TailLength => Length - End;

    /// <summary>The four triggers, raw.</summary>
    public IReadOnlyList<BosAnimationTrigger> Triggers { get; private init; } = [];

    /// <summary>The sound class at <c>+0x3C</c>.</summary>
    public byte SoundClass { get; private init; }

    /// <summary>The sound mode at <c>+0x3D</c>.</summary>
    public byte SoundMode { get; private init; }

    /// <summary>The raw u16 at <c>+0x3E</c>.</summary>
    public ushort Word3E { get; private init; }

    /// <summary>The sound-name table pointer, or 0.</summary>
    public int SoundNamesAt { get; private init; }

    /// <summary>The sound-key table pointer, or 0.</summary>
    public int SoundKeysAt { get; private init; }

    /// <summary>True when the animation carries the sound tables.</summary>
    public bool HasSoundTables => SoundNamesAt != 0;

    /// <summary>The sound names, in table order (Latin-1).</summary>
    public IReadOnlyList<string> SoundNames { get; private init; } = [];

    /// <summary>The sound keys before the 0x7FFFFFFF terminator.</summary>
    public int SoundKeyCount { get; private init; }

    /// <summary>
    ///     The census net (verifier census_v.py): at least 0x60 bytes, n 1 to 64 and the three table pointers inside
    ///     [0x40, length). Every candidate of both discs parses, strictly or as a streaming section.
    /// </summary>
    /// <param name="section">The section, or a prefix of at least 0x14 bytes.</param>
    /// <param name="length">The section's length.</param>
    /// <returns>True when the section is a candidate.</returns>
    public static bool IsCandidate(ReadOnlySpan<byte> section, long length)
    {
        if (length < HeaderLength || section.Length < TriggersOffset)
        {
            return false;
        }

        var n = BinaryPrimitives.ReadInt32LittleEndian(section);
        if (n < 1 || n > MaximumBones)
        {
            return false;
        }

        foreach (var at in PointerOffsets)
        {
            var pointer = BinaryPrimitives.ReadUInt32LittleEndian(section[at..]);
            if (pointer < RuntimeOffset || pointer >= length)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Parses an animation, throwing <see cref="InvalidDataException" /> when it is refused.</summary>
    public static BosAnimation Parse(ReadOnlySpan<byte> section, string name, BosAnimationTail tail = BosAnimationTail.None)
    {
        if (!TryParse(section, name, tail, out var animation, out var error))
        {
            throw new InvalidDataException(error);
        }

        return animation;
    }

    /// <summary>Parses an animation strictly (see the type remarks), reporting why rather than throwing.</summary>
    /// <param name="section">The section.</param>
    /// <param name="name">Source name, for messages.</param>
    /// <param name="tail">Whether bytes may follow the animation's own end.</param>
    /// <param name="animation">The animation, on success.</param>
    /// <param name="error">Why it is refused.</param>
    /// <returns>True when the section parses.</returns>
    public static bool TryParse(ReadOnlySpan<byte> section, string name, BosAnimationTail tail,
        out BosAnimation animation, out string error)
    {
        animation = null!;
        if (!TryReadHeader(section, out var n, out var duration, out var poseAt, out var offsetsAt, out var depthsAt,
                out error) ||
            !TryReadTables(section, n, (depthsAt, offsetsAt, poseAt), out var depths, out var offsets, out var poses,
                out error))
        {
            error = name + ": " + error;
            return false;
        }

        var stream = poseAt + PoseEntryLength * n;
        if (!TryReadStream(section, n, stream, out var keys, out var streamEnd, out error) ||
            !TryReadSoundTables(section, streamEnd, out var namesAt, out var keysAt, out var names, out var soundKeys,
                out var end, out error))
        {
            error = name + ": " + error;
            return false;
        }

        if (tail == BosAnimationTail.None && end != section.Length)
        {
            error = string.Create(CultureInfo.InvariantCulture,
                $"{name}: the animation ends at {end}, not at the section's end {section.Length}.");
            return false;
        }

        var triggers = new BosAnimationTrigger[TriggerCount];
        for (var k = 0; k < TriggerCount; k++)
        {
            var at = TriggersOffset + TriggerLength * k;
            triggers[k] = new BosAnimationTrigger(BinaryPrimitives.ReadSingleLittleEndian(section[at..]),
                section[at + 4]);
        }

        animation = new BosAnimation
        {
            Name = name,
            Length = section.Length,
            BoneCount = n,
            Duration = duration,
            InitialPoseAt = poseAt,
            OffsetsAt = offsetsAt,
            DepthsAt = depthsAt,
            Depths = depths,
            Offsets = offsets,
            InitialPose = poses,
            Keys = keys,
            StreamOffset = stream,
            StreamEnd = streamEnd,
            End = end,
            Triggers = triggers,
            SoundClass = section[SoundClassOffset],
            SoundMode = section[SoundModeOffset],
            Word3E = BinaryPrimitives.ReadUInt16LittleEndian(section[Word3EOffset..]),
            SoundNamesAt = namesAt,
            SoundKeysAt = keysAt,
            SoundNames = names,
            SoundKeyCount = soundKeys
        };
        error = string.Empty;
        return true;
    }

    /// <summary>The header gates: length, n, duration, the table placement rule and the zero runtime bytes.</summary>
    private static bool TryReadHeader(ReadOnlySpan<byte> section, out int n, out int duration, out int poseAt,
        out int offsetsAt, out int depthsAt, out string error)
    {
        var culture = CultureInfo.InvariantCulture;
        n = duration = poseAt = offsetsAt = depthsAt = 0;
        if (section.Length < HeaderLength)
        {
            error = string.Create(culture, $"{section.Length} bytes is shorter than the {HeaderLength}-byte header.");
            return false;
        }

        n = BinaryPrimitives.ReadInt32LittleEndian(section);
        duration = BinaryPrimitives.ReadInt32LittleEndian(section[4..]);
        if (n < 1 || n > MaximumBones)
        {
            error = string.Create(culture, $"the bone count {n} is not 1 to {MaximumBones}.");
            return false;
        }

        if (duration < 0)
        {
            error = string.Create(culture, $"the duration {duration} is negative.");
            return false;
        }

        var pose = BinaryPrimitives.ReadUInt32LittleEndian(section[InitialPosePointerOffset..]);
        var offsets = BinaryPrimitives.ReadUInt32LittleEndian(section[OffsetsPointerOffset..]);
        var depths = BinaryPrimitives.ReadUInt32LittleEndian(section[DepthPointerOffset..]);
        var wantOffsets = Align16(HeaderLength + n);
        var wantPose = Align16(wantOffsets + OffsetEntryLength * n);
        if (depths != HeaderLength || offsets != (uint)wantOffsets || pose != (uint)wantPose)
        {
            error = string.Create(culture,
                $"the tables (depths at {depths}, offsets at {offsets}, initial pose at {pose}) are not at {HeaderLength}, {wantOffsets} and {wantPose}, the placement every retail animation keeps.");
            return false;
        }

        poseAt = (int)pose;
        offsetsAt = (int)offsets;
        depthsAt = (int)depths;
        if ((long)poseAt + (long)PoseEntryLength * n > section.Length)
        {
            error = string.Create(culture, $"the initial pose at {poseAt} runs past the {section.Length}-byte section.");
            return false;
        }

        if (section[(depthsAt + n)..offsetsAt].ContainsAnyExcept((byte)0) ||
            section[(offsetsAt + OffsetEntryLength * n)..poseAt].ContainsAnyExcept((byte)0))
        {
            error = "the padding between the tables is not zero.";
            return false;
        }

        if (section[RuntimeOffset..HeaderLength].ContainsAnyExcept((byte)0))
        {
            error = "a runtime header byte in 0x40..0x5F is not zero.";
            return false;
        }

        error = string.Empty;
        return true;
    }

    /// <summary>The depth, offset and initial-pose tables, read through the pointers; the depth gates.</summary>
    private static bool TryReadTables(ReadOnlySpan<byte> section, int n,
        (int Depths, int Offsets, int Poses) at, out int[] depths, out BosAnimationOffset[] offsets,
        out BosAnimationBonePose[] poses, out string error)
    {
        var culture = CultureInfo.InvariantCulture;
        depths = new int[n];
        offsets = new BosAnimationOffset[n];
        poses = new BosAnimationBonePose[n];
        for (var b = 0; b < n; b++)
        {
            depths[b] = (sbyte)section[at.Depths + b];
            var o = section[(at.Offsets + OffsetEntryLength * b)..];
            offsets[b] = new BosAnimationOffset(BinaryPrimitives.ReadInt16LittleEndian(o),
                BinaryPrimitives.ReadInt16LittleEndian(o[2..]), BinaryPrimitives.ReadInt16LittleEndian(o[4..]),
                BinaryPrimitives.ReadInt16LittleEndian(o[6..]));
            var p = section[(at.Poses + PoseEntryLength * b)..];
            poses[b] = new BosAnimationBonePose(BinaryPrimitives.ReadInt16LittleEndian(p),
                BinaryPrimitives.ReadInt16LittleEndian(p[2..]), BinaryPrimitives.ReadInt16LittleEndian(p[4..]),
                BinaryPrimitives.ReadInt16LittleEndian(p[6..]), BinaryPrimitives.ReadInt16LittleEndian(p[8..]),
                BinaryPrimitives.ReadInt16LittleEndian(p[10..]), BinaryPrimitives.ReadInt16LittleEndian(p[12..]));
        }

        if (depths[0] != 0)
        {
            error = string.Create(culture, $"bone 0's depth is {depths[0]}, not 0.");
            return false;
        }

        for (var b = 1; b < n; b++)
        {
            if (depths[b] < 0 || depths[b] > depths[b - 1] + 1)
            {
                error = string.Create(culture,
                    $"bone {b}'s depth {depths[b]} after bone {b - 1}'s {depths[b - 1]} is negative or jumps by more than one, which the depth stack cannot parent.");
                return false;
            }
        }

        error = string.Empty;
        return true;
    }

    /// <summary>The key stream (0x001296D0's walk) to its FF 7F terminator and its zero padding to 4.</summary>
    private static bool TryReadStream(ReadOnlySpan<byte> section, int n, int at, out List<BosAnimationKey> keys,
        out int streamEnd, out string error)
    {
        var culture = CultureInfo.InvariantCulture;
        keys = [];
        streamEnd = 0;
        var frame = 0;
        Span<short> values = stackalloc short[4];
        while (true)
        {
            if (at + 2 > section.Length)
            {
                error = string.Create(culture, $"the key stream runs past the section's end at {at}.");
                return false;
            }

            var delta = section[at];
            var flags = section[at + 1];
            if (delta == TerminatorDelta && flags == TerminatorFlags)
            {
                streamEnd = at + 2;
                break;
            }

            var rotation = (flags & RotationFlag) != 0;
            var compact = (flags & CompactFlag) != 0;
            var count = rotation ? 4 : 3;
            var bytes = compact ? count : 2 * count;
            if (at + 2 + bytes > section.Length)
            {
                error = string.Create(culture, $"the key at {at} runs past the section's end.");
                return false;
            }

            var bone = flags & BoneMask;
            if (bone >= n)
            {
                error = string.Create(culture, $"the key at {at} names bone {bone} of an animation of {n} bones.");
                return false;
            }

            values.Clear();
            for (var k = 0; k < count; k++)
            {
                values[k] = compact
                    ? (sbyte)section[at + 2 + k]
                    : BinaryPrimitives.ReadInt16LittleEndian(section[(at + 2 + 2 * k)..]);
            }

            frame += delta;
            keys.Add(new BosAnimationKey(frame, bone, rotation, compact, values[0], values[1], values[2], values[3]));
            at += 2 + bytes;
        }

        var padded = Align4(streamEnd);
        if (padded > section.Length || section[streamEnd..padded].ContainsAnyExcept((byte)0))
        {
            error = string.Create(culture, $"the stream padding after {streamEnd} is not zero bytes inside the section.");
            return false;
        }

        error = string.Empty;
        return true;
    }

    /// <summary>The sound tables after the padded stream (see the type remarks), or the padded stream's end.</summary>
    private static bool TryReadSoundTables(ReadOnlySpan<byte> section, int streamEnd, out int namesAt, out int keysAt,
        out List<string> names, out int soundKeys, out int end, out string error)
    {
        var culture = CultureInfo.InvariantCulture;
        names = [];
        soundKeys = 0;
        var padded = Align4(streamEnd);
        end = padded;
        var namesPointer = BinaryPrimitives.ReadUInt32LittleEndian(section[SoundNamesPointerOffset..]);
        var keysPointer = BinaryPrimitives.ReadUInt32LittleEndian(section[SoundKeysPointerOffset..]);
        namesAt = 0;
        keysAt = 0;
        if (namesPointer == 0 && keysPointer == 0)
        {
            error = string.Empty;
            return true;
        }

        if (namesPointer == 0 || keysPointer == 0)
        {
            error = "one sound table is named without the other.";
            return false;
        }

        if (namesPointer != padded + SoundBlockLength)
        {
            error = string.Create(culture,
                $"the sound names at {namesPointer} are not at the padded stream's end {padded} + 0x28.");
            return false;
        }

        namesAt = (int)namesPointer;
        var at = namesAt;
        while (true)
        {
            if (at + SoundNameEntryLength > section.Length)
            {
                error = "the sound-name table runs past the section's end.";
                return false;
            }

            var pointer = BinaryPrimitives.ReadUInt32LittleEndian(section[at..]);
            at += SoundNameEntryLength;
            if (pointer == 0)
            {
                break;
            }

            var nul = pointer < section.Length ? section[(int)pointer..].IndexOf((byte)0) : -1;
            if (nul < 0)
            {
                error = string.Create(culture, $"the sound name at {pointer} is not a NUL-terminated string of the section.");
                return false;
            }

            names.Add(Encoding.Latin1.GetString(section.Slice((int)pointer, nul)));
        }

        if (keysPointer < at)
        {
            error = string.Create(culture, $"the sound keys at {keysPointer} start before the names end at {at}.");
            return false;
        }

        keysAt = (int)keysPointer;
        at = keysAt;
        while (true)
        {
            if (at + 4 > section.Length)
            {
                error = "the sound-key table runs past the section's end.";
                return false;
            }

            if (BinaryPrimitives.ReadInt32LittleEndian(section[at..]) == SoundKeyEnd)
            {
                at += 4;
                break;
            }

            soundKeys++;
            at += SoundKeyLength;
        }

        end = at;
        error = string.Empty;
        return true;
    }

    private static int Align16(int value)
    {
        return (value + 15) & ~15;
    }

    private static int Align4(int value)
    {
        return (value + 3) & ~3;
    }
}
