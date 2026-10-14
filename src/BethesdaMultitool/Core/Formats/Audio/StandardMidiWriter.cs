namespace BethesdaMultitool.Core.Formats.Audio;

/// <summary>
///     The standard MIDI file writer the classic music converters share: XMIDI (<see cref="XmidiFile" />) and
///     HMI (<see cref="HmiMidiConverter" />) each sort their own events and hand them here in play order.
///     <para>
///         Only format 0 is written: one <c>MTrk</c> holding every event, so the order of events that fall on
///         the same tick is the order the converter chose, which SMF leaves undefined across the tracks of a
///         format 1 file. No running status is written; every event carries its status byte.
///     </para>
/// </summary>
internal static class StandardMidiWriter
{
    /// <summary>The bytes of the header chunk (<c>MThd</c>, length, format, track count, division).</summary>
    public const int HeaderChunkLength = 14;

    /// <summary>Encodes a delta time or a length as MIDI's variable-length quantity, 7 bits per byte, most significant first.</summary>
    public static byte[] EncodeVariableLength(long value)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(value);

        var buffer = new Stack<byte>();
        buffer.Push((byte)(value & 0x7F));
        value >>= 7;
        while (value > 0)
        {
            buffer.Push((byte)((value & 0x7F) | 0x80));
            value >>= 7;
        }

        return [.. buffer];
    }

    /// <summary>
    ///     Builds an <c>MTrk</c> body (no chunk header) from events already in play order: each gets the delta
    ///     from the one before it, then an end-of-track meta at <paramref name="endTick" />.
    /// </summary>
    /// <exception cref="ArgumentException">
    ///     An event's tick is earlier than the one before it, or <paramref name="endTick" /> is earlier than the
    ///     last event.
    /// </exception>
    public static List<byte> BuildTrackBody(IEnumerable<(long Tick, byte[] Bytes)> events, long endTick)
    {
        ArgumentNullException.ThrowIfNull(events);

        var body = new List<byte>();
        long previous = 0;
        foreach (var (tick, bytes) in events)
        {
            if (tick < previous)
            {
                throw new ArgumentException(
                    $"An event at tick {tick} follows one at tick {previous}; events must be in play order.",
                    nameof(events));
            }

            body.AddRange(EncodeVariableLength(tick - previous));
            body.AddRange(bytes);
            previous = tick;
        }

        if (endTick < previous)
        {
            throw new ArgumentException($"End of track at tick {endTick} precedes the last event at tick {previous}.",
                nameof(endTick));
        }

        body.AddRange(EncodeVariableLength(endTick - previous));
        body.AddRange([0xFF, 0x2F, 0x00]);
        return body;
    }

    /// <summary>Wraps one track body in a format 0 file: <c>MThd</c> (format 0, one track, the division) and <c>MTrk</c>.</summary>
    public static byte[] WriteFormat0(int division, IReadOnlyCollection<byte> body)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(division);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(division, 0x7FFF);
        ArgumentNullException.ThrowIfNull(body);

        var length = body.Count;
        var midi = new List<byte>(length + HeaderChunkLength + 8);
        midi.AddRange("MThd"u8);
        midi.AddRange([0, 0, 0, 6]);
        midi.AddRange([0, 0]); // format 0
        midi.AddRange([0, 1]); // one track
        midi.AddRange([(byte)(division >> 8), (byte)division]);
        midi.AddRange("MTrk"u8);
        midi.AddRange([(byte)(length >> 24), (byte)(length >> 16), (byte)(length >> 8), (byte)length]);
        midi.AddRange(body);
        return [.. midi];
    }
}
