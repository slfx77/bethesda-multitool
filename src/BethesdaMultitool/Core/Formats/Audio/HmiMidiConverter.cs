using System.Globalization;
using System.Text;

namespace BethesdaMultitool.Core.Formats.Audio;

/// <summary>
///     Converts an HMI song (<see cref="HmiFile" />) to a format 0 standard MIDI file holding exactly the MIDI
///     messages FALL.EXE's player hands the driver, in the order it hands them (<see cref="HmiPlayer" />, read
///     from FALL.EXE 1.07 and checked against the emulated player message for message on all 131 MIDI.BSA songs;
///     docs/formats/daggerfall-hmi-20261013.md). Engine-faithful by owner ruling (2026-10-13).
///     <list type="bullet">
///         <item>
///             <b>Tracks:</b> those a driver of the given type plays (<see cref="HmiTrack.DeviceMatches" />;
///             <see cref="HmiFile.DefaultDevice" />, A000, unless asked otherwise). All 1,286 MIDI.BSA tracks play
///             on every device class; TEST.HMI drops 2 and 11 under A000, A001 or A008.
///         </item>
///         <item>
///             <b>Timing:</b> division 60 (<see cref="XmidiFile.TicksPerQuarterNote" />) and one tempo of 500,000
///             microseconds per quarter at tick 0 (<c>FF 51 07 A1 20</c>): 120 ticks a second, the song's timer
///             rate, so one HMI tick is one SMF tick. The declared PPQN and tempo map cannot become SMF tempo
///             without breaking that, so they are written as text.
///         </item>
///         <item>
///             <b>Messages:</b> the player's, which differ from the file's events in three ways on retail data:
///             every channel group plays on the output channel it claims in play order (113 of 131 songs move),
///             each claim sends CC 121 (901), and drum velocities are scaled by the drum channel's volume (7,777 of
///             15,279 change straight through, two to 0). CC 7 is sent on channel 9 as on every channel. The player's
///             Init phase, the driver reset the music start sends, is not written (owner decision D3, 2026-10-21, C6's
///             reset choice A): it belongs to the driver's start-up, not to the song.
///         </item>
///         <item>
///             <b>Order:</b> one track, every item sorted by a merge key: header items <c>(0, -1, n)</c>; at each
///             tick the releases (the engine counts note-offs down before any track runs), then the track events in
///             play order (track index order within a tick; a jump's messages are its FE 15's), then what the engine
///             sends when the play stops. Format 1 would leave the order of one tick's events across tracks undefined,
///             and it matters.
///         </item>
///         <item>
///             <b>Text:</b> controllers 103 to 108 and 119, which the engine consumes, become text
///             (<c>HMI CC105=1</c>) after whatever their event sent; so do the <c>FE</c> events that play. In a
///             stream the global loop becomes the markers <c>loopStart</c> (before every track event of its tick) and
///             <c>loopEnd</c> (at the <c>FE 15</c>'s own key): events at the loop end's tick in lower tracks play
///             before the jump, those in higher tracks never play once looping. Each track's text names its output
///             channel.
///         </item>
///         <item>
///             <b>SysEx</b> is written as an <c>F7</c> escape with the raw payload, exactly what FALL.EXE hands the
///             driver. No retail file has one, so this is checked against the code only, never against HMIMDRV.
///         </item>
///     </list>
///     <para>
///         <b>Loop</b> (<see cref="HmiLoopExport" />, <c>audio decode --loop</c>; owner decisions D2 and D3,
///         2026-10-21: the .mid once through, C6's choice B). By default (<see cref="HmiLoopExport.Once" />) the file
///         holds what the game plays of a looping song: the intro and one pass, to the global loop end, where it ends
///         after the stop's releases of the notes still sounding (the notes the jump's CC 108 cuts, 100 in 42 MIDI.BSA
///         songs). The tail after the loop end, which a looping song never reaches (OVERSNOW's three minutes of bells
///         after tick 9,849, SUNNYDAY's last 1,193,521 ticks after tick 5,789, every track's tail note), is not
///         written, and neither is the <c>FE 15</c> nor anything after it. <see cref="HmiLoopMode.Passes" /> writes the
///         intro and K passes with the engine's jumps between them: the note cut, the restore pairs and the one-tick
///         seam of the tracks below the <c>FE 15</c>'s, read from FALL.EXE and verified against FALL.EXE 1.07's player
///         by emulation (V-JUMP, TestOutput/re-batch-20261022/loop-jump: the once and passes:2 files of this
///         converter's Python mirror, receipts/scripts/hmi_s1_mirror.py in TestOutput/music-s1-hmi-loop-20261021, carry
///         the emulated player's channel messages and end tick on all 130 looping MIDI.BSA songs, and the tests pin the
///         C# to that mirror), which the song text says. <see cref="HmiLoopExport.Stream" /> writes the stored events
///         straight through, every FE event passed over (the engine's play with its loop counters at 0 for the FE 13
///         and FE 15 that test one), with the markers: byte for byte the file this converter wrote before the loop
///         choice existed. A song without a global loop (FOLK3, TEST.HMI) plays to its end in every mode. The song text
///         names the loop choice when it applied ("loop: once through", or "loop: 3 passes, jump rules verified against
///         FALL.EXE 1.07 by emulation"); a stream and the file of a song without a loop carry none.
///     </para>
/// </summary>
internal static class HmiMidiConverter
{
    /// <summary>The tempo written at tick 0: 120 ticks a second at division 60.</summary>
    public const int MicrosecondsPerQuarter = 500_000;

    /// <summary>The only timer rate the 1:1 tick mapping holds for (every shipped song declares it).</summary>
    public const int SupportedTimerRateHz = 120;

    private const int HeaderPhase = -1;

    /// <summary>An event's text sorts after every message the event sent.</summary>
    private const long TextOrder = long.MaxValue;

    /// <summary>
    ///     Converts <paramref name="song" /> for a driver of type <paramref name="device" />, its global loop as
    ///     <paramref name="loop" /> asks (<see cref="HmiLoopExport.Once" /> when null).
    /// </summary>
    /// <exception cref="NotSupportedException">
    ///     The song's timer rate is not 120 Hz, or the player refuses (see <see cref="HmiPlayer.Play" />).
    /// </exception>
    /// <exception cref="InvalidOperationException">No track plays on the device.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="masterVolume" /> is outside 0 to 127: at 128 (<see cref="HmiPlayer.LoadedSaveMasterVolume" />)
    ///     the engine sends data bytes of 128, which a standard MIDI file cannot hold.
    /// </exception>
    public static HmiMidiConversion Convert(HmiFile song, ushort device = HmiFile.DefaultDevice,
        int masterVolume = HmiPlayer.DefaultMasterVolume, HmiLoopExport? loop = null)
    {
        ArgumentNullException.ThrowIfNull(song);
        ArgumentOutOfRangeException.ThrowIfNegative(masterVolume);
        if (masterVolume > HmiPlayer.DefaultMasterVolume)
        {
            throw new ArgumentOutOfRangeException(nameof(masterVolume), masterVolume,
                "A standard MIDI file cannot hold the data bytes of 128 the engine sends at master volume 128; a General MIDI render plays it (its device stage drops them, as the game's device does).");
        }

        if (song.TimerRateHz != SupportedTimerRateHz)
        {
            throw new NotSupportedException(
                $"{song.Name} declares a {song.TimerRateHz} Hz timer; the converter maps one {SupportedTimerRateHz} Hz tick to one SMF tick.");
        }

        var selection = song.Select(device);
        if (selection.Tracks.Count == 0)
        {
            throw new InvalidOperationException(
                $"{song.Name}: no track plays on device 0x{device:X4} (its tracks list {DescribeDevices(song)}).");
        }

        var playback = HmiPlayer.Play(song, selection, masterVolume, loop ?? HmiLoopExport.Once);
        var items = new List<(MergeKey Key, byte[] Bytes)>();
        AddHeaderItems(song, selection, playback, masterVolume, items);

        // The Init phase is the music start's driver reset, not the song (C6's reset choice A, D3): not written.
        foreach (var message in playback.Messages.Where(static m => m.Phase != HmiPlayer.InitPhase))
        {
            items.Add((new MergeKey(message.Tick, message.Phase, message.Order, message.Sub), Encode(message.Bytes)));
        }

        AddTextItems(selection, playback, items);
        items.Sort(static (a, b) => MergeKey.Compare(a.Key, b.Key));
        var body = StandardMidiWriter.BuildTrackBody(items.Select(static i => (i.Key.Tick, i.Bytes)),
            playback.EndTick);
        return new HmiMidiConversion(StandardMidiWriter.WriteFormat0(XmidiFile.TicksPerQuarterNote, body), selection,
            playback);
    }

    /// <summary>
    ///     The song text (<c>FF 01</c> at tick 0): tag, source name, timer, the declared PPQN, tempo and meter, the
    ///     master volume the conversion plays at, and the loop choice when it applied (<paramref name="loopApplied" />;
    ///     null for a stream and for a song without a global loop, whose text names none).
    /// </summary>
    public static string DescribeSong(HmiFile song, int masterVolume = HmiPlayer.DefaultMasterVolume,
        HmiLoopExport? loopApplied = null)
    {
        ArgumentNullException.ThrowIfNull(song);

        var text = string.Create(CultureInfo.InvariantCulture,
            $"{song.Tag}; source {song.SourceName ?? "none"}; timer {song.TimerRateHz} Hz; declared PPQN {song.PulsesPerQuarterNote}, tempo {song.DescribeDeclaredTempo()}, meter {song.DescribeDeclaredMeter()}; master volume {masterVolume}");
        return loopApplied is null ? text : string.Join("; ", text, loopApplied.DescribeApplied());
    }

    /// <summary>
    ///     A track's text (<c>FF 01</c> at tick 0): index, logical channel, the output channel it plays on (null when
    ///     it never claims one), devices and the name block when there is one.
    /// </summary>
    public static string DescribeTrack(HmiTrack track, int? outputChannel)
    {
        ArgumentNullException.ThrowIfNull(track);

        var culture = CultureInfo.InvariantCulture;
        var devices = string.Join(" ", track.Devices.Select(static d => d.ToString("X4", CultureInfo.InvariantCulture)));
        var output = outputChannel is { } channel
            ? string.Create(culture, $"output channel {channel}")
            : "never claims an output channel";
        var text = string.Create(culture, $"HMI track {track.Index}: channel {track.Channel}, {output}, devices {devices}");
        return track.Name is null ? text : string.Create(culture, $"{text}, name '{track.Name}'");
    }

    /// <summary>The text an <c>FE</c> event becomes.</summary>
    public static string DescribeFeEvent(HmiEvent hmiEvent)
    {
        ArgumentNullException.ThrowIfNull(hmiEvent);

        var culture = CultureInfo.InvariantCulture;
        var id = ((ushort)hmiEvent.BranchId).ToString("X4", culture);
        return hmiEvent.Kind switch
        {
            HmiEventKind.BranchPoint => string.Create(culture,
                $"HMI branch point 0x{id}, restore [{DescribeRestore(hmiEvent)}], beat position {hmiEvent.BeatPosition}"),
            HmiEventKind.LocalBranch => string.Create(culture, $"HMI local branch 0x{id} to offset 0x{hmiEvent.Target:X}"),
            HmiEventKind.LoopStart => DescribeLoopStart("loop start", hmiEvent),
            HmiEventKind.GlobalLoopStart => DescribeLoopStart("global loop start", hmiEvent),
            HmiEventKind.LoopEnd => string.Create(culture,
                $"HMI loop end to branch 0x{id}, target 0x{hmiEvent.Target:X}, counter at 0x{hmiEvent.CounterOffset:X}"),
            HmiEventKind.GlobalLoopEnd => string.Create(culture,
                $"HMI global loop end to branch 0x{id}, counter at 0x{hmiEvent.CounterOffset:X}"),
            HmiEventKind.GlobalBranch => string.Create(culture, $"HMI global branch to 0x{id}"),
            _ => throw new ArgumentException($"{hmiEvent.Kind} is not an FE event.", nameof(hmiEvent))
        };
    }

    /// <summary>True for the controllers the engine consumes and never sends: 103 to 108 and 119.</summary>
    public static bool IsConsumedController(int controller)
    {
        return controller is >= 103 and <= 108 or 119;
    }

    private static string DescribeLoopStart(string what, HmiEvent hmiEvent)
    {
        var forever = hmiEvent.InitialCount == 0xFF ? " (forever)" : string.Empty;
        return string.Create(CultureInfo.InvariantCulture,
            $"HMI {what}, counter {hmiEvent.Counter}, reset value {hmiEvent.InitialCount}{forever}");
    }

    /// <summary>A branch point's restore pairs by name: 0x68 program, 0x69 bend MSB, 0x6A poly aftertouch, 0x6B channel pressure.</summary>
    private static string DescribeRestore(HmiEvent branchPoint)
    {
        var culture = CultureInfo.InvariantCulture;
        var parts = new List<string>();
        foreach (var (controller, value) in branchPoint.GetRestorePairs())
        {
            parts.Add(controller switch
            {
                0x68 => string.Create(culture, $"program {value}"),
                0x69 => string.Create(culture, $"bend MSB {value}"),
                0x6A => string.Create(culture, $"poly aftertouch {value}"),
                0x6B => string.Create(culture, $"channel pressure {value}"),
                _ => string.Create(culture, $"CC{controller}={value}")
            });
        }

        var payload = branchPoint.Payload.Span;
        if (payload.Length % 2 == 1)
        {
            parts.Add(string.Create(culture, $"unpaired 0x{payload[^1]:X2}"));
        }

        return string.Join(", ", parts);
    }

    private static string DescribeDevices(HmiFile song)
    {
        return string.Join(", ", song.Tracks.SelectMany(static t => t.Devices).Distinct().Order()
            .Select(static d => d.ToString("X4", CultureInfo.InvariantCulture)));
    }

    /// <summary>A player message as it is written: channel messages as they are, a SysEx as an <c>F7</c> escape.</summary>
    private static byte[] Encode(byte[] message)
    {
        return message[0] == 0xF0
            ? [0xF7, .. StandardMidiWriter.EncodeVariableLength(message.Length - 1), .. message.AsSpan(1)]
            : message;
    }

    private static void AddHeaderItems(HmiFile song, HmiSelection selection, HmiPlayback playback, int masterVolume,
        List<(MergeKey Key, byte[] Bytes)> items)
    {
        var n = 0;
        items.Add((Header(n++), Meta(0x03, song.Name)));
        var loopApplied = playback.LoopApplied ? playback.Loop : null;
        items.Add((Header(n++), Meta(0x01, DescribeSong(song, masterVolume, loopApplied))));
        items.Add((Header(n++), [
            0xFF, 0x51, 0x03, (byte)((MicrosecondsPerQuarter >> 16) & 0xFF), (byte)((MicrosecondsPerQuarter >> 8) & 0xFF),
            (byte)(MicrosecondsPerQuarter & 0xFF)
        ]));
        foreach (var track in selection.Tracks)
        {
            int? output = playback.OutputChannels.TryGetValue(track.Index, out var channel) ? channel : null;
            items.Add((Header(n++), Meta(0x01, DescribeTrack(track, output))));
        }

        // A stream's loop start sits before every track event of its tick (no retail track has a channel event at
        // that tick ahead of its branch point) and after that tick's releases.
        if (playback.Loop.Mode == HmiLoopMode.Stream && selection.Loop is { } loop)
        {
            items.Add((new MergeKey(loop.StartTick, HmiPlayer.TrackPhase, -1, 0), Meta(0x06, "loopStart")));
        }
    }

    /// <summary>
    ///     The text items of the events that played, at their play keys: consumed controllers and FE events, and a
    ///     stream's loopEnd marker.
    /// </summary>
    private static void AddTextItems(HmiSelection selection, HmiPlayback playback,
        List<(MergeKey Key, byte[] Bytes)> items)
    {
        var markedLoop = playback.Loop.Mode == HmiLoopMode.Stream ? selection.Loop : null;
        for (var order = 0; order < playback.PlayedEvents.Count; order++)
        {
            var played = playback.PlayedEvents[order];
            var hmiEvent = played.Event;
            var key = new MergeKey(played.Tick, HmiPlayer.TrackPhase, order, TextOrder);
            switch (hmiEvent.Kind)
            {
                case HmiEventKind.Controller when IsConsumedController(hmiEvent.Data1):
                    items.Add((key, Meta(0x01,
                        string.Create(CultureInfo.InvariantCulture, $"HMI CC{hmiEvent.Data1}={hmiEvent.Data2}"))));
                    break;
                case HmiEventKind.BranchPoint or HmiEventKind.LocalBranch or HmiEventKind.LoopStart
                    or HmiEventKind.LoopEnd or HmiEventKind.GlobalLoopStart or HmiEventKind.GlobalLoopEnd
                    or HmiEventKind.GlobalBranch:
                    if (markedLoop is { } loop && loop.TrackIndex == played.TrackIndex &&
                        loop.EventIndex == played.EventIndex)
                    {
                        items.Add((key with { Second = 0 }, Meta(0x06, "loopEnd")));
                    }

                    items.Add((key, Meta(0x01, DescribeFeEvent(hmiEvent))));
                    break;
                default:
                    break;
            }
        }
    }

    private static MergeKey Header(int n)
    {
        return new MergeKey(0, HeaderPhase, n, 0);
    }

    private static byte[] Meta(byte type, string text)
    {
        var payload = Encoding.Latin1.GetBytes(text);
        return [0xFF, type, .. StandardMidiWriter.EncodeVariableLength(payload.Length), .. payload];
    }

    /// <summary>
    ///     A merge key, compared field by field: tick, phase (-1 header, then <see cref="HmiPlayer.ReleasePhase" />,
    ///     <see cref="HmiPlayer.TrackPhase" />, <see cref="HmiPlayer.StopPhase" />), then the order (a header item's
    ///     place, a release's sequence number, a track item's event's play order) and the place within it.
    /// </summary>
    private readonly record struct MergeKey(long Tick, int Phase, long First, long Second)
    {
        public static int Compare(MergeKey a, MergeKey b)
        {
            return (a.Tick, a.Phase, a.First, a.Second).CompareTo((b.Tick, b.Phase, b.First, b.Second));
        }
    }
}

/// <summary>One HMI song converted to a standard MIDI file (see <see cref="HmiMidiConverter.Convert" />).</summary>
/// <param name="Bytes">The format 0 file.</param>
/// <param name="Selection">The tracks converted and dropped, the end tick and the global loop.</param>
/// <param name="Playback">What the engine sent, its output channels, its counts and where it stopped.</param>
internal sealed record HmiMidiConversion(byte[] Bytes, HmiSelection Selection, HmiPlayback Playback);
