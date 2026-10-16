namespace BethesdaMultitool.Core.Formats.Audio;

/// <summary>
///     One XMIDI event stream (an <c>EVNT</c> chunk): the events as Arena's AIL 2 driver reads them
///     (<see cref="ReadEvents" />), which <see cref="XmidiPlayer" /> plays and <see cref="XmidiFile.Convert" /> writes,
///     and what the stream holds and how it loops (<see cref="Summarize" />).
///     <para>
///         The conversion is a scheduling problem rather than a translation: XMIDI states when a note STARTS and how
///         long it lasts, while SMF states when it starts and, separately, when it stops. So the player queues each
///         note's release as the driver does and sends it when it falls due.
///     </para>
/// </summary>
internal sealed class XmidiSequence
{
    // Policy limits, not format claims: reject before copying or expanding untrusted streams.
    internal const int MaximumEventBytes = 16 * 1024 * 1024;
    internal const int MaximumEvents = 250_000;

    /// <summary>Velocity of a note-off: the driver sends 8n note 00 (its queue aging, GENMIDI.ADV 0x0FE1..0x100A).</summary>
    public const byte ReleaseVelocity = 0;

    /// <summary>XMIDI's FOR controller (CC 116): a loop starts after it; the value is its pass count, 0 meaning forever.</summary>
    public const byte ForController = 116;

    /// <summary>
    ///     XMIDI's NEXT controller (CC 117): a value of 64 or more closes the loop of the highest open FOR, jumping back
    ///     while passes remain; a lower value does nothing (there is no BREAK in Arena's driver).
    /// </summary>
    public const byte NextController = 117;

    private readonly byte[] _events;

    public XmidiSequence(byte[] events, int? timbreCount = null)
    {
        ArgumentNullException.ThrowIfNull(events);
        if (events.Length > MaximumEventBytes)
        {
            throw new NotSupportedException($"XMIDI event data exceeds {MaximumEventBytes} bytes.");
        }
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

    /// <summary>Writes the ordered playback at 120 Hz, with source tempos retained as text.</summary>
    internal static List<byte> ToMidiTrack(string name, XmidiLoopExport export, XmidiPlayback playback)
    {
        IEnumerable<(long Tick, byte[] Bytes)> OrderedEvents()
        {
            yield return (0, XmidiPlayer.Meta(0x03, name));
            yield return (0, XmidiPlayer.Meta(0x01,
                "XMIDI as Arena's AIL 2 driver plays it, one tick = 1/120 s; " + export.Describe()));
            yield return (0, new byte[] { 0xFF, 0x51, 0x03, 0x07, 0xA1, 0x20 });
            long previous = 0;
            foreach (var item in playback.Items)
            {
                Require(item.Tick >= previous && item.Tick - previous <= 0x0FFFFFFF,
                    name, "an event delta outside SMF's four-byte VLQ range");
                previous = item.Tick;
                yield return (item.Tick, item.Bytes);
            }

            Require(playback.EndTick >= previous && playback.EndTick - previous <= 0x0FFFFFFF,
                name, "an end delta outside SMF's four-byte VLQ range");
        }

        return StandardMidiWriter.BuildTrackBody(OrderedEvents(), playback.EndTick);
    }

    /// <summary>
    ///     What the stream holds and how the driver loops it: the notes, the tempo metas (which the driver keeps only
    ///     for its beat counter), where the stored stream ends and where its notes end, the FOR/NEXT loops paired as
    ///     the driver pairs them, and where the default export (<see cref="XmidiLoopExport.Once" />) ends.
    ///     <para>
    ///         Arena's <c>SUNNYDAY.XMI</c> stores 1,199,309 ticks (9,994.242 s), but its last note ends on tick 5,787
    ///         (48.225 s) and its FOR at tick 29 and NEXT at tick 5,789 loop that span forever, so the driver never
    ///         reaches the 1,193,520-tick rest and the one controller after it: the export ends at tick 5,789
    ///         (48.242 s). The same song's HMI version in Daggerfall loops over the same ticks, read from FALL.EXE.
    ///     </para>
    /// </summary>
    public XmidiSequenceSummary Summarize(string sourceName)
    {
        var events = ReadEvents(sourceName);
        var notes = 0;
        var tempos = new List<(long Tick, int MicrosecondsPerQuarter)>();
        long length = 0;
        long? notesEnd = null;
        foreach (var current in events)
        {
            length = Math.Max(length, current.Tick);
            if (current.Kind == XmidiEventKind.Note)
            {
                notes++;
                var release = current.Tick + Math.Max(current.Duration, 1);
                notesEnd = Math.Max(notesEnd ?? 0, release);
                length = Math.Max(length, release);
            }
            else if (current.Kind == XmidiEventKind.Meta && TryReadTempo(current.Bytes, out var microseconds))
            {
                tempos.Add((current.Tick, microseconds));
            }
        }

        var (loops, unpaired) = PairLoops(events);
        var once = XmidiPlayer.Play(events, XmidiLoopExport.Once, sourceName);
        return new XmidiSequenceSummary(notes, tempos, length, notesEnd, loops, unpaired, once.EndTick, once.Stop,
            once.RepeatingLoop);
    }

    /// <summary>
    ///     The stream as the driver's event loop reads it (GENMIDI.ADV 0x1046..0x110D), in stream order, up to and
    ///     including the first end of track (the driver stops there). Each event carries the delay before it: every
    ///     delay byte costs max(value, 1) ticks, so a run adds up (it is NOT a variable-length quantity: two 0x7F bytes
    ///     are 254 ticks, not 16,383) and a 0x00 byte costs one. An 8n or 9n event is a note: note, velocity and a VLQ
    ///     duration, held as the 9n the driver sends. Events always carry a status byte.
    /// </summary>
    /// <exception cref="InvalidDataException">The stream ends inside an event.</exception>
    internal List<XmidiEvent> ReadEvents(string sourceName)
    {
        ArgumentNullException.ThrowIfNull(sourceName);

        var events = new List<XmidiEvent>();
        var position = 0;
        long tick = 0;
        long delay = 0;
        while (position < _events.Length)
        {
            var value = _events[position];
            if (value < 0x80)
            {
                // One delay byte: the countdown takes its value and the serve decrements before it tests.
                var cost = Math.Max((int)value, 1);
                delay += cost;
                tick += cost;
                position++;
                continue;
            }

            var offset = position;
            var status = _events[position++];
            if (events.Count >= MaximumEvents)
            {
                throw new NotSupportedException($"'{sourceName}' exceeds {MaximumEvents} XMIDI events.");
            }

            if (status == 0xFF)
            {
                Require(position < _events.Length, sourceName, "a truncated meta event");

                // ⚠ ReadMeta returns [type, ...encodedLength, ...payload], so the TYPE is index 0.
                var meta = ReadMeta(position, sourceName, out var next);
                position = next;
                if (meta[0] == 0x2F)
                {
                    Require(meta.Length == 2 && meta[1] == 0, sourceName, "a nonempty end-of-track meta");
                    events.Add(new XmidiEvent(offset, delay, tick, XmidiEventKind.EndOfTrack, [0xFF, .. meta], 0));
                    break;
                }

                events.Add(new XmidiEvent(offset, delay, tick, XmidiEventKind.Meta, [0xFF, .. meta], 0));
                delay = 0;
                continue;
            }

            if (status is 0xF0 or 0xF7)
            {
                var length = ReadVariableLength(position, sourceName, out var afterLength);
                Require(length <= _events.Length - afterLength, sourceName, "a truncated SysEx payload");
                var payload = _events.AsSpan(afterLength, length).ToArray();
                events.Add(new XmidiEvent(offset, delay, tick, XmidiEventKind.SysEx,
                    [status, .. EncodeVariableLength(payload.Length), .. payload], 0));
                position = afterLength + length;
                delay = 0;
                continue;
            }

            var kind = status & 0xF0;
            Require(status < 0xF0, sourceName, $"an unsupported status 0x{status:X2}");
            if (kind is 0x80 or 0x90)
            {
                // A note: note, velocity, then a variable-length DURATION. Its release exists nowhere in the source.
                Require(position + 1 < _events.Length, sourceName, "a truncated NOTE ON");
                var note = _events[position];
                var velocity = _events[position + 1];
                Require(note < 0x80 && velocity < 0x80, sourceName, "a note with a status byte in its data");
                var duration = ReadVariableLength(position + 2, sourceName, out var afterDuration);
                position = afterDuration;
                events.Add(new XmidiEvent(offset, delay, tick, XmidiEventKind.Note,
                    [(byte)(0x90 | (status & 0x0F)), note, velocity], duration));
                delay = 0;
                continue;
            }

            var dataBytes = kind is 0xC0 or 0xD0 ? 1 : 2;
            Require(position + dataBytes <= _events.Length, sourceName, $"a truncated 0x{status:X2} event");
            for (var dataIndex = 0; dataIndex < dataBytes; dataIndex++)
            {
                Require(_events[position + dataIndex] < 0x80, sourceName,
                    $"a 0x{status:X2} event with a status byte in its data");
            }
            events.Add(new XmidiEvent(offset, delay, tick,
                kind == 0xB0 ? XmidiEventKind.Controller : XmidiEventKind.Channel,
                [status, .. _events.AsSpan(position, dataBytes)], 0));
            position += dataBytes;
            delay = 0;
        }

        return events;
    }

    /// <summary>True for a tempo meta: <c>FF 51</c>, whatever its length.</summary>
    internal static bool IsTempoMeta(byte[] bytes)
    {
        return bytes is [0xFF, 0x51, ..];
    }

    /// <summary>A tempo meta's microseconds per quarter, when it is <c>FF 51 03</c> and three bytes.</summary>
    internal static bool TryReadTempo(byte[] bytes, out int microsecondsPerQuarter)
    {
        if (bytes is [0xFF, 0x51, 0x03, var high, var middle, var low])
        {
            microsecondsPerQuarter = (high << 16) | (middle << 8) | low;
            return true;
        }

        microsecondsPerQuarter = 0;
        return false;
    }

    /// <summary>A meta event's payload length, read from the VLQ after its type.</summary>
    internal static int MetaPayloadLength(byte[] meta)
    {
        var value = 0;
        for (var i = 2; i < meta.Length; i++)
        {
            value = (value << 7) | (meta[i] & 0x7F);
            if ((meta[i] & 0x80) == 0)
            {
                break;
            }
        }

        return value;
    }

    /// <summary>
    ///     Encodes a length as MIDI's variable-length quantity; forwards to
    ///     <see cref="StandardMidiWriter.EncodeVariableLength" />, which owns the encoding.
    /// </summary>
    internal static byte[] EncodeVariableLength(int value)
    {
        return StandardMidiWriter.EncodeVariableLength(value);
    }

    /// <summary>
    ///     FOR and NEXT paired in stream order as the driver pairs them: a FOR opens one of four slots (a fifth is
    ///     dropped), a NEXT of 64 or more closes the highest open one, a NEXT below 64 or with none open does nothing.
    /// </summary>
    private static (List<XmidiLoop> Loops, List<XmidiUnpairedController> Unpaired) PairLoops(List<XmidiEvent> events)
    {
        var open = new List<(long Tick, int Count)>();
        var loops = new List<XmidiLoop>();
        var unpaired = new List<XmidiUnpairedController>();
        foreach (var current in events)
        {
            if (current.Kind != XmidiEventKind.Controller)
            {
                continue;
            }

            var controller = current.Bytes[1];
            var value = current.Bytes[2];
            if (controller == ForController)
            {
                if (open.Count == XmidiPlayer.LoopSlots)
                {
                    unpaired.Add(new XmidiUnpairedController(current.Tick, controller, value,
                        XmidiUnpairedReason.ForDropped));
                }
                else
                {
                    open.Add((current.Tick, value));
                }
            }
            else if (controller == NextController)
            {
                if (value < XmidiPlayer.NextJumpThreshold)
                {
                    unpaired.Add(new XmidiUnpairedController(current.Tick, controller, value,
                        XmidiUnpairedReason.NextBelowThreshold));
                }
                else if (open.Count == 0)
                {
                    unpaired.Add(new XmidiUnpairedController(current.Tick, controller, value,
                        XmidiUnpairedReason.NextWithoutFor));
                }
                else
                {
                    var (start, count) = open[^1];
                    open.RemoveAt(open.Count - 1);
                    loops.Add(new XmidiLoop(start, current.Tick, count));
                }
            }
        }

        foreach (var (start, count) in open)
        {
            unpaired.Add(new XmidiUnpairedController(start, ForController, count, XmidiUnpairedReason.ForNeverClosed));
        }

        return (loops, unpaired);
    }

    private static void Require(bool condition, string sourceName, string what)
    {
        if (!condition)
        {
            throw new InvalidDataException($"'{sourceName}' contains {what}.");
        }
    }

    private byte[] ReadMeta(int position, string sourceName, out int next)
    {
        var type = _events[position];
        Require(type < 0x80, sourceName, "a meta type outside the MIDI range");
        var length = ReadVariableLength(position + 1, sourceName, out var afterLength);
        Require(length <= _events.Length - afterLength, sourceName, "a truncated meta payload");
        var payload = _events.AsSpan(afterLength, length).ToArray();
        next = afterLength + length;
        return [type, .. EncodeVariableLength(payload.Length), .. payload];
    }

    private int ReadVariableLength(int position, string sourceName, out int next)
    {
        var value = 0;
        for (var count = 0; count < 4; count++)
        {
            Require(position < _events.Length, sourceName, "an unterminated variable-length quantity");
            var b = _events[position++];
            value = (value << 7) | (b & 0x7F);
            if ((b & 0x80) == 0)
            {
                next = position;
                return value;
            }
        }

        throw new InvalidDataException($"'{sourceName}' contains a variable-length quantity longer than four bytes.");
    }
}

/// <summary>What an XMIDI event is to the driver (see <see cref="XmidiSequence.ReadEvents" />).</summary>
internal enum XmidiEventKind
{
    /// <summary>An 8n or 9n note with a duration, held as <c>9n note velocity</c>.</summary>
    Note,

    /// <summary>A controller, <c>Bn controller value</c>.</summary>
    Controller,

    /// <summary>Any other channel message, as stored.</summary>
    Channel,

    /// <summary>A meta event other than the end of track, <c>FF type length payload</c>.</summary>
    Meta,

    /// <summary>A SysEx, <c>F0</c> or <c>F7</c>, a VLQ length and the payload.</summary>
    SysEx,

    /// <summary>The end of track, <c>FF 2F 00</c>; the walk stops after it.</summary>
    EndOfTrack
}

/// <summary>One event of an XMIDI stream as the driver reads it.</summary>
/// <param name="Offset">Offset of its status byte in the <c>EVNT</c> chunk.</param>
/// <param name="Delay">Ticks between the event before it and this one (each delay byte costs max(value, 1)).</param>
/// <param name="Tick">Its tick in the stored stream: the delays from the stream's start.</param>
/// <param name="Kind">What it is.</param>
/// <param name="Bytes">
///     The event as a standard MIDI file holds it: <c>9n note velocity</c> for a note (an 8n is sent as 9n), a channel
///     message as stored, <c>FF type VLQ payload</c>, or <c>F0</c>/<c>F7</c>, a VLQ length and the payload.
/// </param>
/// <param name="Duration">A note's duration in ticks; 0 for every other event.</param>
internal readonly record struct XmidiEvent(int Offset, long Delay, long Tick, XmidiEventKind Kind, byte[] Bytes, int Duration);

/// <summary>What one XMIDI sequence holds and how the driver loops it (see <see cref="XmidiSequence.Summarize" />).</summary>
/// <param name="NoteCount">Notes; each sounds max(duration, 1) ticks.</param>
/// <param name="Tempos">
///     Tempo metas in stream order: the tick and the microseconds per quarter. The driver keeps them for its beat
///     counter only; none changes the speed.
/// </param>
/// <param name="LengthTicks">Where the stored stream ends: its end of track or last event, or its last release if later.</param>
/// <param name="NotesEndTick">Tick of the last release in the stored stream, where its last note stops; null without notes.</param>
/// <param name="Loops">Every FOR closed by a NEXT of 64 or more, in the order the NEXTs come, at their stored ticks.</param>
/// <param name="UnpairedLoopControllers">FORs and NEXTs that pair with nothing, in stream order, then the FORs never closed.</param>
/// <param name="OnceThroughTicks">Where the default export (<see cref="XmidiLoopExport.Once" />) ends.</param>
/// <param name="OnceThroughStop">Why the default export stops there.</param>
/// <param name="RepeatingLoop">The loop the driver repeats forever, as first played; null when the sequence ends.</param>
internal sealed record XmidiSequenceSummary(
    int NoteCount,
    IReadOnlyList<(long Tick, int MicrosecondsPerQuarter)> Tempos,
    long LengthTicks,
    long? NotesEndTick,
    IReadOnlyList<XmidiLoop> Loops,
    IReadOnlyList<XmidiUnpairedController> UnpairedLoopControllers,
    long OnceThroughTicks,
    XmidiStop OnceThroughStop,
    XmidiLoop? RepeatingLoop)
{
    /// <summary>Seconds at <see cref="LengthTicks" />, at the driver's 120 ticks a second.</summary>
    public double DurationSeconds => XmidiFile.TicksToSeconds(LengthTicks);

    /// <summary>Seconds at <see cref="NotesEndTick" />.</summary>
    public double? NotesEndSeconds => NotesEndTick is { } tick ? XmidiFile.TicksToSeconds(tick) : null;

    /// <summary>Seconds at <see cref="OnceThroughTicks" />.</summary>
    public double OnceThroughSeconds => XmidiFile.TicksToSeconds(OnceThroughTicks);
}

/// <summary>
///     One XMIDI loop: the FOR (CC 116) a NEXT (CC 117, value 64 or more) closes. Every looping XMIDI file of the
///     Arena CD (93 of its 107) holds exactly one, a FOR of count 0, forever.
/// </summary>
/// <param name="StartTick">The FOR's tick: each pass resumes at the event after it.</param>
/// <param name="EndTick">The NEXT's tick, where a pass ends and the driver jumps back.</param>
/// <param name="Count">The FOR's value: the pass count, 0 meaning forever.</param>
internal readonly record struct XmidiLoop(long StartTick, long EndTick, int Count)
{
    /// <summary>Seconds at <see cref="StartTick" />.</summary>
    public double StartSeconds => XmidiFile.TicksToSeconds(StartTick);

    /// <summary>Seconds at <see cref="EndTick" />.</summary>
    public double EndSeconds => XmidiFile.TicksToSeconds(EndTick);
}

/// <summary>A FOR or NEXT the driver pairs with nothing.</summary>
/// <param name="Tick">Its tick in the stored stream.</param>
/// <param name="Controller"><see cref="XmidiSequence.ForController" /> or <see cref="XmidiSequence.NextController" />.</param>
/// <param name="Value">Its value.</param>
/// <param name="Reason">Why it pairs with nothing.</param>
internal readonly record struct XmidiUnpairedController(long Tick, int Controller, int Value, XmidiUnpairedReason Reason);

/// <summary>Why a FOR or NEXT pairs with nothing.</summary>
internal enum XmidiUnpairedReason
{
    /// <summary>A NEXT below 64, which the driver ignores (0x0B8B).</summary>
    NextBelowThreshold,

    /// <summary>A NEXT with no FOR open, which the driver ignores (VILLAGE.XMI's at tick 37).</summary>
    NextWithoutFor,

    /// <summary>A FOR that found all four loop slots taken, which the driver drops.</summary>
    ForDropped,

    /// <summary>A FOR no NEXT closes.</summary>
    ForNeverClosed
}
