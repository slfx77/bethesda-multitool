namespace BethesdaMultitool.Core.Formats.Audio;

/// <summary>
///     One XMIDI event stream (an <c>EVNT</c> chunk) and its conversion to an SMF track.
///     <para>
///         The conversion is a scheduling problem rather than a translation: XMIDI states when a
///         note STARTS and how long it lasts, while SMF states when it starts and, separately, when
///         it stops. So events are collected at absolute ticks — each NOTE ON also queuing its
///         release — then re-emitted in time order as delta times.
///     </para>
/// </summary>
internal sealed class XmidiSequence
{
    /// <summary>Velocity written on the synthesized note-offs.</summary>
    public const byte ReleaseVelocity = 64;

    /// <summary>The SMF default tempo, 120 BPM, in force until the first tempo event.</summary>
    public const int DefaultMicrosecondsPerQuarter = 500_000;

    /// <summary>XMIDI's FOR controller (CC 116): a loop starts here; the value is its count, 0 meaning forever.</summary>
    public const byte ForController = 116;

    /// <summary>
    ///     XMIDI's NEXT controller (CC 117): a value of 64 or more jumps back to the open FOR, a lower one is a BREAK that
    ///     closes the loop without jumping.
    /// </summary>
    public const byte NextController = 117;

    private readonly byte[] _events;

    public XmidiSequence(byte[] events, int? timbreCount = null)
    {
        ArgumentNullException.ThrowIfNull(events);
        _events = events;
        TimbreCount = timbreCount;
    }

    /// <summary>Raw event bytes, as they sit in the chunk.</summary>
    public ReadOnlySpan<byte> Events => _events;

    /// <summary>
    ///     Entries in the <c>TIMB</c> chunk of this sequence's FORM (the patch and bank pairs it asks
    ///     the driver to load), or null when the FORM carries none.
    /// </summary>
    public int? TimbreCount { get; }

    /// <summary>
    ///     Builds the SMF track body (no <c>MTrk</c> header) for this sequence through
    ///     <see cref="StandardMidiWriter.BuildTrackBody" />. The end of track sits on the last scheduled event
    ///     (a delta of 0), so the bytes are those this method wrote before the writer was shared.
    /// </summary>
    public List<byte> ToMidiTrack(string sourceName)
    {
        var scheduled = Schedule(sourceName);
        scheduled.Sort(static (a, b) => a.Tick != b.Tick ? a.Tick.CompareTo(b.Tick) : a.Order.CompareTo(b.Order));

        var endTick = scheduled.Count == 0 ? 0 : scheduled[^1].Tick;
        return StandardMidiWriter.BuildTrackBody(scheduled.Select(static s => (s.Tick, s.Bytes)), endTick);
    }

    /// <summary>
    ///     What the converted track holds, read off the same walk <see cref="ToMidiTrack" /> writes
    ///     it from: the NOTE ONs, the tempo events, the tick of the last event (releases included)
    ///     and the playing time through the tempo map at <see cref="XmidiFile.TicksPerQuarterNote" />.
    ///     <para>
    ///         It also says where the music itself stops and where it loops, which the length alone hides: Arena's
    ///         <c>SUNNYDAY.XMI</c> converts to 1,199,309 ticks (9,994.242 s), but its last note ends on tick 5,787
    ///         (48.225 s), and its FOR at tick 29 and NEXT at tick 5,789 loop that span forever, so a player that
    ///         honors them never reaches the 1,193,520-tick rest and the one controller after it. The same song's
    ///         HMI version in Daggerfall loops over the same ticks, 29 to 5,789, read from FALL.EXE.
    ///     </para>
    /// </summary>
    public XmidiSequenceSummary Summarize(string sourceName)
    {
        var scheduled = Schedule(sourceName);
        var notes = 0;
        var tempos = new List<(long Tick, int MicrosecondsPerQuarter)>();
        long length = 0;
        long? notesEnd = null;
        var open = new Stack<(long Tick, int Count)>();
        var closed = new List<(long Start, long End, int Count)>();
        var unmatched = 0;
        foreach (var (tick, _, bytes) in scheduled)
        {
            length = Math.Max(length, tick);
            if (bytes.Length == 3 && (bytes[0] & 0xF0) == 0x90)
            {
                notes++;
            }

            // A release: every NOTE ON schedules one, and a source NOTE OFF (none ships) ends a note too.
            if (bytes.Length == 3 && (bytes[0] & 0xF0) == 0x80)
            {
                notesEnd = Math.Max(notesEnd ?? 0, tick);
            }

            // A tempo meta as scheduled: FF 51, the encoded length 3, then 24-bit microseconds per quarter.
            // The walk only moves forward, so these arrive in tick order.
            if (bytes is [0xFF, 0x51, 0x03, var high, var middle, var low])
            {
                tempos.Add((tick, (high << 16) | (middle << 8) | low));
            }

            // FOR and NEXT pair up in stream order, which the walk keeps for source events (a release is no controller).
            // A NEXT with no open FOR, and a FOR no NEXT closes, are counted; a BREAK closes its FOR without a loop.
            if (bytes is [var status, var controller, var value] && (status & 0xF0) == 0xB0)
            {
                if (controller == ForController)
                {
                    open.Push((tick, value));
                }
                else if (controller == NextController)
                {
                    if (!open.TryPop(out var opened))
                    {
                        unmatched++;
                    }
                    else if (value >= 64)
                    {
                        closed.Add((opened.Tick, tick, opened.Count));
                    }
                }
            }
        }

        unmatched += open.Count;
        var loops = closed
            .Select(loop => new XmidiLoop(loop.Start, loop.End, loop.Count, SecondsAt(loop.Start, tempos),
                SecondsAt(loop.End, tempos)))
            .ToList();
        return new XmidiSequenceSummary(notes, tempos, length, SecondsAt(length, tempos), notesEnd,
            notesEnd is { } end ? SecondsAt(end, tempos) : null, loops, unmatched);
    }

    /// <summary>
    ///     Playing time from tick 0 to <paramref name="tick" /> through the tempo map at
    ///     <see cref="XmidiFile.TicksPerQuarterNote" />, with <see cref="DefaultMicrosecondsPerQuarter" /> in force until
    ///     the first tempo event. Integer tick-microseconds until the one division, so a long tempo map adds no rounding.
    /// </summary>
    private static double SecondsAt(long tick, List<(long Tick, int MicrosecondsPerQuarter)> tempos)
    {
        long elapsed = 0;
        long previousTick = 0;
        var microseconds = DefaultMicrosecondsPerQuarter;
        foreach (var (tempoTick, value) in tempos)
        {
            if (tempoTick > tick)
            {
                break;
            }

            elapsed += (tempoTick - previousTick) * microseconds;
            previousTick = tempoTick;
            microseconds = value;
        }

        elapsed += (tick - previousTick) * microseconds;
        return elapsed / (XmidiFile.TicksPerQuarterNote * 1_000_000.0);
    }

    /// <summary>
    ///     Walks the event stream into events at absolute ticks, in source order: every source event
    ///     the track carries plus one release per NOTE ON. <see cref="ToMidiTrack" /> sorts and writes
    ///     these; <see cref="Summarize" /> counts them.
    /// </summary>
    private List<(long Tick, int Order, byte[] Bytes)> Schedule(string sourceName)
    {
        ArgumentNullException.ThrowIfNull(sourceName);

        // Order matters at equal ticks, so the index is the tiebreaker and note-offs sort after
        // anything already queued at the same instant.
        var scheduled = new List<(long Tick, int Order, byte[] Bytes)>();
        var order = 0;

        var position = 0;
        long tick = 0;
        while (position < _events.Length)
        {
            var value = _events[position];
            if (value < 0x80)
            {
                // A delay is a RUN of sub-0x80 bytes whose values ADD. Not a variable-length
                // quantity — reading it as one silently compresses long rests.
                while (position < _events.Length && _events[position] < 0x80)
                {
                    tick += _events[position];
                    position++;
                }

                continue;
            }

            var status = _events[position++];
            if (status == 0xFF)
            {
                var meta = ReadMeta(position, out var next);

                // ⚠ ReadMeta returns [type, ...encodedLength, ...payload], so the TYPE is index 0.
                // Testing index 1 reads the first length byte instead, lets the source's own
                // end-of-track through as an ordinary event, and yields a track with TWO of them.
                if (meta.Length >= 1 && meta[0] == 0x2F)
                {
                    break; // end of track; this converter writes its own
                }

                scheduled.Add((tick, order++, [0xFF, .. meta]));
                position = next;
                continue;
            }

            if (status is 0xF0 or 0xF7)
            {
                var length = ReadVariableLength(position, out var afterLength);
                var payload = _events.AsSpan(afterLength, Math.Min(length, _events.Length - afterLength)).ToArray();
                scheduled.Add((tick, order++, [status, .. EncodeVariableLength(payload.Length), .. payload]));
                position = afterLength + length;
                continue;
            }

            var kind = status & 0xF0;
            if (kind == 0x90)
            {
                // NOTE ON: note, velocity, then a variable-length DURATION. The matching release
                // exists nowhere in the source and has to be scheduled here.
                Require(position + 1 < _events.Length, sourceName, "a truncated NOTE ON");
                var note = _events[position];
                var velocity = _events[position + 1];
                var duration = ReadVariableLength(position + 2, out var afterDuration);
                position = afterDuration;

                scheduled.Add((tick, order++, [status, note, velocity]));
                scheduled.Add((tick + duration, order++, [(byte)(0x80 | (status & 0x0F)), note, ReleaseVelocity]));
                continue;
            }

            var dataBytes = kind is 0xC0 or 0xD0 ? 1 : 2;
            Require(position + dataBytes <= _events.Length, sourceName, $"a truncated 0x{status:X2} event");
            scheduled.Add((tick, order++, [status, .. _events.AsSpan(position, dataBytes)]));
            position += dataBytes;
        }

        return scheduled;
    }

    private static void Require(bool condition, string sourceName, string what)
    {
        if (!condition)
        {
            throw new InvalidDataException($"'{sourceName}' ends with {what}.");
        }
    }

    /// <summary>
    ///     Encodes a length as MIDI's variable-length quantity; forwards to
    ///     <see cref="StandardMidiWriter.EncodeVariableLength" />, which owns the encoding.
    /// </summary>
    internal static byte[] EncodeVariableLength(int value)
    {
        return StandardMidiWriter.EncodeVariableLength(value);
    }

    private byte[] ReadMeta(int position, out int next)
    {
        var type = _events[position];
        var length = ReadVariableLength(position + 1, out var afterLength);
        var payload = _events.AsSpan(afterLength, Math.Min(length, _events.Length - afterLength)).ToArray();
        next = afterLength + length;
        return [type, .. EncodeVariableLength(payload.Length), .. payload];
    }

    private int ReadVariableLength(int position, out int next)
    {
        var value = 0;
        while (position < _events.Length)
        {
            var b = _events[position++];
            value = (value << 7) | (b & 0x7F);
            if ((b & 0x80) == 0)
            {
                break;
            }
        }

        next = position;
        return value;
    }
}

/// <summary>What one XMIDI sequence's converted track holds (see <see cref="XmidiSequence.Summarize" />).</summary>
/// <param name="NoteCount">NOTE ON events; each also schedules one release.</param>
/// <param name="Tempos">Tempo events in stream order: the tick and the microseconds per quarter note.</param>
/// <param name="LengthTicks">Tick of the track's last event, releases included.</param>
/// <param name="DurationSeconds">
///     Playing time to <paramref name="LengthTicks" /> through the tempo map at 60 ticks per quarter note, with
///     <see cref="XmidiSequence.DefaultMicrosecondsPerQuarter" /> in force until the first tempo event.
/// </param>
/// <param name="NotesEndTick">Tick of the last release, where the last note stops sounding; null without notes.</param>
/// <param name="NotesEndSeconds">Playing time to <paramref name="NotesEndTick" /> through the same tempo map.</param>
/// <param name="Loops">Every FOR closed by a NEXT that jumps back, in the order the NEXTs come.</param>
/// <param name="UnmatchedLoopControllers">NEXTs with no open FOR, plus FORs no NEXT or BREAK closes.</param>
internal sealed record XmidiSequenceSummary(
    int NoteCount,
    IReadOnlyList<(long Tick, int MicrosecondsPerQuarter)> Tempos,
    long LengthTicks,
    double DurationSeconds,
    long? NotesEndTick,
    double? NotesEndSeconds,
    IReadOnlyList<XmidiLoop> Loops,
    int UnmatchedLoopControllers);

/// <summary>
///     One XMIDI loop: the FOR (CC 116) a NEXT (CC 117, value 64 or more) jumps back to. Every looping XMIDI file of the
///     Arena CD (93 of its 107) holds exactly one, a FOR of count 0, forever.
/// </summary>
/// <param name="StartTick">The FOR's tick, where the loop starts again.</param>
/// <param name="EndTick">The NEXT's tick, where it jumps back.</param>
/// <param name="Count">The FOR's value: the loop count, 0 meaning forever.</param>
/// <param name="StartSeconds">Playing time to <paramref name="StartTick" /> through the tempo map.</param>
/// <param name="EndSeconds">Playing time to <paramref name="EndTick" /> through the tempo map.</param>
internal readonly record struct XmidiLoop(long StartTick, long EndTick, int Count, double StartSeconds, double EndSeconds);
