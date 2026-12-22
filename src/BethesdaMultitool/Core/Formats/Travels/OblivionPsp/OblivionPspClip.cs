using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>One key of a clip's node: the node's whole place below its parent.</summary>
/// <param name="Time">Seconds from the clip's start.</param>
/// <param name="Rotation">
///     The stored quaternion, which <see cref="Matrix4x4.CreateFromQuaternion(Quaternion)" /> turns into the node's rows.
/// </param>
/// <param name="Translation">The stored translation.</param>
internal readonly record struct OblivionPspClipKey(float Time, Quaternion Rotation, Vector3 Translation);

/// <summary>
///     An Oblivion PSP character clip (<c>rwID_HANIMANIMATION</c>): RenderWare's Animation chunk <c>0x1B</c> of
///     uncompressed key frames, one track a node of the hierarchy it was made for. Little-endian.
/// </summary>
/// <remarks>
///     <para>
///         Layout: a 12-byte chunk header, i32 version 0x100, i32 scheme 1, i32 frame count, i32 flags, f32 duration, then
///         36 bytes a frame: f32 time, the quaternion x y z w, the translation, i32 the byte offset of the same node's
///         previous frame. The frames open with one a node at time 0, in node order; every later frame joins the track
///         its offset leads to.
///     </para>
///     <para>
///         Measured over the six builds' 3,032 clips (TestOutput/mobile-20261111/PSP-ACTORS/stage2/pose_check.py): every
///         size fits, no link leaves its clip and every track ends at the duration. The quaternion's sense is settled by
///         the result: used as stored, GiantRat's first idle frame is its stored pose (3.000 of 3); conjugated, every
///         character's pose breaks.
///     </para>
/// </remarks>
/// <param name="Duration">The clip's length in seconds.</param>
/// <param name="Tracks">Each node's keys, in node order, their times never falling.</param>
internal sealed record OblivionPspClip(float Duration, IReadOnlyList<IReadOnlyList<OblivionPspClipKey>> Tracks)
{
    /// <summary>The wrapper type of a clip.</summary>
    public const string ResourceType = "rwID_HANIMANIMATION";

    private const uint AnimationChunk = 0x1B;
    private const int Version = 0x100;
    private const int UncompressedScheme = 1;
    private const int FramesOffset = 32;
    private const int FrameLength = 36;

    /// <summary>Reads a clip.</summary>
    /// <param name="payload">The resource's payload.</param>
    /// <param name="error">Why it does not read, or null.</param>
    /// <returns>The clip, or null.</returns>
    public static OblivionPspClip? TryRead(ReadOnlySpan<byte> payload, out string? error)
    {
        if (payload.Length < FramesOffset || BinaryPrimitives.ReadUInt32LittleEndian(payload) != AnimationChunk ||
            I32(payload, 12) != Version || I32(payload, 16) != UncompressedScheme)
        {
            error = "The resource is no version 0x100 animation of uncompressed key frames.";
            return null;
        }

        var count = I32(payload, 20);
        var duration = F32(payload, 28);
        if (count <= 0 || FramesOffset + (long)count * FrameLength != payload.Length || !float.IsFinite(duration) ||
            duration < 0)
        {
            error = string.Create(CultureInfo.InvariantCulture,
                $"The animation declares {count} frames over {duration} seconds in {payload.Length} bytes.");
            return null;
        }

        var tracks = new List<List<OblivionPspClipKey>>();
        var trackOf = new int[count];
        for (var frame = 0; frame < count; frame++)
        {
            var at = FramesOffset + frame * FrameLength;
            var key = new OblivionPspClipKey(F32(payload, at),
                new Quaternion(F32(payload, at + 4), F32(payload, at + 8), F32(payload, at + 12), F32(payload, at + 16)),
                new Vector3(F32(payload, at + 20), F32(payload, at + 24), F32(payload, at + 28)));
            if (!float.IsFinite(key.Time) || !float.IsFinite(key.Rotation.LengthSquared()) ||
                key.Rotation.LengthSquared() < 0.5f || !float.IsFinite(key.Translation.LengthSquared()))
            {
                error = string.Create(CultureInfo.InvariantCulture, $"Frame {frame} holds no usable key.");
                return null;
            }

            if (frame == tracks.Count && key.Time == 0f)
            {
                trackOf[frame] = tracks.Count;
                tracks.Add([key]);
                continue;
            }

            var previous = I32(payload, at + 32);
            if (previous < 0 || previous % FrameLength != 0 || previous / FrameLength >= frame ||
                tracks[trackOf[previous / FrameLength]][^1].Time > key.Time)
            {
                error = string.Create(CultureInfo.InvariantCulture,
                    $"Frame {frame} follows the byte offset {previous}, which is no earlier frame of its node.");
                return null;
            }

            trackOf[frame] = trackOf[previous / FrameLength];
            tracks[trackOf[frame]].Add(key);
        }

        error = null;
        return new OblivionPspClip(duration, tracks.ConvertAll(static IReadOnlyList<OblivionPspClipKey> (track) =>
            track.AsReadOnly()).AsReadOnly());
    }

    private static int I32(ReadOnlySpan<byte> body, int offset) => BinaryPrimitives.ReadInt32LittleEndian(body[offset..]);

    private static float F32(ReadOnlySpan<byte> body, int offset) =>
        BinaryPrimitives.ReadSingleLittleEndian(body[offset..]);
}
