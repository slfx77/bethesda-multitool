using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Audio;

/// <summary>
///     FALL.EXE's HMI player over the tracks one driver plays, started from the state the music has when it first
///     starts, with the song's global loop played as an <see cref="HmiLoopExport" /> asks: every MIDI message it hands
///     the driver, in the order it hands them. Read from FALL.EXE 1.07 (the 1.0 CD player and its channel tables are
///     identical). The straight play (<see cref="HmiLoopExport.Stream" />) is EMULATED: the shipped player, run under
///     unicorn with only DOS, the timer and the driver's far calls replaced and every loop counter zeroed, sends
///     exactly its messages for all 131 MIDI.BSA songs and TEST.HMI under every device class (351,399 messages;
///     docs/formats/daggerfall-hmi-20261013.md). A once play is that straight play cut where the engine jumps, message
///     for message its prefix plus the stop's releases; the jumps of a passes play, and a once or passes play up to its
///     stop, are EMULATED as well: FALL.EXE's player, run with its loop counters as stored, sends exactly what this
///     player's Python mirror plays on the 130 looping MIDI.BSA songs, and the stop's releases equal the emulated
///     jump's note cut (the stop routine itself is read; V-JUMP, Loops, below).
///     <list type="bullet">
///         <item>
///             <b>Music start (the Init phase).</b> When its music system starts, FALL.EXE's MIDI driver init
///             (<c>sub_9ec82</c>) sends a driver reset (<c>sub_9f3b4</c>): <c>Bc 7B 00</c>, <c>Bc 07 00</c>,
///             <c>Bc 79 00</c>, channel by channel over the 15 entries that have a channel (all but entry 9), 45
///             messages (emulated, TestOutput/daggerfall-hmi-engine-faithful-20261013/NOTES.txt). Every playback opens
///             with them, at tick 0 in <see cref="InitPhase" />; they change no player state, since the reset goes to
///             the device. A song change sends none, so they set the start state of the first song after the music
///             starts and a later song inherits what its predecessor left: Assumed, <see cref="InitAssumption" /> (the
///             label slice S2's render receipt is to carry; S1 writes no receipt). A .mid leaves them out (owner
///             decision D3, 2026-10-21, C6's reset choice A): they belong to the driver's start-up, not to the song.
///         </item>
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
///             15,279 MIDI.BSA drum velocities straight through at master 127 (rounding would differ on 3,528 more).
///             Assumed, as the Init phase is: the song is the first the driver plays after its initialization, so the
///             drum entry's scaled volume starts at 0 and the two drum notes 09.HMI and 09FM.HMI play before any
///             channel-9 CC 7 go out at velocity 0; in the game that value is whatever the previous song left.
///         </item>
///         <item>
///             <b>Releases</b>: each note schedules one at T + D + 1; due releases fire at the start of their tick,
///             in the order their notes were scheduled, as a velocity-0 note-on on the track's current channel. When
///             the play stops (<c>sub_ac0ed</c>), every unmuted track releases its channel's pending notes (an
///             internal CC 108) and its claim; pending notes of muted tracks are never released.
///         </item>
///         <item>
///             <b>Loops</b> (TestOutput/daggerfall-hmi-re-20261013/REPORT.md:54-65, :102-104, :132; the jump and the
///             tick routine read again for the package's review, TestOutput/music-s1-hmi-loop-20261021). A shipped
///             song's loop is a global one: an FE 14 sets its counter to its reset value 0xFF, the branch point (FE 10)
///             right after it starts the loop, and one FE 15 tests the counter and, while it is not 0, decrements it
///             unless it is 0xFF and jumps every track to its branch point with its id: forever (130 of 131 songs;
///             FOLK3 has no loop). <see cref="HmiLoopMode.Stream" /> plays the stored events straight through and every
///             FE event sends nothing: for the FE 13 and FE 15, which test a counter, that is the engine with every
///             counter at 0 (emulated); an FE 11 or FE 16 tests none and FALL.EXE takes it whatever the counters
///             (0xA8315, 0xA8627: Daggerfall sets no branch callback), so a stream holding one is the stored order, not
///             the engine's (no shipped song holds one). <see cref="HmiLoopMode.Once" /> plays to the FE 15 and stops
///             there: the releases due on its tick have fired, the tracks below its track and its own events before it
///             have played, and the events after it on that tick never play, as in the game; the stop then releases the
///             pending notes on that tick, which is what the jump's CC 108 does (100 notes in 42 MIDI.BSA songs). That
///             stop is the game's own: a music change (<c>sub_697e3</c>) stops the song through <c>sub_a2857</c>
///             (0x6980A), which calls <c>sub_ac0ed</c> (0xA2915). A counter that resets to 1 to 254 also jumps at the
///             first FE 15 (0xA8515 to 0xA858B), so once plays it as a forever loop; one that resets to 0 falls through
///             there, so once plays the song to its end of track. <see cref="HmiLoopMode.Passes" /> plays K passes: at
///             each FE 15 but the last the engine jumps (<c>sub_b1437</c>), and for every track in index order
///             (<c>sub_b1521</c>) it releases the pending notes of the track's channel (an internal CC 108), then
///             replays its branch point's restore pairs (<c>sub_abe82</c>): each value is stored in the group's state
///             array (0xABEF6 to 0xABF17) and sent, 0x68 as a program, 0x69 as a pitch-bend MSB, 0x6B as channel
///             pressure and anything else as a controller, as a claim's replay sends them, except CC 7: it goes out
///             scaled, but with the pair's INDEX in the list as its controller number (0xAC098 loads the pair counter
///             where the claim's replay loads the controller, 0xABE2B; the 1.0 CD build alike, 0xA95C8), so a CC 7
///             first in its list is sent as CC 0. Then every track continues after its branch point. The tick routine
///             (<c>sub_a07f7</c>, 0xA0939 to 0xA09D6) runs the tracks in index order and tests each track's delta
///             before counting it down; the FE 15 returns without reading a delta (0xA858B to 0xA85B3) and
///             <c>sub_b1521</c> reloads every track's (0xB1601 to 0xB1617), so the FE 15's track and the tracks above
///             it resume on the jump's tick, and the tracks below it, which had already run that tick, one tick late
///             (58 songs): pass p plays a track's events at their tick plus (p - 1) loop lengths, plus 1 below the FE
///             15's track. The seam below the FE 15's track is also MEASURED, on capture E's DRO of FMOVER_S (FE 15 in
///             track 7, every looping note in tracks 0 to 6): at passes:5 all 4,445 key-ons before 311 s pair with this
///             play, passes 1 to 4 within 0.5 ms of one fitted clock, where a plain loop puts pass 1 9 ms (a tick) off
///             passes 2 and 3 (the package's receipts/out/loop_fm_dro.txt). That DRO cannot see whether the tracks from
///             the FE 15's up resume on time (FMOVER_S's track 7 plays no note in the loop), the restores (FMOVER_S's
///             repeat the state) or the cut (no note is pending at its FE 15); the emulation below sees all three. The
///             K-th FE 15 ends the play as once does. Four MIDI.BSA tracks restore a program other than the one in
///             force at the jump (GMAGE_3 track 0, RAINING and FM_RAIN track 6, FM_SWIM2 track 3); every other restore
///             repeats the state, and no shipped jump restores CC 7. The jump rules are EMULATED
///             (<see cref="HmiLoopExport.JumpRuleStatus" />; V-JUMP, TestOutput/re-batch-20261022/loop-jump,
///             REPORT-from-journal.md, reproduced by an independent harness in VERDICT-from-journal.json): FALL.EXE
///             1.07's player, run with its loop counters as stored (the 10-13 emulation had zeroed them), sends exactly
///             the messages of this player's Python mirror (TestOutput/music-s1-hmi-loop-20261021,
///             receipts/scripts/hmi_s1_mirror.py; this C# was not run there, and its tests pin it to the mirror) on all
///             130 looping MIDI.BSA songs through three jumps (1,038,095 messages) and through ten, where its passes 3
///             to 10 each repeat pass 2, so a larger K follows; the once, passes:2 and passes:3 plays and the once and
///             passes:2 files match on 130 of 130 (the stop's releases against the jump's note cut), and FOLK3 to its
///             end. Synthetic songs exercise what no shipped jump does (a CC 7 restore under its pair index, a restored
///             value a later claim replays, a drum entry's CC 7 restore, channel pressure and default controllers),
///             besides a restore that changes the state, a note pending across the jump and one track's CC 108 cutting
///             a group member's note, and match through two or three jumps, and through 100 on four of them (LOOPVEC,
///             LOOPCLAIM, LOOPRESTORE and the verifier's LOOPGROUP). Scope: device A001, whose channel table is A000's
///             (twelve songs also on A002, through two jumps), master 127 (LOOPVEC also at 100), a freshly initialized
///             driver (<see cref="InitAssumption" />); the emulation ran no other device type and not master 128 (of a
///             jump's messages only a restored CC 7 reads the master volume, and no shipped jump restores one). Six
///             rival readings (no seam, no cut, no restore, a claim-shaped CC 7, a CC 7 always sent as CC 0, a restore
///             sent but not stored) are each rejected where the data can show them. A jump's CC 108 releases every
///             pending note keyed to the calling track's output channel (0xA7AAD to 0xA7AC9; the verdict's finding 8),
///             another group member's included. The seam rests on the play list staying sorted by track index, a track
///             the jump re-inserts included (<c>sub_a7593</c>, 0xA75C8 to 0xA75DC; the verdict's finding 13). The 1.0
///             CD build's sound code is instruction-identical to 1.07 by masked comparison across 161 functions, the
///             whole jump path included, but was not emulated.
///         </item>
///         <item>
///             <b>Refused</b> (<see cref="NotSupportedException" />), none of them in a shipped song: CC 108 in a
///             stream, whose handler returns without advancing past the event (0xA7B6A), so the track reads its next
///             delta from the event's own bytes and loses sync (emulated); CC 106 and CC 107, which take part in
///             channel stealing; a controller without a state slot, which the engine stores past the state array. In a
///             once or passes play: a global loop whose counter no FE 14 or FE 12 ahead of it sets, and an FE 11, FE
///             13, FE 16 or other FE 15 the play reaches. In a passes play: a counted loop (a reset value other than
///             0xFF), a track without a branch point of the loop's id (the jump would leave it where it is:
///             <c>sub_b1521</c> returns at 0xB1543 when the track has no branch table, at 0xB158A when its table lacks
///             the id) or with one off the loop start's tick, a loop of no length, CC 103 or CC 104 (they change the
///             restore masks a jump reads), a restore of poly aftertouch (<c>sub_abe82</c> reads a second byte for it
///             and the pairs after it one byte late, 0xABFBD), of CC 103, 108 or 119 (sent to the device as plain
///             controllers, 0xAC0B5), of a controller without a state slot, or of a byte of 0x80 or more, and a track
///             muted at a jump (the jump would move it silently: its CC 108 returns at once, 0xA7A7B, and the restore
///             is skipped, 0xB15CE) or ended before it (the jump would put it back in the play list and dispatch
///             CC 105 = 1 to it, 0xB14C9 to 0xB14FE, which claims a channel for it again when it released its own
///             before its end, as every shipped track does; V-JUMP's out/synthetic.txt, section 4, emulates the missing
///             branch point and the ended track). Any play past <see cref="MaximumMessages" /> messages,
///             <see cref="MaximumMessageBytes" /> bytes of them or <see cref="MaximumPlayedEvents" /> events is refused
///             as XMIDI's is, naming the bound and, for passes:K, the most passes that fit; in practice only passes:K
///             of a long song reaches one.
///         </item>
///         <item>
///             <b>Master volume</b>: 127 when the music starts (<c>sub_68a1d</c>, 0x68A78) and until a saved game is
///             loaded. The options slider sets 0 to 127 (<c>sub_43883</c>, clamped at 0x438BF); a new game's
///             options record says 128 (0x509B8) and the save loader applies it (0x7AD97), so after loading a save
///             whose slider was never touched the master volume is 128 (<see cref="LoadedSaveMasterVolume" />;
///             slice S2b, TestOutput/quiet-music-investigation-20261020/DESIGN.md section 3). The player takes 0 to 128
///             and at 128 sends what the engine sends: a CC 7 of 127 scales to 128 and so does a drum note of velocity
///             127 while the drum volume is 128, each a data byte of 0x80 (2,238 messages over MIDI.BSA straight
///             through, 2,236 once through: 1,952 CC 7 and 284 drum notes; no other value reaches 128). A standard
///             MIDI file cannot hold them, so the .mid writer refuses 128 (<see cref="HmiMidiConverter.Convert" />); a
///             General MIDI device drops them (<c>GmDeviceStage</c>), and HMI's FM drivers read 128 as 127.
///         </item>
///     </list>
/// </summary>
internal sealed class HmiPlayer
{
    /// <summary>The master volume when the music starts (FALL.EXE's music init, 0x68A78).</summary>
    public const int DefaultMasterVolume = 127;

    /// <summary>
    ///     The master volume a loaded save applies when its music slider was never moved (a new game's options record,
    ///     0x509B8, applied by the save loader, 0x7AD97): the largest the player takes.
    /// </summary>
    public const int LoadedSaveMasterVolume = 128;

    /// <summary>Every song's volume: song init sets 127 (0xA02DE) and Daggerfall never changes it.</summary>
    public const int SongVolume = 127;

    /// <summary>Every channel entry's volume: driver init sets 127 (0x9F1E3) and Daggerfall never changes it.</summary>
    public const int ChannelVolume = 127;

    /// <summary>The General MIDI drum channel: channel-9 tracks always play on it, through the reserved entry 9.</summary>
    public const int DrumChannel = 9;

    /// <summary>
    ///     A message key's phase: the driver reset the music start sends, at tick 0 before every song message.
    /// </summary>
    public const int InitPhase = -2;

    /// <summary>A message key's phase: a release falling due at the start of its tick.</summary>
    public const int ReleasePhase = 0;

    /// <summary>A message key's phase: sent by a track event (a jump's messages are its FE 15's).</summary>
    public const int TrackPhase = 1;

    /// <summary>
    ///     A message key's phase: sent when the play stops (the last track's end, or the FE 15 that ends the last
    ///     pass).
    /// </summary>
    public const int StopPhase = 2;

    /// <summary>
    ///     The Init phase's messages: <c>Bc 7B 00</c>, <c>Bc 07 00</c> and <c>Bc 79 00</c> on the 15 entries with a
    ///     channel.
    /// </summary>
    public const int InitMessageCount = 45;

    /// <summary>
    ///     What the Init phase (and a fresh drum entry's volume of 0) assumes about the song's place in the game.
    /// </summary>
    public const string InitAssumption =
        "the song is the first the driver plays after the music starts; in the game a later song inherits the previous song's channel state";

    /// <summary>
    ///     A bound on one play's messages (XMIDI's output bound, <see cref="XmidiPlayer.MaximumOutputItems" />).
    /// </summary>
    public const int MaximumMessages = 1_000_000;

    /// <summary>A bound on one play's message bytes (XMIDI's, <see cref="XmidiPlayer.MaximumOutputBytes" />).</summary>
    public const long MaximumMessageBytes = 32L * 1024 * 1024;

    /// <summary>
    ///     A bound on one play's dispatched events (XMIDI's, <see cref="XmidiPlayer.MaximumPlayedEvents" />).
    /// </summary>
    public const int MaximumPlayedEvents = 1_000_000;

    private const byte VolumeController = 7;
    private const byte ClaimController = 105;
    private const byte LockController = 106;
    private const byte PriorityController = 107;
    private const byte ReleaseNotesController = 108;
    private const byte ResetAllControllers = 121;
    private const byte AllNotesOff = 123;
    private const int ProgramSlot = 0x68;
    private const int PitchBendSlot = 0x69;
    private const int PolyAftertouchSlot = 0x6A;
    private const int ChannelPressureSlot = 0x6B;
    private const int ReplayedControllers = 127;
    private const byte NotSet = 0xFF;
    private const int DrumEntry = 9;

    /// <summary>The channel of each driver entry (0x18BD74; the same 16 values for every modelled device type).</summary>
    private static readonly int[] EntryChannels = [0, 1, 2, 3, 4, 5, 6, 7, 8, -1, 10, 11, 12, 13, 14, 15];

    /// <summary>The driver reset's controllers, in the order <c>sub_9f3b4</c> sends them on each channel.</summary>
    private static readonly byte[] InitControllers = [AllNotesOff, VolumeController, ResetAllControllers];

    private readonly HmiFile _song;
    private readonly HmiSelection _selection;
    private readonly int _masterVolume;
    private readonly HmiLoopExport _loop;
    private readonly bool _canJump;
    private readonly Entry[] _entries;
    private readonly List<Group> _groups = [];
    private readonly List<Voice> _voices = [];
    private readonly List<PendingRelease> _pending = [];
    private readonly List<HmiPlayedMessage> _messages = [];
    private readonly List<HmiPlayedEvent> _played = [];
    private readonly Counts _counts = new();
    private long _scheduleOrder;
    private long _releaseOrder;
    private long _messageBytes;
    private long _order;
    private HmiStop _stop;
    private long _endTick;

    /// <summary>
    ///     A passes play's largest pass count whose play stays inside the bounds, as far as the play got.
    /// </summary>
    private int _passesThatFit;

    /// <summary>
    ///     Whether the play stopped at an output bound (<see cref="Bounded" />), not at a refusal of the song.
    /// </summary>
    private bool _bounded;

    private HmiPlayer(HmiFile song, HmiSelection selection, int masterVolume, HmiLoopExport loop)
    {
        _song = song;
        _selection = selection;
        _masterVolume = masterVolume;
        _loop = loop;

        // A passes play of a song with a global loop is the only play that jumps (FOLK3 at passes:K plays to its end).
        _canJump = loop.Mode == HmiLoopMode.Passes && selection.Loop is not null;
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

    /// <summary>
    ///     The FE 14 (or FE 12) that sets the counter the selection's global loop end tests: the event AHEAD OF the
    ///     FE 15 in its own track whose third byte sits at the FE 15's counter offset, so the play has set the counter
    ///     to its reset value before the FE 15 first tests it (130 of 130 shipped loops test their track's FE 14,
    ///     RE13:102). Null without a global loop or without such an event (one only after the FE 15 is not counted:
    ///     the first test would read the byte as stored).
    /// </summary>
    public static HmiEvent? FindLoopCounter(HmiSelection selection)
    {
        ArgumentNullException.ThrowIfNull(selection);

        if (selection.Loop is not { } loop)
        {
            return null;
        }

        var track = selection.Tracks.First(t => t.Index == loop.TrackIndex);
        var loopEnd = track.Events[loop.EventIndex];
        return track.Events.FirstOrDefault(e => e.Kind is HmiEventKind.GlobalLoopStart or HmiEventKind.LoopStart &&
                                                e.Offset - track.Offset + 2 == loopEnd.CounterOffset &&
                                                e.Offset < loopEnd.Offset);
    }

    /// <summary>
    ///     True when the selection's global loop repeats forever as every shipped loop does: its counter
    ///     (<see cref="FindLoopCounter" />) resets to 0xFF, which the FE 15 never decrements.
    /// </summary>
    public static bool RepeatsForever(HmiSelection selection)
    {
        ArgumentNullException.ThrowIfNull(selection);

        return FindLoopCounter(selection) is { InitialCount: NotSet };
    }

    /// <summary>
    ///     Plays <paramref name="selection" /> from the music-start state at <paramref name="masterVolume" /> (0 to
    ///     <see cref="LoadedSaveMasterVolume" />; at 128 the engine's data bytes of 128 go out as it sends them), its
    ///     global loop as <paramref name="loop" /> asks (<see cref="HmiLoopExport.Once" /> when null).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The master volume is outside 0 to 128.</exception>
    /// <exception cref="NotSupportedException">
    ///     The device type is not modelled, a group finds no free channel, a stream holds CC 106 or CC 107 (they
    ///     take part in channel stealing) or CC 108 (the engine loses sync on it), an event stores into a
    ///     controller without a state slot, the loop choice meets what the summary lists as refused, or the play
    ///     passes the output bounds.
    /// </exception>
    public static HmiPlayback Play(HmiFile song, HmiSelection selection, int masterVolume = DefaultMasterVolume,
        HmiLoopExport? loop = null)
    {
        ArgumentNullException.ThrowIfNull(song);
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentOutOfRangeException.ThrowIfNegative(masterVolume);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(masterVolume, LoadedSaveMasterVolume);
        if (!IsModelledDevice(selection.Device))
        {
            throw new NotSupportedException(
                $"Device 0x{selection.Device:X4}: only the driver types A000 to A00A are modelled, without A004 (MT-32, a 7-channel table) and A005 (digital MIDI).");
        }

        var player = new HmiPlayer(song, selection, masterVolume, loop ?? HmiLoopExport.Once);
        player.Run();
        return player.Result();
    }

    /// <summary>
    ///     The most passes of <paramref name="selection" />'s global loop one play can take inside the output
    ///     bounds, up to <see cref="HmiLoopExport.MaximumPasses" />: the count a passes:1000 play keeps of the passes
    ///     whose stop still fits (<see cref="StopFitsHere" />), the number its bound refusal names, or 1,000 when the
    ///     whole play fits. A song without a global loop takes 1 (its count does not apply), and so does one whose
    ///     loop a passes play refuses (its once play is the only one). The Assets pane asks it before an export, so
    ///     the count it exports never meets the bound refusal, which is worded for the CLI.
    /// </summary>
    /// <param name="song">The song.</param>
    /// <param name="selection">The tracks that play.</param>
    /// <param name="masterVolume">The master volume, 0 to 128.</param>
    /// <returns>The count; 0 when not even one pass fits.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The master volume is outside 0 to 128.</exception>
    internal static int MostPasses(HmiFile song, HmiSelection selection, int masterVolume = DefaultMasterVolume)
    {
        ArgumentNullException.ThrowIfNull(song);
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentOutOfRangeException.ThrowIfNegative(masterVolume);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(masterVolume, LoadedSaveMasterVolume);
        if (selection.Loop is null || !IsModelledDevice(selection.Device))
        {
            return 1;
        }

        var player = new HmiPlayer(song, selection, masterVolume, HmiLoopExport.ForPasses(HmiLoopExport.MaximumPasses));
        try
        {
            player.Run();
            return HmiLoopExport.MaximumPasses;
        }
        catch (NotSupportedException) when (player._bounded)
        {
            return player._passesThatFit;
        }
        catch (NotSupportedException)
        {
            return 1;
        }
    }

    private static int CompareEvents((long Tick, Voice Voice, int Index) a, (long Tick, Voice Voice, int Index) b)
    {
        return (a.Tick, a.Voice.Track.Index, a.Index).CompareTo((b.Tick, b.Voice.Track.Index, b.Index));
    }

    private void Run()
    {
        EmitInit();
        var loop = _loop.Mode == HmiLoopMode.Stream ? null : _selection.Loop;
        if (loop is null)
        {
            PlayToTheEnd(null);
            return;
        }

        var loopVoice = PrepareLoop(loop);
        if (FindLoopCounter(_selection) is { InitialCount: 0 })
        {
            // Once, with a counter that resets to 0: the FE 15 finds it at 0 and falls through (0xA8515), so the song
            // runs on to its end of track (a passes play refused the counted loop above).
            PlayToTheEnd(loop);
            return;
        }

        var passStart = 0L;
        var jumpTick = loop.EndTick;
        for (var pass = 1; pass <= _loop.Passes; pass++)
        {
            PlayPass(pass, passStart, jumpTick, loop, loopVoice);
            passStart = jumpTick;
            jumpTick += loop.EndTick - loop.StartTick;
        }
    }

    /// <summary>
    ///     A straight play (a stream, a song without a global loop, or once with a counter that falls through): every
    ///     event of every track, then the stop at the last end of track. <paramref name="fallsThrough" /> names a
    ///     global loop whose FE 15 finds its counter at 0: it plays and sends nothing.
    /// </summary>
    private void PlayToTheEnd(HmiGlobalLoop? fallsThrough)
    {
        var events = new List<(long Tick, Voice Voice, int Index)>();
        foreach (var voice in _voices)
        {
            for (var i = 0; i < voice.Track.Events.Count; i++)
            {
                events.Add((voice.Track.Events[i].Tick, voice, i));
            }
        }

        events.Sort(CompareEvents);
        foreach (var (tick, voice, index) in events)
        {
            FireReleases(tick);
            if (fallsThrough is not null && voice.Track.Index == fallsThrough.TrackIndex &&
                index == fallsThrough.EventIndex)
            {
                BeginEvent(tick, 1, voice, index);
                continue;
            }

            Dispatch(tick, 1, voice, index);
        }

        FireReleases(_selection.EndTick);
        Stop(_selection.EndTick);
        _stop = HmiStop.EndOfTrack;
        _endTick = _selection.EndTick;
    }

    /// <summary>
    ///     Checks that the loop is one this player models (every shipped loop is), and for a passes play finds each
    ///     track's branch point. Returns the voice of the FE 15's track.
    /// </summary>
    private Voice PrepareLoop(HmiGlobalLoop loop)
    {
        var loopVoice = _voices.First(v => v.Track.Index == loop.TrackIndex);
        var counter = FindLoopCounter(_selection) ?? throw new NotSupportedException(string.Create(
            CultureInfo.InvariantCulture,
            $"{_song.Name} track {loop.TrackIndex} at tick {loop.EndTick}: the global loop end tests a counter that no FE 14 or FE 12 ahead of it sets (on all 130 shipped loops the FE 14 does), so its first test would read the byte as stored; that is not modeled, so --loop {_loop} is refused and --loop stream plays the stored stream."));
        if (_loop.Mode != HmiLoopMode.Passes)
        {
            return loopVoice;
        }

        if (counter.InitialCount != NotSet)
        {
            throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                $"{_song.Name} track {loop.TrackIndex} at tick {loop.EndTick}: the global loop's counter resets to {counter.InitialCount}, not to 0xFF (forever, as on all 130 shipped loops): the FE 15 jumps while the counter is not 0 and counts it down (0xA8515 to 0xA8529), so the loop plays {counter.InitialCount + 1} time(s) and the song runs on; a counted loop is not modeled for passes:K, so --loop {_loop} is refused (once and stream play it)."));
        }

        if (loop.EndTick <= loop.StartTick)
        {
            throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                $"{_song.Name} track {loop.TrackIndex}: the global loop from tick {loop.StartTick} to {loop.EndTick} has no length, so the engine would replay it within one tick forever; --loop {_loop} is refused."));
        }

        foreach (var voice in _voices)
        {
            voice.BranchIndex = FindBranchPoint(voice, loop);
        }

        return loopVoice;
    }

    /// <summary>
    ///     The index of the FE 10 the first branch table entry with <paramref name="id" /> names, as the engine's
    ///     branch looks it up (the decoder has checked that every entry lands on an FE 10 with its id); -1 without one.
    /// </summary>
    private static int BranchPointIndex(HmiTrack track, short id)
    {
        foreach (var entry in track.BranchTable)
        {
            if (entry.Id != id)
            {
                continue;
            }

            var target = track.Offset + entry.Offset;
            for (var i = 0; i < track.Events.Count; i++)
            {
                if (track.Events[i].Kind == HmiEventKind.BranchPoint && track.Events[i].Offset == target)
                {
                    return i;
                }
            }
        }

        return -1;
    }

    /// <summary>An FE event a looping play refuses, named for its refusal.</summary>
    private static string DescribeRefusedFe(HmiEventKind kind)
    {
        return kind switch
        {
            HmiEventKind.LocalBranch => "an FE 11 (local branch)",
            HmiEventKind.LoopEnd => "an FE 13 (local loop end)",
            HmiEventKind.GlobalLoopEnd => "an FE 15 other than the global loop end the play stops at",
            _ => "an FE 16 (global branch)"
        };
    }

    /// <summary>
    ///     The index of the branch point a jump sends <paramref name="voice" />'s track to, checked against what is
    ///     modeled. (The loop track's own branch point is the loop start by construction, so it cannot follow the
    ///     FE 15: the loop would have no length, refused before.)
    /// </summary>
    private int FindBranchPoint(Voice voice, HmiGlobalLoop loop)
    {
        var track = voice.Track;
        var index = BranchPointIndex(track, loop.BranchId);
        var where = string.Create(CultureInfo.InvariantCulture, $"{_song.Name} track {track.Index}");
        if (index < 0)
        {
            throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                $"{where} has no branch point 0x{(ushort)loop.BranchId:X4} for the global loop's jump to land on (every shipped track has one): FALL.EXE's jump would leave it where it is (sub_b1521 returns at 0xB1543 for a track with no branch table, at 0xB158A for one whose table lacks the id), which is not modeled; --loop {_loop} is refused."));
        }

        var branchPoint = track.Events[index];
        if (branchPoint.Tick != loop.StartTick)
        {
            throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                $"{where}: its branch point 0x{(ushort)loop.BranchId:X4} at tick {branchPoint.Tick} is not the loop start's (tick {loop.StartTick}), as one id's branch points are in every shipped song (133 of 133); --loop {_loop} is refused."));
        }

        foreach (var (controller, value) in branchPoint.GetRestorePairs())
        {
            if (DescribeUnmodeledRestore(voice, controller, value) is { } reason)
            {
                throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                    $"{where}: its branch point {reason}; no shipped restore does, and --loop {_loop} is refused."));
            }
        }

        return index;
    }

    /// <summary>
    ///     Why a jump's restore pair is not modeled, as <c>sub_abe82</c> reads it, or null for one it sends as
    ///     <see cref="RestoreMessage" /> shapes it.
    /// </summary>
    private string? DescribeUnmodeledRestore(Voice voice, byte controller, byte value)
    {
        return controller switch
        {
            PolyAftertouchSlot =>
                "restores poly aftertouch (slot 0x6A), which FALL.EXE's restore sends as An, the NEXT byte, the value, and then reads every later pair one byte late (0xABFBD to 0xABFE4)",
            103 or ReleaseNotesController or 119 => string.Create(CultureInfo.InvariantCulture,
                $"restores controller {controller}, which FALL.EXE's restore sends to the device as a plain controller (0xAC0B5), not as the player's own CC {controller}"),
            >= 0x80 => string.Create(CultureInfo.InvariantCulture,
                $"restores controller {controller}, a byte of 0x80 or more, which no MIDI data byte can carry"),
            _ when value >= 0x80 => string.Create(CultureInfo.InvariantCulture,
                $"restores controller {controller} to {value}, a byte of 0x80 or more, which no MIDI data byte can carry"),
            _ when !HasStateSlot(voice, controller) => string.Create(CultureInfo.InvariantCulture,
                $"restores controller {controller}, which has no state slot: FALL.EXE's restore would store it past the state array (0xABF17)"),
            _ => null
        };
    }

    /// <summary>
    ///     True when the song tracks <paramref name="controller" /> in a slot of the group's state array.
    /// </summary>
    private bool HasStateSlot(Voice voice, int controller)
    {
        var slot = _song.ControllerSlotMap[controller];
        return slot != NotSet && slot < voice.Group.State.Length;
    }

    /// <summary>
    ///     One pass: the events of every track from where the pass starts (the first pass from the start, a later one
    ///     after each track's branch point, moved by the jumps) up to the FE 15 that ends it, in engine order; then the
    ///     jump, or the stop for the last pass.
    /// </summary>
    private void PlayPass(int pass, long passStart, long jumpTick, HmiGlobalLoop loop, Voice loopVoice)
    {
        foreach (var (tick, voice, index) in PassEvents(pass, passStart, jumpTick, loop))
        {
            FireReleases(tick);
            if (voice != loopVoice || index != loop.EventIndex)
            {
                Dispatch(tick, pass, voice, index);
                continue;
            }

            if (pass < _loop.Passes)
            {
                if (StopFitsHere())
                {
                    _passesThatFit = pass;
                }

                Jump(tick, pass, voice, index);
                return;
            }

            // The global loop end that ends the last pass: the game's own stop when the music changes (sub_697e3 calls
            // sub_a2857 at 0x6980A, which calls sub_ac0ed at 0xA2915), whose releases are the notes the jump's CC 108
            // would cut. This FE 15 and everything after it are left out of the play.
            Stop(tick);
            _stop = HmiStop.GlobalLoopEnd;
            _endTick = tick;
            return;
        }

        throw new InvalidOperationException("Every pass ends at the global loop end.");
    }

    /// <summary>
    ///     The events of one pass in engine order. A later pass plays a track's events after its branch point at their
    ///     tick plus the jump's tick less the loop start, plus one for a track with a lower index than the FE 15's (the
    ///     seam). Only what precedes the FE 15 in engine order plays: on its tick the lower tracks and its own earlier
    ///     events, never a higher track's.
    /// </summary>
    private List<(long Tick, Voice Voice, int Index)> PassEvents(int pass, long passStart, long jumpTick,
        HmiGlobalLoop loop)
    {
        var events = new List<(long Tick, Voice Voice, int Index)>();
        var end = (jumpTick, loop.TrackIndex, loop.EventIndex);
        foreach (var voice in _voices)
        {
            var track = voice.Track;
            var first = pass == 1 ? 0 : voice.BranchIndex + 1;
            var seam = track.Index < loop.TrackIndex ? 1 : 0;
            var offset = pass == 1 ? 0 : passStart - loop.StartTick + seam;
            for (var i = first; i < track.Events.Count; i++)
            {
                var tick = track.Events[i].Tick + offset;
                if ((tick, track.Index, i).CompareTo(end) > 0)
                {
                    break;
                }

                events.Add((tick, voice, i));
            }
        }

        events.Sort(CompareEvents);
        return events;
    }

    /// <summary>
    ///     The global loop end jumps (<c>sub_b1437</c>, <c>sub_b1521</c>, <c>sub_abe82</c>): every track in index order
    ///     releases its channel's pending notes and replays its branch point's restore pairs, each stored in the
    ///     group's state array and then sent, all sent by the FE 15.
    /// </summary>
    private void Jump(long tick, int pass, Voice loopVoice, int index)
    {
        BeginEvent(tick, pass, loopVoice, index);
        _counts.Jumps++;
        var sub = 0;
        foreach (var voice in _voices)
        {
            if (voice.Ended)
            {
                throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                    $"{_song.Name} track {voice.Track.Index}: the jump at tick {tick} meets the track after its end: FALL.EXE's jump would revive it, back into the play list (sub_a7593, 0xA7624) with a CC 105 = 1 dispatched to it (0xB14E7 to 0xB14FE), which claims a channel again for a track that released its own before its end. That is not modeled; no shipped song has one, and --loop {_loop} is refused."));
            }

            if (voice.Muted)
            {
                throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                    $"{_song.Name} track {voice.Track.Index}: the jump at tick {tick} meets the track muted: FALL.EXE's jump would move it to its branch point silently (its CC 108 returns at once, 0xA7A7B, and the restore is skipped, 0xB15CE), which is not modeled; no shipped song has one, and --loop {_loop} is refused."));
            }

            foreach (var release in TakePendingOn(voice.Output))
            {
                _counts.ReleasesAtJumps++;
                Emit(tick, TrackPhase, _order, sub++, [(byte)(0x90 | voice.Output), release.Note, 0]);
            }

            var branchPoint = voice.Track.Events[voice.BranchIndex];
            var pairs = branchPoint.GetRestorePairs();
            for (var pair = 0; pair < pairs.Count; pair++)
            {
                var (controller, value) = pairs[pair];
                Store(voice, controller, value, branchPoint);
                Emit(tick, TrackPhase, _order, sub++,
                    RestoreMessage(EntryOf(voice), voice.Output, controller, value, pair));
                _counts.Restored++;
            }
        }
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
            PlayedEvents = _played,
            OutputChannels = outputs,
            Loop = _loop,
            Stop = _stop,
            EndTick = _endTick,
            InitMessages = _counts.InitMessages,
            Jumps = _counts.Jumps,
            NoteOns = _counts.NoteOns,
            NotesSent = _counts.NotesSent,
            DrumNotes = _counts.DrumNotes,
            DrumVelocitiesChanged = _counts.DrumVelocitiesChanged,
            Claims = _counts.Claims,
            ReplayedMessages = _counts.Replayed,
            Releases = _counts.Releases,
            ReleasesAtStop = _counts.ReleasesAtStop,
            ReleasesAtJumps = _counts.ReleasesAtJumps,
            ReleasesNotSent = _counts.ReleasesNotSent,
            RestoredMessages = _counts.Restored,
            MutedEvents = _counts.MutedEvents
        };
    }

    /// <summary>
    ///     The music start's driver reset (<c>sub_9f3b4</c>): channel by channel, every entry with a channel.
    /// </summary>
    private void EmitInit()
    {
        foreach (var channel in EntryChannels.Where(static c => c >= 0))
        {
            foreach (var controller in InitControllers)
            {
                Emit(0, InitPhase, _counts.InitMessages++, 0, [(byte)(0xB0 | channel), controller, 0]);
            }
        }
    }

    /// <summary>Records the event about to play: its play order keys every message it sends.</summary>
    private void BeginEvent(long tick, int pass, Voice voice, int index)
    {
        if (_played.Count >= MaximumPlayedEvents)
        {
            throw Bounded(string.Create(CultureInfo.InvariantCulture, $"{MaximumPlayedEvents:N0} dispatched events"));
        }

        _order = _played.Count;
        _played.Add(new HmiPlayedEvent(tick, pass, voice.Track.Index, index, voice.Track.Events[index]));
    }

    private void Dispatch(long tick, int pass, Voice voice, int index)
    {
        BeginEvent(tick, pass, voice, index);
        var hmiEvent = voice.Track.Events[index];
        switch (hmiEvent.Kind)
        {
            case HmiEventKind.NoteOn:
                PlayNote(tick, hmiEvent, voice);
                break;
            case HmiEventKind.Controller:
                PlayController(tick, hmiEvent, voice);
                break;
            case HmiEventKind.ProgramChange:
                PlayChannelEvent(tick, hmiEvent, voice, [(byte)(0xC0 | voice.Output), hmiEvent.Data1], ProgramSlot,
                    hmiEvent.Data1);
                break;
            case HmiEventKind.PitchBend:
                PlayChannelEvent(tick, hmiEvent, voice, [(byte)(0xE0 | voice.Output), hmiEvent.Data1, hmiEvent.Data2],
                    PitchBendSlot, hmiEvent.Data2);
                break;
            case HmiEventKind.PolyAftertouch:
                PlayChannelEvent(tick, hmiEvent, voice, [(byte)(0xA0 | voice.Output), hmiEvent.Data1, hmiEvent.Data2],
                    PolyAftertouchSlot, hmiEvent.Data1);
                break;
            case HmiEventKind.ChannelPressure:
                PlayChannelEvent(tick, hmiEvent, voice, [(byte)(0xD0 | voice.Output), hmiEvent.Data1],
                    ChannelPressureSlot, hmiEvent.Data1);
                break;
            case HmiEventKind.SysEx:
                // Sent whether or not the track is muted (0xA80D1): the payload, which the converter writes as F7.
                Emit(tick, TrackPhase, _order, 0, [0xF0, .. hmiEvent.Payload.Span]);
                break;
            case HmiEventKind.EndOfTrack:
                voice.Ended = true;
                break;
            case HmiEventKind.LocalBranch or HmiEventKind.LoopEnd or HmiEventKind.GlobalLoopEnd
                or HmiEventKind.GlobalBranch when _loop.Mode != HmiLoopMode.Stream:
                throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                    $"{_song.Name} track {voice.Track.Index} at tick {hmiEvent.Tick}: the play reaches {DescribeRefusedFe(hmiEvent.Kind)}, whose branch is not modeled (no shipped song reaches one); --loop {_loop} is refused and --loop stream plays the stored stream."));
            default:
                // FE 10, FE 12 and FE 14 send nothing. A stream passes every FE event over as stored: the FE 13 and
                // FE 15 as the engine does with their counters at 0; an FE 11 or FE 16 the engine would take whatever
                // the counters (0xA8315, 0xA8627), which the stream's stored order leaves out (none ships).
                break;
        }
    }

    private void PlayNote(long tick, HmiEvent hmiEvent, Voice voice)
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

        _pending.Add(new PendingRelease(tick + hmiEvent.Duration + 1, _scheduleOrder++, voice.Output, hmiEvent.Data1,
            voice));
        Emit(tick, TrackPhase, _order, 0, [(byte)(0x90 | voice.Output), hmiEvent.Data1, (byte)velocity]);
        _counts.NotesSent++;
    }

    private void PlayController(long tick, HmiEvent hmiEvent, Voice voice)
    {
        var controller = hmiEvent.Data1;
        var value = hmiEvent.Data2;
        switch (controller)
        {
            case ClaimController:
                if (value != 0)
                {
                    Claim(voice, tick);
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
            case 103 or 104 when _canJump:
                throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                    $"{_song.Name} track {voice.Track.Index} at tick {hmiEvent.Tick}: CC {controller} changes the restore masks a jump reads (with a mask bug), which no shipped song does; --loop {_loop} is refused."));
            case 103 or 104 or 119:
                // 103/104 set the restore masks, which only a jump reads (a play that never jumps ignores them); 119
                // calls a callback Daggerfall never sets.
                return;
            case VolumeController:
                PlayVolume(tick, hmiEvent, voice);
                return;
            default:
                PlayChannelEvent(tick, hmiEvent, voice, [(byte)(0xB0 | voice.Output), controller, value], controller,
                    value);
                return;
        }
    }

    private void PlayVolume(long tick, HmiEvent hmiEvent, Voice voice)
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
            Emit(tick, TrackPhase, _order, 0, [(byte)(0xB0 | voice.Output), VolumeController, (byte)entry.Scaled]);
        }

        Store(voice, VolumeController, hmiEvent.Data2, hmiEvent);
    }

    /// <summary>A channel event: sent unless the track is muted, then stored in the group's state slot either way.</summary>
    private void PlayChannelEvent(long tick, HmiEvent hmiEvent, Voice voice, byte[] message, int slotController,
        byte stored)
    {
        if (voice.Muted)
        {
            _counts.MutedEvents++;
        }
        else
        {
            Emit(tick, TrackPhase, _order, 0, message);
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

    private void Claim(Voice voice, long tick)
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
        Emit(tick, TrackPhase, _order, sub++, [(byte)(0xB0 | entry.Channel), ResetAllControllers, 0]);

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

            Emit(tick, TrackPhase, _order, sub++, ReplayMessage(entry, entry.Channel, controller, value));
            _counts.Replayed++;
        }
    }

    /// <summary>
    ///     A replayed state value as a claim sends it (<c>sub_abc2c</c>): 0x68 a program, 0x69 a pitch bend's MSB, 0x6A
    ///     poly aftertouch, 0x6B channel pressure, CC 7 the scaled volume (which becomes the entry's), anything else a
    ///     controller. A jump's restore sends all but CC 7 and 0x6A the same (<see cref="RestoreMessage" />).
    /// </summary>
    private byte[] ReplayMessage(Entry entry, int channel, int controller, byte value)
    {
        switch (controller)
        {
            case ProgramSlot:
                return [(byte)(0xC0 | channel), value];
            case PitchBendSlot:
                return [(byte)(0xE0 | channel), 0, value];
            case PolyAftertouchSlot:
                return [(byte)(0xA0 | channel), value, 0];
            case ChannelPressureSlot:
                return [(byte)(0xD0 | channel), value];
            case VolumeController:
                entry.Scaled = ScaleVolume(value, _masterVolume);
                return [(byte)(0xB0 | channel), VolumeController, (byte)entry.Scaled];
            default:
                return [(byte)(0xB0 | channel), (byte)controller, value];
        }
    }

    /// <summary>
    ///     A jump's restore pair as FALL.EXE's restore sends it (<c>sub_abe82</c>): as a claim's replay
    ///     (<see cref="ReplayMessage" />), except CC 7, which goes out scaled (the entry's scaled volume, as the
    ///     claim's) but with <paramref name="pairIndex" />, the pair's place in the branch point's list, as its
    ///     controller number: 0xAC098 loads the pair counter where the claim's replay loads the controller (0xABE2B),
    ///     in the 1.0 CD build too (0xA95C8). Poly aftertouch never reaches it
    ///     (<see cref="DescribeUnmodeledRestore" />).
    /// </summary>
    private byte[] RestoreMessage(Entry entry, int channel, int controller, byte value, int pairIndex)
    {
        if (controller != VolumeController)
        {
            return ReplayMessage(entry, channel, controller, value);
        }

        entry.Scaled = ScaleVolume(value, _masterVolume);
        return [(byte)(0xB0 | channel), (byte)pairIndex, (byte)entry.Scaled];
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

            Emit(release.Due, ReleasePhase, _releaseOrder++, 0, [(byte)(0x90 | release.Voice.Output), release.Note, 0]);
        }
    }

    /// <summary>
    ///     The play stops at <paramref name="tick" /> (<c>sub_ac0ed</c>: the last track's end, or the music changing at
    ///     the global loop end): each unmuted track releases its channel's notes, then its claim.
    /// </summary>
    private void Stop(long tick)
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
                Emit(tick, StopPhase, _releaseOrder++, 0, [(byte)(0x90 | member.Output), release.Note, 0]);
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

    private void Emit(long tick, int phase, long order, long sub, byte[] bytes)
    {
        _messageBytes += bytes.Length;
        if (_messages.Count >= MaximumMessages)
        {
            throw Bounded(string.Create(CultureInfo.InvariantCulture, $"{MaximumMessages:N0} messages"));
        }

        if (_messageBytes > MaximumMessageBytes)
        {
            throw Bounded(string.Create(CultureInfo.InvariantCulture,
                $"{MaximumMessageBytes / (1024 * 1024)} MiB of message bytes"));
        }

        _messages.Add(new HmiPlayedMessage(tick, phase, order, sub, bytes));
    }

    /// <summary>
    ///     Whether the play would stay inside the bounds if it stopped here, at an FE 15 a passes play jumps from: the
    ///     play so far, plus the stop's 3-byte releases of the notes pending on unmuted tracks' channels. A passes:K
    ///     play is, up to its K-th FE 15, the prefix of any longer one, so this is exact.
    /// </summary>
    private bool StopFitsHere()
    {
        var outputs = _voices.Where(static v => !v.Muted).Select(static v => v.Output).ToHashSet();
        var releases = _pending.Count(p => outputs.Contains(p.Channel));
        return _messages.Count + releases <= MaximumMessages &&
               _messageBytes + (3L * releases) <= MaximumMessageBytes;
    }

    /// <summary>
    ///     The refusal for a play past <paramref name="bound" />; for passes:K, with the most passes that fit
    ///     (<see cref="StopFitsHere" />).
    /// </summary>
    private NotSupportedException Bounded(string bound)
    {
        _bounded = true;
        var text = string.Create(CultureInfo.InvariantCulture,
            $"{_song.Name}: the playback with --loop {_loop} exceeds the bounded output limit of {bound}");
        if (_loop.Mode == HmiLoopMode.Passes)
        {
            text += _passesThatFit > 0
                ? string.Create(CultureInfo.InvariantCulture, $"; --loop passes:{_passesThatFit} is the most that fits")
                : "; not even one pass fits";
        }

        return new NotSupportedException(text + ".");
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

        /// <summary>The index of the branch point a jump sends this track to (a passes play only).</summary>
        public int BranchIndex { get; set; }
    }

    private readonly record struct PendingRelease(long Due, long Order, int Channel, byte Note, Voice Voice);

    private sealed class Counts
    {
        public int InitMessages { get; set; }

        public int Jumps { get; set; }

        public int NoteOns { get; set; }

        public int NotesSent { get; set; }

        public int DrumNotes { get; set; }

        public int DrumVelocitiesChanged { get; set; }

        public int Claims { get; set; }

        public int Replayed { get; set; }

        public int Releases { get; set; }

        public int ReleasesAtStop { get; set; }

        public int ReleasesAtJumps { get; set; }

        public int ReleasesNotSent { get; set; }

        public int Restored { get; set; }

        public int MutedEvents { get; set; }
    }
}

/// <summary>Why an HMI playback stopped.</summary>
internal enum HmiStop
{
    /// <summary>The last track's end of track: a straight play, or a song without a global loop.</summary>
    EndOfTrack,

    /// <summary>The global loop end (FE 15) that ends the last pass the loop choice asks for.</summary>
    GlobalLoopEnd
}

/// <summary>
///     One message the player hands the driver, with the key a converter merges it by: tick, phase
///     (<see cref="HmiPlayer.InitPhase" />, <see cref="HmiPlayer.ReleasePhase" />, <see cref="HmiPlayer.TrackPhase" />,
///     <see cref="HmiPlayer.StopPhase" />), then the order and the place within it.
/// </summary>
/// <param name="Tick">When it is sent.</param>
/// <param name="Phase">Init, release, track event or stop.</param>
/// <param name="Order">
///     A track message's event's play order, its index in <see cref="HmiPlayback.PlayedEvents" />; for an init, release
///     or stop message, its own sequence number in its phase.
/// </param>
/// <param name="Sub">The message's place among those its event sends; 0 otherwise.</param>
/// <param name="Bytes">The message: a channel message, or <c>F0</c> and a SysEx payload.</param>
internal readonly record struct HmiPlayedMessage(long Tick, int Phase, long Order, long Sub, byte[] Bytes);

/// <summary>
///     One event the player dispatched, in play order (a jump's FE 15 included; the FE 15 a play stops at is not).
/// </summary>
/// <param name="Tick">The tick it plays on: its stored tick in the first pass, moved by the jumps after.</param>
/// <param name="Pass">The pass it belongs to, from 1.</param>
/// <param name="TrackIndex">Its track's index.</param>
/// <param name="EventIndex">Its index among the track's events.</param>
/// <param name="Event">The event.</param>
internal readonly record struct HmiPlayedEvent(long Tick, int Pass, int TrackIndex, int EventIndex, HmiEvent Event);

/// <summary>What <see cref="HmiPlayer.Play" /> sent, and what it did not.</summary>
internal sealed class HmiPlayback
{
    /// <summary>Every message, in the order the engine sends them: the Init phase first, then the song.</summary>
    public required IReadOnlyList<HmiPlayedMessage> Messages { get; init; }

    /// <summary>
    ///     The events dispatched, in play order; a track message's <see cref="HmiPlayedMessage.Order" /> indexes it.
    /// </summary>
    public required IReadOnlyList<HmiPlayedEvent> PlayedEvents { get; init; }

    /// <summary>Each track's first output channel, by track index; a track that never claims one is absent.</summary>
    public required IReadOnlyDictionary<int, int> OutputChannels { get; init; }

    /// <summary>The loop choice played.</summary>
    public required HmiLoopExport Loop { get; init; }

    /// <summary>Why the play stopped.</summary>
    public required HmiStop Stop { get; init; }

    /// <summary>
    ///     The tick the play stopped at, where a conversion ends: the last end of track for a straight play or a song
    ///     without a global loop, else the FE 15 that ends the last pass.
    /// </summary>
    public required long EndTick { get; init; }

    /// <summary>
    ///     True when the play stopped at the global loop end: the loop choice applied (false for FOLK3 and for a
    ///     stream).
    /// </summary>
    public bool LoopApplied => Stop == HmiStop.GlobalLoopEnd;

    /// <summary>The Init phase's messages (<see cref="HmiPlayer.InitMessageCount" />).</summary>
    public int InitMessages { get; init; }

    /// <summary>Jumps taken: passes less one when the loop applied, else 0.</summary>
    public int Jumps { get; init; }

    /// <summary>Note-ons played (sent or not).</summary>
    public int NoteOns { get; init; }

    /// <summary>Note-ons sent (the others belonged to muted tracks).</summary>
    public int NotesSent { get; init; }

    /// <summary>Notes sent on channel 9, whose velocity the drum volume scales.</summary>
    public int DrumNotes { get; init; }

    /// <summary>
    ///     Drum notes whose velocity the scaling changed (MIDI.BSA at master 127: 7,777 straight through, 6,991 once).
    /// </summary>
    public int DrumVelocitiesChanged { get; init; }

    /// <summary>Channel claims, each sending one CC 121 (901 in MIDI.BSA).</summary>
    public int Claims { get; init; }

    /// <summary>Messages replayed from a group's state at a claim (0 in MIDI.BSA, whose state arrays are all 0xFF).</summary>
    public int ReplayedMessages { get; init; }

    /// <summary>Releases that came due or were taken, sent or not; equal to <see cref="NotesSent" /> at the end.</summary>
    public int Releases { get; init; }

    /// <summary>
    ///     Releases sent at the stop: none in MIDI.BSA when the last track ends, 100 in 42 songs at the global loop end
    ///     once through (the notes the jump's CC 108 would cut).
    /// </summary>
    public int ReleasesAtStop { get; init; }

    /// <summary>
    ///     Releases a jump sent (its CC 108), before the restores: 100 at MIDI.BSA's 130 jumps at passes:2.
    /// </summary>
    public int ReleasesAtJumps { get; init; }

    /// <summary>Releases the engine never sends: their track was muted when they fell due, or at the end (0 in MIDI.BSA).</summary>
    public int ReleasesNotSent { get; init; }

    /// <summary>
    ///     Restore-pair messages the jumps sent (678 at MIDI.BSA's 130 jumps: 518 programs, 160 pitch bends).
    /// </summary>
    public int RestoredMessages { get; init; }

    /// <summary>Channel events of muted tracks, which the engine does not send (0 in MIDI.BSA).</summary>
    public int MutedEvents { get; init; }
}
