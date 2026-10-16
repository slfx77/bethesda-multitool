using System.Globalization;
using System.Text;

namespace BethesdaMultitool.Core.Formats.Audio;

/// <summary>
///     The sequencer of Arena's AIL 2 XMIDI driver (GENMIDI.ADV, which the Steam ARENA.BAT loads; all 12 XMIDI drivers
///     on the CD carry the same code) run over one XMIDI stream: every MIDI message it sends, in the order it sends
///     them, with the loop played as an <see cref="XmidiLoopExport" /> asks. Read from the driver by an investigator and
///     an independent verifier, 2026-10-16 (TestOutput/arena-xmidi-loop-re-20261016 and its -verify VERDICT, binding;
///     docs/formats/arena-xmidi-playback-20261016.md); the verifier's predictor of this reading matched the emulated
///     driver message for message on all 67 Arena XMIDI files (337,245 messages) and on 16 synthetic streams.
///     <list type="bullet">
///         <item>
///             <b>Clock.</b> The driver serves the sequence once per call, 120 a second, and one tick is one call:
///             an event at tick t goes out on call t + 1 (the countdown starts at 0). Each delay byte sets the
///             countdown to its value and the serve decrements it before testing it (0x101D, 0x0F60), so a delay byte
///             costs max(value, 1) calls: a run adds up, and a 0x00 byte costs one. Tempo metas (FF 51) only rescale
///             a beat and bar counter the game never reads (0x0DCA..0x0DE3), so they never change the speed.
///         </item>
///         <item>
///             <b>Notes</b> (0x0C2F..0x0CE6). An 8n or a 9n event is a note with a VLQ duration and is sent as 9n. It
///             takes the first free of 32 queue slots (a full queue reuses slot 0, whose note is then never released)
///             and its note-off, 8n note 00, goes out max(duration, 1) calls later. The queue ages before the
///             call's events (0x0FBB..0x101A), so due note-offs go out first, in slot order.
///         </item>
///         <item>
///             <b>Loops.</b> FOR (CC 116) takes the first of four free slots with its value as the pass count, 0
///             meaning forever; a fifth FOR is dropped (0x0B66..0x0B88). NEXT (CC 117) below 64 does nothing: there is
///             no BREAK (0x0B8B). A NEXT of 64 or more takes the highest occupied slot: count 0 jumps; any other count
///             is decremented, jumps while non-zero and frees the slot at zero; with no slot occupied nothing happens
///             (0x0B93..0x0BC5). The jump resumes at the event after the FOR in the same call (0x10C5, 0x1101), so a
///             pass lasts exactly the NEXT's tick minus the FOR's, and events sharing the FOR's tick ahead of it play
///             once.
///         </item>
///         <item>
///             <b>Controllers.</b> 110, 111, 115 and 116 to 119 are the driver's own and never sent (0x0A99..0x0AB7);
///             here they become text, and the effects of 110 (channel lock), 111 (lock protection), 115 (indirect
///             value), 118 (beat and bar reset) and 119 (callback) are not modeled: no Arena file uses one. Every other
///             controller is sent; CC 7 is scaled by the relative volume, which Arena keeps at 100 (unchanged).
///         </item>
///         <item>
///             <b>End of track</b> (0x0D47, 0x0857). FF 2F sends CC 64 = 0 on each channel, in channel order, whose
///             last CC 64 was 64 or more and CC 112 = 0 likewise (the driver's tracked-controller table, built at
///             0x11EC from the list at 0x384), then the sequence is done and never restarts. The driver never sends
///             the note-offs still queued then; a conversion writes them at their due ticks (none in Arena's files).
///         </item>
///     </list>
///     <para>
///         Not sent by the song and so not written: what ACD.EXE sends around it (CC 7 = 127 on every channel and
///         the music volume before the start, the 800 ms fade and the stop when the game changes the music).
///     </para>
/// </summary>
internal sealed class XmidiPlayer
{
    /// <summary>The driver's note queue (0x0C92): 32 slots, first free first.</summary>
    public const int QueueSlots = 32;

    /// <summary>The driver's loop slots (0x0B66): four, so loops nest four deep and a fifth FOR is dropped.</summary>
    public const int LoopSlots = 4;

    /// <summary>The lowest NEXT value that acts (0x0B8B: <c>cmp dl, 40h; jge</c>); a lower one does nothing.</summary>
    public const byte NextJumpThreshold = 64;

    /// <summary>
    ///     A guard on unrolled counted loops: playing more events than this throws <see cref="NotSupportedException" />.
    ///     Every Arena loop is a forever loop, which an export cuts, so no retail file comes near it.
    /// </summary>
    public const int MaximumPlayedEvents = 1_000_000;

    // Output limits include every message and a worst-case four-byte SMF delta per item.
    internal const int MaximumOutputItems = 1_000_000;
    internal const int MaximumOutputBytes = 32 * 1024 * 1024;

    private const byte SustainController = 64;
    private const byte VoiceProtectController = 112;
    private const byte NotSet = 0xFF;
    private const int Channels = 16;

    private readonly IReadOnlyList<XmidiEvent> _events;
    private readonly XmidiLoopExport _export;
    private readonly string _sourceName;
    private readonly bool[] _busy = new bool[QueueSlots];
    private readonly byte[] _queueChannels = new byte[QueueSlots];
    private readonly byte[] _queueNotes = new byte[QueueSlots];
    private readonly long[] _due = new long[QueueSlots];
    private readonly List<LoopSlot> _loops = [];
    private readonly byte[] _sustain = [.. Enumerable.Repeat(NotSet, Channels)];
    private readonly byte[] _voiceProtect = [.. Enumerable.Repeat(NotSet, Channels)];
    private readonly List<XmidiPlayedItem> _items = [];
    private XmidiStop _stop = XmidiStop.StreamEnd;
    private long _stopTick;
    private XmidiLoop? _repeatingLoop;
    private int _arrivals;
    private int _jumps;
    private int _queueOverflows;
    private long _outputBytes;

    private XmidiPlayer(IReadOnlyList<XmidiEvent> events, XmidiLoopExport export, string sourceName)
    {
        _events = events;
        _export = export;
        _sourceName = sourceName;
    }

    /// <summary>
    ///     Plays <paramref name="events" /> (<see cref="XmidiSequence.ReadEvents" />) as the driver does, with the loop
    ///     treated as <paramref name="export" /> asks.
    /// </summary>
    /// <exception cref="NotSupportedException">The counted loops unroll past <see cref="MaximumPlayedEvents" /> events.</exception>
    public static XmidiPlayback Play(IReadOnlyList<XmidiEvent> events, XmidiLoopExport export, string sourceName)
    {
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(export);
        ArgumentNullException.ThrowIfNull(sourceName);

        var player = new XmidiPlayer(events, export, sourceName);
        player.Run();
        return player.Result();
    }

    /// <summary>True for the controllers the driver handles itself and never sends: 110, 111 and 115 to 119.</summary>
    public static bool IsDriverController(int controller)
    {
        return controller is 110 or 111 or (>= 115 and <= 119);
    }

    /// <summary>A meta event as the conversion writes it: <c>FF</c>, the type, a VLQ length and the Latin-1 text.</summary>
    internal static byte[] Meta(byte type, string text)
    {
        var payload = Encoding.Latin1.GetBytes(text);
        return [0xFF, type, .. StandardMidiWriter.EncodeVariableLength(payload.Length), .. payload];
    }

    /// <summary>
    ///     The text a source tempo meta becomes, naming its value: the driver keeps it for its beat counter only, so it
    ///     does not set the converted file's speed.
    /// </summary>
    internal static byte[] TempoText(byte[] tempoMeta)
    {
        return Meta(0x01, XmidiSequence.TryReadTempo(tempoMeta, out var microseconds)
            ? string.Create(CultureInfo.InvariantCulture,
                $"XMIDI tempo {microseconds} microseconds per quarter, not applied")
            : string.Create(CultureInfo.InvariantCulture,
                $"XMIDI tempo meta of {XmidiSequence.MetaPayloadLength(tempoMeta)} bytes, not applied"));
    }

    private void Run()
    {
        long time = 0;
        var index = 0;
        var played = 0;
        while (index < _events.Count)
        {
            var current = _events[index];
            time += current.Delay;
            FireReleases(time);
            played++;
            if (played > MaximumPlayedEvents)
            {
                throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                    $"'{_sourceName}': the counted loops unroll past {MaximumPlayedEvents:N0} events ({_export.Describe()})."));
            }

            _stopTick = time;
            index = Execute(current, index, time);
        }

        FireReleases(long.MaxValue);
    }

    private XmidiPlayback Result()
    {
        var end = _stopTick;
        foreach (var item in _items)
        {
            end = Math.Max(end, item.Tick);
        }

        return new XmidiPlayback
        {
            Items = _items,
            EndTick = end,
            Stop = _stop,
            StopTick = _stopTick,
            RepeatingLoop = _repeatingLoop,
            Jumps = _jumps,
            QueueOverflows = _queueOverflows
        };
    }

    /// <summary>Plays one event at <paramref name="time" /> and returns the index of the next, or the count to stop.</summary>
    private int Execute(XmidiEvent current, int index, long time)
    {
        switch (current.Kind)
        {
            case XmidiEventKind.EndOfTrack:
                SendEndOfTrackResets(time);
                _stop = XmidiStop.EndOfTrack;
                return _events.Count;
            case XmidiEventKind.Note:
                PlayNote(current, time);
                return index + 1;
            case XmidiEventKind.Controller:
                return PlayController(current, index, time);
            case XmidiEventKind.Meta when XmidiSequence.IsTempoMeta(current.Bytes):
                Add(time, TempoText(current.Bytes));
                return index + 1;
            default:
                Add(time, current.Bytes);
                return index + 1;
        }
    }

    private void PlayNote(XmidiEvent note, long time)
    {
        var slot = Array.IndexOf(_busy, false);
        if (slot < 0)
        {
            // A full queue reuses slot 0 without a note-off (0x0C96..0x0C9F): that note is never released.
            slot = 0;
            _queueOverflows++;
        }

        _busy[slot] = true;
        _queueChannels[slot] = (byte)(note.Bytes[0] & 0x0F);
        _queueNotes[slot] = note.Bytes[1];
        _due[slot] = time + Math.Max(note.Duration, 1);
        Add(time, note.Bytes);
    }

    private int PlayController(XmidiEvent current, int index, long time)
    {
        var channel = current.Bytes[0] & 0x0F;
        var controller = current.Bytes[1];
        var value = current.Bytes[2];
        if (_export.Mode == XmidiLoopMode.Stream || !IsDriverController(controller))
        {
            Track(channel, controller, value);
            Add(time, current.Bytes);
            return index + 1;
        }

        if (controller == XmidiSequence.ForController)
        {
            Add(time, ControllerText(controller, value));
            if (_loops.Count < LoopSlots)
            {
                _loops.Add(new LoopSlot { Count = value, Resume = index + 1, StartTick = time, MarkerAt = _items.Count });
            }

            return index + 1;
        }

        if (controller != XmidiSequence.NextController || value < NextJumpThreshold || _loops.Count == 0)
        {
            // Another driver controller, a NEXT below 64 or a NEXT with no loop open: nothing happens.
            Add(time, ControllerText(controller, value));
            return index + 1;
        }

        var loop = _loops[^1];
        if (loop.Count == 0)
        {
            loop.FirstEndTick ??= time;
            _arrivals++;
            if (_arrivals >= _export.Passes)
            {
                // The last pass ends here: this NEXT and everything after it are left out.
                Stop(loop, time);
                return _events.Count;
            }

            Add(time, ControllerText(controller, value));
            _jumps++;
            return loop.Resume;
        }

        Add(time, ControllerText(controller, value));
        loop.Count--;
        if (loop.Count != 0)
        {
            _jumps++;
            return loop.Resume;
        }

        _loops.RemoveAt(_loops.Count - 1);
        return index + 1;
    }

    /// <summary>The repeating loop's last wanted pass ends at <paramref name="time" />; markers when asked for.</summary>
    private void Stop(LoopSlot loop, long time)
    {
        _stop = XmidiStop.Loop;
        _repeatingLoop = new XmidiLoop(loop.StartTick, loop.FirstEndTick ?? time, 0);
        if (_export.Mode != XmidiLoopMode.Markers)
        {
            return;
        }

        // loopStart right after the FOR, so the events sharing its tick ahead of it play once, as in the game.
        var marker = Meta(0x06, "loopStart");
        Reserve(marker);
        _items.Insert(loop.MarkerAt, new XmidiPlayedItem(loop.StartTick, marker));
        Add(time, Meta(0x06, "loopEnd"));
    }

    /// <summary>The last value of the two tracked controllers the end of track resets.</summary>
    private void Track(int channel, byte controller, byte value)
    {
        if (controller == SustainController)
        {
            _sustain[channel] = value;
        }
        else if (controller == VoiceProtectController)
        {
            _voiceProtect[channel] = value;
        }
    }

    private void SendEndOfTrackResets(long time)
    {
        for (var channel = 0; channel < Channels; channel++)
        {
            if (_sustain[channel] is >= 0x40 and <= 0x7F)
            {
                Add(time, [(byte)(0xB0 | channel), SustainController, 0]);
            }

            if (_voiceProtect[channel] is >= 0x40 and <= 0x7F)
            {
                Add(time, [(byte)(0xB0 | channel), VoiceProtectController, 0]);
            }
        }
    }

    /// <summary>Sends every queued note-off due at or before <paramref name="time" />: by due tick, then slot.</summary>
    private void FireReleases(long time)
    {
        while (true)
        {
            var slot = -1;
            for (var i = 0; i < QueueSlots; i++)
            {
                if (_busy[i] && _due[i] <= time && (slot < 0 || _due[i] < _due[slot]))
                {
                    slot = i;
                }
            }

            if (slot < 0)
            {
                return;
            }

            _busy[slot] = false;
            Add(_due[slot], [(byte)(0x80 | _queueChannels[slot]), _queueNotes[slot], XmidiSequence.ReleaseVelocity]);
        }
    }

    private static byte[] ControllerText(byte controller, byte value)
    {
        return Meta(0x01, string.Create(CultureInfo.InvariantCulture, $"XMIDI CC{controller}={value}"));
    }

    private void Add(long tick, byte[] bytes)
    {
        Reserve(bytes);
        _items.Add(new XmidiPlayedItem(tick, bytes));
    }

    private void Reserve(byte[] bytes)
    {
        _outputBytes += bytes.Length + 4L;
        if (_items.Count >= MaximumOutputItems || _outputBytes > MaximumOutputBytes)
        {
            throw new NotSupportedException($"'{_sourceName}': XMIDI playback exceeds the bounded output limit.");
        }
    }

    /// <summary>One open loop: its remaining count, where a jump resumes, when its FOR played and its marker's place.</summary>
    private sealed class LoopSlot
    {
        public required int Count { get; set; }

        public required int Resume { get; init; }

        public required long StartTick { get; init; }

        public required int MarkerAt { get; init; }

        public long? FirstEndTick { get; set; }
    }
}

/// <summary>Why a playback stopped.</summary>
internal enum XmidiStop
{
    /// <summary>The event stream ran out without an end of track.</summary>
    StreamEnd,

    /// <summary>The end of track (FF 2F): the driver marks the sequence done and never restarts it.</summary>
    EndOfTrack,

    /// <summary>The loop that repeats forever reached its NEXT for the last wanted pass.</summary>
    Loop
}

/// <summary>One item of a playback, in play order: a MIDI message the driver sends, or a text or marker meta.</summary>
/// <param name="Tick">The driver tick (one call, 1/120 s) it goes out on.</param>
/// <param name="Bytes">The message or meta event as a standard MIDI file holds it.</param>
internal readonly record struct XmidiPlayedItem(long Tick, byte[] Bytes);

/// <summary>What <see cref="XmidiPlayer.Play" /> played.</summary>
internal sealed class XmidiPlayback
{
    /// <summary>Every item, in play order (ticks never decrease).</summary>
    public required IReadOnlyList<XmidiPlayedItem> Items { get; init; }

    /// <summary>
    ///     Where the converted track ends: the later of <see cref="StopTick" /> and the last item, so a note still
    ///     sounding when the export stops is released at its own time.
    /// </summary>
    public required long EndTick { get; init; }

    /// <summary>Why the playback stopped.</summary>
    public required XmidiStop Stop { get; init; }

    /// <summary>The tick of the last event played: the end of track, the last event, or the NEXT that ends the last pass.</summary>
    public required long StopTick { get; init; }

    /// <summary>
    ///     The loop the driver repeats forever, as first played (its FOR's tick and its NEXT's), when the playback
    ///     stopped at it; null when the sequence ends.
    /// </summary>
    public XmidiLoop? RepeatingLoop { get; init; }

    /// <summary>Jumps taken, those of counted loops included.</summary>
    public int Jumps { get; init; }

    /// <summary>Notes that found the queue full and took slot 0, leaving its note unreleased (0 in Arena's files).</summary>
    public int QueueOverflows { get; init; }

    /// <summary>Seconds at <see cref="EndTick" />.</summary>
    public double EndSeconds => XmidiFile.TicksToSeconds(EndTick);
}
