using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using BethesdaMultitool.Core.Formats.RenderWare;

namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>The six authored parameters of the PSP's RenderWare UV-animation scheme 0x1C1.</summary>
internal readonly record struct OblivionPspUvParameters(float Angle, Vector2 Scale, float Shear, Vector2 Offset)
{
    public bool IsFinite => float.IsFinite(Angle) && float.IsFinite(Scale.X) && float.IsFinite(Scale.Y) &&
                            float.IsFinite(Shear) && float.IsFinite(Offset.X) && float.IsFinite(Offset.Y);

    /// <summary>Interpolate the parameters as the PSP callback at 0x276AC4 does.</summary>
    public OblivionPspUvParameters Interpolate(OblivionPspUvParameters next, float amount)
    {
        var angleDelta = next.Angle - Angle;
        if (angleDelta < -MathF.PI)
        {
            angleDelta += MathF.Tau;
        }
        else if (angleDelta > MathF.PI)
        {
            angleDelta -= MathF.Tau;
        }

        return new OblivionPspUvParameters(Angle + angleDelta * amount, Scale + (next.Scale - Scale) * amount,
            Shear + (next.Shear - Shear) * amount, Offset + (next.Offset - Offset) * amount);
    }
}

internal readonly record struct OblivionPspUvKeyframe(float Time, OblivionPspUvParameters Parameters);

/// <summary>A named animation inside one RWS resource, with tracks in stored node order.</summary>
internal sealed record OblivionPspUvAnimation(string Name, float Duration,
    IReadOnlyList<IReadOnlyList<OblivionPspUvKeyframe>> Tracks, IReadOnlyList<uint> Channels)
{
    private const uint StreamVersion = 0x100;
    private const uint ParameterScheme = 0x1C1;
    private const int HeaderSize = 88;
    private const int ChannelOffset = 56;
    private const int ChannelCount = 8;
    private const int KeyframeSize = 32;

    /// <summary>Samples one track at an explicit time within the clip.</summary>
    public OblivionPspUvParameters Sample(int trackIndex, float seconds)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(trackIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(trackIndex, Tracks.Count);
        ArgumentOutOfRangeException.ThrowIfNegative(seconds);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(seconds, Duration);
        ArgumentOutOfRangeException.ThrowIfEqual(seconds, float.NaN);
        var track = Tracks[trackIndex];
        var previous = track[0];
        for (var index = 1; index < track.Count; index++)
        {
            var next = track[index];
            if (seconds < next.Time)
            {
                return previous.Parameters.Interpolate(next.Parameters, (seconds - previous.Time) /
                    (next.Time - previous.Time));
            }

            previous = next;
        }

        return previous.Parameters;
    }

    public static OblivionPspUvAnimation? TryRead(ReadOnlySpan<byte> body)
    {
        if (body.Length < HeaderSize || ReadWord(body) != StreamVersion || ReadWord(body[4..]) != ParameterScheme)
        {
            return null;
        }

        var count = ReadWord(body[8..]);
        var keyBytes = body.Length - HeaderSize;
        var duration = ReadFloat(body[16..]);
        if (count == 0 || keyBytes % KeyframeSize != 0 || count != keyBytes / KeyframeSize ||
            ReadWord(body[12..]) != 0 || !float.IsFinite(duration) || duration < 0)
        {
            return null;
        }

        var nameBytes = body.Slice(24, 32);
        var nul = nameBytes.IndexOf((byte)0);
        var name = Encoding.Latin1.GetString(nul < 0 ? nameBytes : nameBytes[..nul]);
        if (name.Length == 0)
        {
            return null;
        }

        var tracks = new List<List<OblivionPspUvKeyframe>>();
        var keyTracks = new int[count];
        var lastIndices = new List<int>();
        for (var index = 0; index < keyTracks.Length; index++)
        {
            var key = body.Slice(HeaderSize + index * KeyframeSize, KeyframeSize);
            var time = ReadFloat(key);
            var parameters = new OblivionPspUvParameters(ReadFloat(key[4..]),
                new Vector2(ReadFloat(key[8..]), ReadFloat(key[12..])), ReadFloat(key[16..]),
                new Vector2(ReadFloat(key[20..]), ReadFloat(key[24..])));
            if (!float.IsFinite(time) || time < 0 || time > duration || !parameters.IsFinite)
            {
                return null;
            }

            // Initial keys start a new track. Their last word is unused in the original files.
            int track;
            if (time == 0)
            {
                track = tracks.Count;
                if (track == ChannelCount)
                {
                    return null;
                }

                tracks.Add([]);
                lastIndices.Add(index);
            }
            else
            {
                var previous = ReadWord(key[28..]);
                if (previous >= index)
                {
                    return null;
                }

                track = keyTracks[previous];
                if (previous != lastIndices[track] || time <= tracks[track][^1].Time)
                {
                    return null;
                }
            }

            keyTracks[index] = track;
            lastIndices[track] = index;
            tracks[track].Add(new OblivionPspUvKeyframe(time, parameters));
        }

        if (tracks.Any(track => track[^1].Time != duration))
        {
            return null;
        }

        // Only words for tracks present in the animation are used. The unused words need not be zero.
        var channels = new uint[tracks.Count];
        for (var index = 0; index < channels.Length; index++)
        {
            channels[index] = ReadWord(body[(ChannelOffset + sizeof(uint) * index)..]);
        }

        return new OblivionPspUvAnimation(name, duration,
            tracks.ConvertAll<IReadOnlyList<OblivionPspUvKeyframe>>(static track => track.AsReadOnly()).AsReadOnly(),
            Array.AsReadOnly(channels));
    }

    private static uint ReadWord(ReadOnlySpan<byte> bytes) => BinaryPrimitives.ReadUInt32LittleEndian(bytes);

    private static float ReadFloat(ReadOnlySpan<byte> bytes) => BinaryPrimitives.ReadSingleLittleEndian(bytes);
}

/// <summary>One UV-animation dictionary, identified by its header offset within its RWS resource.</summary>
internal sealed record OblivionPspUvAnimationDictionary(int HeaderOffset, IReadOnlyList<OblivionPspUvAnimation> Animations)
{
    public static OblivionPspUvAnimationDictionary? TryRead(int headerOffset, ReadOnlySpan<byte> body)
    {
        if (!RwChunk.TryRead(body, 0, body.Length, out var header) || header.Type != RwChunk.Struct ||
            header.Size != sizeof(uint))
        {
            return null;
        }

        var count = BinaryPrimitives.ReadUInt32LittleEndian(body[header.PayloadOffset..]);
        var animations = new List<OblivionPspUvAnimation>();
        var position = header.End;
        for (var index = 0u; index < count; index++)
        {
            if (!RwChunk.TryRead(body, position, body.Length, out var animation) ||
                animation.Type != OblivionPspRwsStream.AnimationChunk)
            {
                return null;
            }

            if (OblivionPspUvAnimation.TryRead(body.Slice(animation.PayloadOffset, animation.Size)) is { } curve)
            {
                animations.Add(curve);
            }

            position = animation.End;
        }

        return position == body.Length ? new OblivionPspUvAnimationDictionary(headerOffset, animations.AsReadOnly()) : null;
    }
}
