using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Audio;

/// <summary>
///     FALL.EXE's HMI player run once straight through over the tracks one driver plays, returning every MIDI
///     message it hands the driver, in the order it hands them. Read from FALL.EXE 1.07 (the 1.0 CD player and its
///     channel tables are identical) and EMULATED: the shipped player, run under unicorn with only DOS, the timer
///     and the driver's far calls replaced, sends exactly these messages for all 131 MIDI.BSA songs and TEST.HMI
///     under every device class (351,399 messages; docs/formats/daggerfall-hmi-20261013.md).
///     <list type="bullet">
///         <item>
///             <b>Driver channels.</b> Driver init (<c>sub_9ec82</c>, 0x9F163 to 0x9F220) builds 16 channel
///             entries from the tables at 0x18BD48 and 0x18BD74: entry i plays channel i, except entry 9, whose
///             channel is -1 and which starts taken (flags 0x8400); every entry's channel volume is 127 and its
///             scaled volume 0 (the table is cleared first). The MT-32 type (A004) has 7 entries and the digital
///             type (A005) a patch path of its own: neither is modelled.
///         </item>
///         <item>
///             <b>Channel groups and claims.</b> Song init groups the tracks sharing a logical channel, leaders in
///             index order, and points every member's state array at the leader's (<c>sub_a7658</c>, 0xA7743).
///             Every track starts muted (0xA7265). CC 105 with a non-zero value (<c>sub_ab7b7</c>): a channel-9
///             track plays on channel 9 through entry 9, unmuted, and nothing is sent; any other track, if still
///             muted, claims the FIRST free entry for its whole group (every member unmuted and moved to that
///             entry's channel), and <c>sub_abc2c</c> sends <c>Bc 79 00</c> and replays the group's state.
///             So a song's channels are renumbered in claim order: 113 of the 131 songs play on channels other than
///             the ones their headers name. CC 105 = 0 (<c>sub_abbd8</c>) mutes the track and frees the entry when
///             its last member lets go; on the drum entry it does nothing. No free entry means channel stealing by
///             priority (<c>sub_a7416</c>): not modelled, refused (15 non-drum groups at most in MIDI.BSA).
///         </item>
///         <item>
///             <b>Muted tracks</b> send nothing: a note is neither sent nor scheduled (0xA78B9), a release falling
///             due is dropped (0xA79E4), other channel events are only stored (SysEx is the exception: always sent).
///         </item>
///         <item>
///             <b>Volume</b> (CC 7, 0xA7B76): <c>t = 127 x v / 127</c> (song volume), <c>t = t x master / 127</c>,
///             <c>t = t x 127 / 127</c> (the entry's channel volume), each division truncating; sent as
///             <c>Bc 07 t</c> and kept as the entry's scaled volume. The engine skips the send only when the entry's
///             channel field is 9, and the drum entry's is -1, so CC 7 IS sent on channel 9 (264 times in MIDI.BSA).
///         </item>
///         <item>
///             <b>Drums</b> (0xA797E): a note on output channel 9 plays at <c>velocity x scaled / 127</c>,
///             truncating, the scaled volume of the last CC 7 any channel-9 track played. It changes 7,777 of the
///             15,279 MIDI.BSA drum velocities at master 127 (rounding would differ on 3,528 more). Assumed: the
///             song is the first the driver plays after its initialization, so the drum entry's scaled volume
///             starts at 0 and the two drum notes 09.HMI and 09FM.HMI play before any channel-9 CC 7 go out at
///             velocity 0; in the game that value is whatever the previous song left.
///         </item>
///         <item>
///             <b>Releases</b>: each note schedules one at T + D + 1; due releases fire at the start of their tick,
///             in the order their notes were scheduled, as a velocity-0 note-on on the track's current channel. When
///             the last track ends (<c>sub_ac0ed</c>), every unmuted track releases its channel's pending notes (an
///             internal CC 108) and its claim; pending notes of muted tracks are never released.
///         </item>
///         <item>
///             <b>Refused</b> (<see cref="NotSupportedException" />), none of them in a shipped song: CC 108 in a
///             stream, whose handler returns without advancing past the event (0xA7B6A), so the track reads its next
///             delta from the event's own bytes and loses sync (emulated); CC 106 and CC 107, which take part in
///             channel stealing; a controller without a state slot, which the engine stores past the state array.
///         </item>
///         <item>
///             <b>Master volume</b>: 127 when the music starts (<c>sub_68a1d</c>, 0x68A78) and until a saved game is
///             loaded. The options slider sets 0 to 127 (<c>sub_43883</c>, clamped at 0x438BF); a new game's
///             options record says 128 (0x509B8) and the save loader applies it (0x7AD97), so after loading a save
///             whose slider was never touched the engine sends data bytes of 128 (2,238 messages over MIDI.BSA),
///             which a standard MIDI file cannot hold: not modelled, the volume is limited to 0 to 127.
///         </item>
///     </list>
/// </summary>
internal sealed class HmiPlayer
{
    /// <summary>The master volume when the music starts (FALL.EXE's music init, 0x68A78).</summary>
    public const int DefaultMasterVolume = 127;

    /// <summary>Every song's volume: song init sets 127 (0xA02DE) and Daggerfall never changes it.</summary>
    public const int SongVolume = 127;

    /// <summary>Every channel entry's volume: driver init sets 127 (0x9F1E3) and Daggerfall never changes it.</summary>
    public const int ChannelVolume = 127;

    /// <summary>The General MIDI drum channel: channel-9 tracks always play on it, through the reserved entry 9.</summary>
    public const int DrumChannel = 9;

    /// <summary>A message key's phase: a release falling due at the start of its tick.</summary>
    public const int ReleasePhase = 0;

    /// <summary>A message key's phase: sent by a track event.</summary>
    public const int TrackPhase = 1;

    /// <summary>A message key's phase: sent when the last track ends.</summary>
    public const int StopPhase = 2;

    private const byte VolumeController = 7;
    private const byte ClaimController = 105;
    private const byte LockController = 106;
    private const byte PriorityController = 107;
    private const byte ReleaseNotesController = 108;
    private const byte ResetAllControllers = 121;
    private const int ProgramSlot = 0x68;
    private const int PitchBendSlot = 0x69;
    private const int PolyAftertouchSlot = 0x6A;
    private const int ChannelPressureSlot = 0x6B;
    private const int ReplayedControllers = 127;
    private const byte NotSet = 0xFF;
    private const int DrumEntry = 9;

    /// <summary>The channel of each driver entry (0x18BD74; the same 16 values for every modelled device type).</summary>
    private static readonly int[] EntryChannels = [0, 1, 2, 3, 4, 5, 6, 7, 8, -1, 10, 11, 12, 13, 14, 15];

    private readonly HmiFile _song;
    private readonly HmiSelection _selection;
    private readonly int _masterVolume;
    private readonly Entry[] _entries;
    private readonly List<Group> _groups = [];
    private readonly List<Voice> _voices = [];
    private readonly List<PendingRelease> _pending = [];
    private readonly List<HmiPlayedMessage> _messages = [];
    private readonly Counts _counts = new();
    private long _scheduleOrder;
    private long _releaseOrder;

    private HmiPlayer(HmiFile song, HmiSelection selection, int masterVolume)
    {
        _song = song;
        _selection = selection;
        _masterVolume = masterVolume;
        _entries = [.. EntryChannels.Select(static channel => new Entry { Channel = channel, Taken = channel < 0 })];
        var groups = new Dictionary<int, Group>();
        foreach (var track in selection.Tracks)
        {
            if (!groups.TryGetValue(track.Channel, out var group))
            {
                group = new Group { State = [.. track.InitialState] };
                groups.Add(track.Channel, group);
                _groups.Add(group);
            }

            var voice = new Voice { Track = track, Group = group };
            group.Members.Add(voice);
            _voices.Add(voice);
        }
    }

    /// <summary>True for the driver types whose channel table and output path this player models: A000 to A00A but A004 and A005.</summary>
    public static bool IsModelledDevice(ushort device)
    {
        return device is >= 0xA000 and <= 0xA00A and not 0xA004 and not 0xA005;
    }

    /// <summary>
    ///     A CC 7 value as the engine scales it (0xA7B76): song volume, then master volume, then channel volume,
    ///     each a multiplication and a truncating division by 127. At master 127 every value is its own.
    /// </summary>
    public static int ScaleVolume(int value, int masterVolume)
    {
        var scaled = SongVolume * value / 127;
        scaled = scaled * masterVolume / 127;
        return scaled * ChannelVolume / 127;
    }

    /// <summary>A drum note's velocity as the engine scales it (0xA797E): velocity x scaled volume / 127, truncating.</summary>
    public static int ScaleVelocity(int velocity, int scaledVolume)
    {
        return velocity * scaledVolume / 127;
    }

    /// <summary>Plays <paramref name="selection" /> straight through at <paramref name="masterVolume" />.</summary>
    /// <exception cref="NotSupportedException">
    ///     The device type is not modelled, a group finds no free channel, a stream holds CC 106 or CC 107 (they
    ///     take part in channel stealing) or CC 108 (the engine loses sync on it), or an event stores into a
    ///     controller without a state slot.
    /// </exception>
    public static HmiPlayback Play(HmiFile song, HmiSelection selection, int masterVolume = DefaultMasterVolume)
    {
        ArgumentNullException.ThrowIfNull(song);
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentOutOfRangeException.ThrowIfNegative(masterVolume);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(masterVolume, 127);
        if (!IsModelledDevice(selection.Device))
        {
            throw new NotSupportedException(
                $"Device 0x{selection.Device:X4}: only the driver types A000 to A00A are modelled, without A004 (MT-32, a 7-channel table) and A005 (digital MIDI).");
        }

        var player = new HmiPlayer(song, selection, masterVolume);
        player.Run();
        return player.Result();
    }

    private void Run()
    {
        var events = new List<(HmiEvent Event, Voice Voice, int Index)>();
        foreach (var voice in _voices)
        {
            for (var i = 0; i < voice.Track.Events.Count; i++)
            {
                events.Add((voice.Track.Events[i], voice, i));
            }
        }

        events.Sort(static (a, b) => (a.Event.Tick, a.Voice.Track.Index, a.Index)
            .CompareTo((b.Event.Tick, b.Voice.Track.Index, b.Index)));
        foreach (var (hmiEvent, voice, index) in events)
        {
            FireReleases(hmiEvent.Tick);
            Dispatch(hmiEvent, voice, index);
        }

        FireReleases(_selection.EndTick);
        Stop();
    }

    private HmiPlayback Result()
    {
        var outputs = new Dictionary<int, int>();
        foreach (var voice in _voices)
        {
            if (voice.FirstOutput is { } output)
            {
                outputs.Add(voice.Track.Index, output);
            }
        }

        return new HmiPlayback
        {
            Messages = _messages,
            OutputChannels = outputs,
            NoteOns = _counts.NoteOns,
            NotesSent = _counts.NotesSent,
            DrumNotes = _counts.DrumNotes,
            DrumVelocitiesChanged = _counts.DrumVelocitiesChanged,
            Claims = _counts.Claims,
            ReplayedMessages = _counts.Replayed,
            Releases = _counts.Releases,
            ReleasesAtStop = _counts.ReleasesAtStop,
            ReleasesNotSent = _counts.ReleasesNotSent,
            MutedEvents = _counts.MutedEvents
        };
    }

    private void Dispatch(HmiEvent hmiEvent, Voice voice, int index)
    {
        switch (hmiEvent.Kind)
        {
            case HmiEventKind.NoteOn:
                PlayNote(hmiEvent, voice, index);
                break;
            case HmiEventKind.Controller:
                PlayController(hmiEvent, voice, index);
                break;
            case HmiEventKind.ProgramChange:
                PlayChannelEvent(hmiEvent, voice, index, [(byte)(0xC0 | voice.Output), hmiEvent.Data1], ProgramSlot,
                    hmiEvent.Data1);
                break;
            case HmiEventKind.PitchBend:
                PlayChannelEvent(hmiEvent, voice, index, [(byte)(0xE0 | voice.Output), hmiEvent.Data1, hmiEvent.Data2],
                    PitchBendSlot, hmiEvent.Data2);
                break;
            case HmiEventKind.PolyAftertouch:
                PlayChannelEvent(hmiEvent, voice, index, [(byte)(0xA0 | voice.Output), hmiEvent.Data1, hmiEvent.Data2],
                    PolyAftertouchSlot, hmiEvent.Data1);
                break;
            case HmiEventKind.ChannelPressure:
                PlayChannelEvent(hmiEvent, voice, index, [(byte)(0xD0 | voice.Output), hmiEvent.Data1],
                    ChannelPressureSlot, hmiEvent.Data1);
                break;
            case HmiEventKind.SysEx:
                // Sent whether or not the track is muted (0xA80D1): the payload, which the converter writes as F7.
                Emit(hmiEvent.Tick, TrackPhase, voice.Track.Index, index, 0, [0xF0, .. hmiEvent.Payload.Span]);
                break;
            case HmiEventKind.EndOfTrack:
                voice.Ended = true;
                break;
            default:
                // FE events send nothing on a straight play: branch points are skipped, every loop counter is 0.
                break;
        }
    }

    private void PlayNote(HmiEvent hmiEvent, Voice voice, int index)
    {
        _counts.NoteOns++;
        if (voice.Muted)
        {
            _counts.MutedEvents++;
            return;
        }

        int velocity = hmiEvent.Data2;
        if (voice.Output == DrumChannel)
        {
            velocity = ScaleVelocity(velocity, EntryOf(voice).Scaled);
            _counts.DrumNotes++;
            if (velocity != hmiEvent.Data2)
            {
                _counts.DrumVelocitiesChanged++;
            }
        }

        _pending.Add(new PendingRelease(hmiEvent.Tick + hmiEvent.Duration + 1, _scheduleOrder++, voice.Output,
            hmiEvent.Data1, voice));
        Emit(hmiEvent.Tick, TrackPhase, voice.Track.Index, index, 0,
            [(byte)(0x90 | voice.Output), hmiEvent.Data1, (byte)velocity]);
        _counts.NotesSent++;
    }

    private void PlayController(HmiEvent hmiEvent, Voice voice, int index)
    {
        var controller = hmiEvent.Data1;
        var value = hmiEvent.Data2;
        switch (controller)
        {
            case ClaimController:
                if (value != 0)
                {
                    Claim(voice, hmiEvent.Tick, index);
                }
                else if (!voice.Muted)
                {
                    ReleaseClaim(voice);
                }

                return;
            case LockController or PriorityController:
                throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                    $"{_song.Name} track {voice.Track.Index} at tick {hmiEvent.Tick}: CC {controller} (channel lock or priority) takes part in the engine's channel stealing, which is not modelled; no shipped song uses it."));
            case ReleaseNotesController:
                throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                    $"{_song.Name} track {voice.Track.Index} at tick {hmiEvent.Tick}: CC 108 releases the channel's notes, but FALL.EXE returns without advancing past it (0xA7B6A), so the track reads its next delta from the event's own bytes and loses sync; no shipped song uses it."));
            case 103 or 104 or 119:
                // 103/104 set the restore masks, which only a branch reads; 119 calls a callback Daggerfall never sets.
                return;
            case VolumeController:
                PlayVolume(hmiEvent, voice, index);
                return;
            default:
                PlayChannelEvent(hmiEvent, voice, index, [(byte)(0xB0 | voice.Output), controller, value], controller,
                    value);
                return;
        }
    }

    private void PlayVolume(HmiEvent hmiEvent, Voice voice, int index)
    {
        if (voice.Muted)
        {
            _counts.MutedEvents++;
            Store(voice, VolumeController, hmiEvent.Data2, hmiEvent);
            return;
        }

        var entry = EntryOf(voice);
        entry.Scaled = ScaleVolume(hmiEvent.Data2, _masterVolume);

        // The engine skips the send when the entry's channel field is 9 (0xA7BF8); the drum entry's is -1.
        if (entry.Channel != DrumChannel)
        {
            Emit(hmiEvent.Tick, TrackPhase, voice.Track.Index, index, 0,
                [(byte)(0xB0 | voice.Output), VolumeController, (byte)entry.Scaled]);
        }

        Store(voice, VolumeController, hmiEvent.Data2, hmiEvent);
    }

    /// <summary>A channel event: sent unless the track is muted, then stored in the group's state slot either way.</summary>
    private void PlayChannelEvent(HmiEvent hmiEvent, Voice voice, int index, byte[] message, int slotController,
        byte stored)
    {
        if (voice.Muted)
        {
            _counts.MutedEvents++;
        }
        else
        {
            Emit(hmiEvent.Tick, TrackPhase, voice.Track.Index, index, 0, message);
        }

        Store(voice, slotController, stored, hmiEvent);
    }

    private void Store(Voice voice, int controller, byte value, HmiEvent hmiEvent)
    {
        var slot = _song.ControllerSlotMap[controller];
        if (slot == NotSet || slot >= voice.Group.State.Length)
        {
            throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                $"{_song.Name} track {voice.Track.Index} at tick {hmiEvent.Tick}: controller slot 0x{controller:X2} is not tracked, and FALL.EXE would store the value past the state array, into the song's own data."));
        }

        voice.Group.State[slot] = value;
    }

    private void Claim(Voice voice, long tick, int index)
    {
        if (voice.Track.Channel == DrumChannel)
        {
            voice.Muted = false;
            voice.Output = DrumChannel;
            voice.Entry = _entries[DrumEntry];
            voice.FirstOutput ??= DrumChannel;
            return;
        }

        if (!voice.Muted)
        {
            return;
        }

        var entry = Array.Find(_entries, static e => !e.Taken) ?? throw new NotSupportedException(
            string.Create(CultureInfo.InvariantCulture,
                $"{_song.Name} track {voice.Track.Index} at tick {tick}: no free output channel, so the engine would steal one by priority, which is not modelled."));
        var group = voice.Group;
        entry.Taken = true;
        entry.Count = group.Members.Count(static m => !m.Ended);
        foreach (var member in group.Members)
        {
            member.Entry = entry;
            member.Muted = false;
            member.Output = entry.Channel;
            member.FirstOutput ??= entry.Channel;
        }

        _counts.Claims++;
        var sub = 0;
        Emit(tick, TrackPhase, voice.Track.Index, index, sub++, [(byte)(0xB0 | entry.Channel), ResetAllControllers, 0]);

        // sub_abc2c's replay: controllers 0 to 126 in order, the k-th tracked one read from slot k.
        var map = _song.ControllerSlotMap;
        var slot = 0;
        for (var controller = 0; controller < ReplayedControllers; controller++)
        {
            if (map[controller] == NotSet)
            {
                continue;
            }

            var value = group.State[slot++];
            if (value == NotSet)
            {
                continue;
            }

            var channel = entry.Channel;
            byte[] message;
            switch (controller)
            {
                case ProgramSlot:
                    message = [(byte)(0xC0 | channel), value];
                    break;
                case PitchBendSlot:
                    message = [(byte)(0xE0 | channel), 0, value];
                    break;
                case PolyAftertouchSlot:
                    message = [(byte)(0xA0 | channel), value, 0];
                    break;
                case ChannelPressureSlot:
                    message = [(byte)(0xD0 | channel), value];
                    break;
                case VolumeController:
                    entry.Scaled = ScaleVolume(value, _masterVolume);
                    message = [(byte)(0xB0 | channel), VolumeController, (byte)entry.Scaled];
                    break;
                default:
                    message = [(byte)(0xB0 | channel), (byte)controller, value];
                    break;
            }

            Emit(tick, TrackPhase, voice.Track.Index, index, sub++, message);
            _counts.Replayed++;
        }
    }

    /// <summary>CC 105 = 0 on an unmuted track (<c>sub_abbd8</c>): nothing on the drum entry, else mute and let go.</summary>
    private static void ReleaseClaim(Voice voice)
    {
        var entry = voice.Entry;
        if (entry is null || entry.Channel < 0)
        {
            return;
        }

        voice.Muted = true;
        entry.Count--;
        if (entry.Count == 0)
        {
            entry.Taken = false;
        }
    }

    private void FireReleases(long tick)
    {
        if (!_pending.Exists(p => p.Due <= tick))
        {
            return;
        }

        var due = _pending.Where(p => p.Due <= tick).OrderBy(static p => p.Due).ThenBy(static p => p.Order).ToList();
        _pending.RemoveAll(p => p.Due <= tick);
        foreach (var release in due)
        {
            _counts.Releases++;
            if (release.Voice.Muted)
            {
                _counts.ReleasesNotSent++;
                continue;
            }

            Emit(release.Due, ReleasePhase, _releaseOrder++, 0, 0,
                [(byte)(0x90 | release.Voice.Output), release.Note, 0]);
        }
    }

    /// <summary>The last track has ended (<c>sub_ac0ed</c>): each unmuted track releases its channel's notes, then its claim.</summary>
    private void Stop()
    {
        foreach (var member in _groups.SelectMany(static g => g.Members))
        {
            if (member.Muted)
            {
                continue;
            }

            foreach (var release in TakePendingOn(member.Output))
            {
                _counts.ReleasesAtStop++;
                Emit(_selection.EndTick, StopPhase, _releaseOrder++, 0, 0, [(byte)(0x90 | member.Output), release.Note, 0]);
            }

            ReleaseClaim(member);
        }

        _counts.Releases += _pending.Count;
        _counts.ReleasesNotSent += _pending.Count;
        _pending.Clear();
    }

    /// <summary>Removes and returns, in schedule order, the pending releases of notes started on <paramref name="channel" /> (the internal CC 108, 0xA7A78).</summary>
    private List<PendingRelease> TakePendingOn(int channel)
    {
        var taken = _pending.Where(p => p.Channel == channel).OrderBy(static p => p.Order).ToList();
        _pending.RemoveAll(p => p.Channel == channel);
        _counts.Releases += taken.Count;
        return taken;
    }

    private static Entry EntryOf(Voice voice)
    {
        return voice.Entry ?? throw new InvalidOperationException("An unmuted track always holds a channel entry.");
    }

    private void Emit(long tick, int phase, long first, long second, long third, byte[] bytes)
    {
        _messages.Add(new HmiPlayedMessage(tick, phase, first, second, third, bytes));
    }

    /// <summary>One driver channel entry.</summary>
    private sealed class Entry
    {
        public required int Channel { get; init; }

        public bool Taken { get; set; }

        public int Count { get; set; }

        public int Scaled { get; set; }
    }

    /// <summary>The tracks sharing a logical channel, with the one state array they share (the leader's).</summary>
    private sealed class Group
    {
        public required byte[] State { get; init; }

        public List<Voice> Members { get; } = [];
    }

    /// <summary>One playing track's run-time state.</summary>
    private sealed class Voice
    {
        public required HmiTrack Track { get; init; }

        public required Group Group { get; init; }

        public bool Muted { get; set; } = true;

        public bool Ended { get; set; }

        public int Output { get; set; }

        public Entry? Entry { get; set; }

        public int? FirstOutput { get; set; }
    }

    private readonly record struct PendingRelease(long Due, long Order, int Channel, byte Note, Voice Voice);

    private sealed class Counts
    {
        public int NoteOns { get; set; }

        public int NotesSent { get; set; }

        public int DrumNotes { get; set; }

        public int DrumVelocitiesChanged { get; set; }

        public int Claims { get; set; }

        public int Replayed { get; set; }

        public int Releases { get; set; }

        public int ReleasesAtStop { get; set; }

        public int ReleasesNotSent { get; set; }

        public int MutedEvents { get; set; }
    }
}

/// <summary>
///     One message the player hands the driver, with the key it sorts by among a converter's items: tick, phase
///     (<see cref="HmiPlayer.ReleasePhase" />, <see cref="HmiPlayer.TrackPhase" />, <see cref="HmiPlayer.StopPhase" />),
///     then (release order, 0, 0) for releases or (track index, event index, order within the event) for track events.
/// </summary>
/// <param name="Tick">When it is sent.</param>
/// <param name="Phase">Release, track event or stop.</param>
/// <param name="First">The release order, or the track index.</param>
/// <param name="Second">0, or the event's index in its track.</param>
/// <param name="Third">0, or the message's place among those its event sends.</param>
/// <param name="Bytes">The message: a channel message, or <c>F0</c> and a SysEx payload.</param>
internal readonly record struct HmiPlayedMessage(long Tick, int Phase, long First, long Second, long Third, byte[] Bytes);

/// <summary>What <see cref="HmiPlayer.Play" /> sent, and what it did not.</summary>
internal sealed class HmiPlayback
{
    /// <summary>Every message, in the order the engine sends them.</summary>
    public required IReadOnlyList<HmiPlayedMessage> Messages { get; init; }

    /// <summary>Each track's first output channel, by track index; a track that never claims one is absent.</summary>
    public required IReadOnlyDictionary<int, int> OutputChannels { get; init; }

    /// <summary>Note-ons played (sent or not).</summary>
    public int NoteOns { get; init; }

    /// <summary>Note-ons sent (the others belonged to muted tracks).</summary>
    public int NotesSent { get; init; }

    /// <summary>Notes sent on channel 9, whose velocity the drum volume scales.</summary>
    public int DrumNotes { get; init; }

    /// <summary>Drum notes whose velocity the scaling changed (7,777 in MIDI.BSA at master 127).</summary>
    public int DrumVelocitiesChanged { get; init; }

    /// <summary>Channel claims, each sending one CC 121 (901 in MIDI.BSA).</summary>
    public int Claims { get; init; }

    /// <summary>Messages replayed from a group's state at a claim (0 in MIDI.BSA, whose state arrays are all 0xFF).</summary>
    public int ReplayedMessages { get; init; }

    /// <summary>Releases that came due or were taken, sent or not; equal to <see cref="NotesSent" /> at the end.</summary>
    public int Releases { get; init; }

    /// <summary>Releases sent when the last track ended (0 in MIDI.BSA).</summary>
    public int ReleasesAtStop { get; init; }

    /// <summary>Releases the engine never sends: their track was muted when they fell due, or at the end (0 in MIDI.BSA).</summary>
    public int ReleasesNotSent { get; init; }

    /// <summary>Channel events of muted tracks, which the engine does not send (0 in MIDI.BSA).</summary>
    public int MutedEvents { get; init; }
}
