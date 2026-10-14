using System.Globalization;
using System.Text;

namespace BethesdaMultitool.Core.Formats.Audio;

/// <summary>
///     Converts an HMI song (<see cref="HmiFile" />) to a format 0 standard MIDI file whose events stand in the
///     order FALL.EXE plays them (docs/formats/daggerfall-hmi-20261013.md; binding brief section B).
///     <list type="bullet">
///         <item>
///             <b>Tracks:</b> those whose device list names the device (<see cref="HmiFile.DefaultDevice" />,
///             A000, unless asked otherwise). All 1,286 MIDI.BSA tracks qualify; TEST.HMI drops 2 and 11.
///         </item>
///         <item>
///             <b>Timing:</b> division 60 (<see cref="XmidiFile.TicksPerQuarterNote" />) and one tempo of 500,000
///             microseconds per quarter at tick 0 (<c>FF 51 07 A1 20</c>): 120 ticks a second, the song's timer
///             rate, so one HMI tick is one SMF tick. The declared PPQN and tempo map cannot become SMF tempo
///             without breaking that, so they are written as text.
///         </item>
///         <item>
///             <b>Order:</b> one track, every item sorted by a merge key. Header items <c>(0, -1, n)</c>; at each
///             tick, the releases first (the engine counts note-offs down before any track runs), keyed
///             <c>(R, 0, note-on tick, track, event)</c> as the engine appends them to its note-off list; then the
///             track events <c>(T, 1, track, event, sub)</c>, tracks in index order as the engine runs them. Format
///             1 would leave cross-track order at one tick undefined, and it matters: 41 same-tick CC 7 conflicts in
///             34 songs, and the events at the loop end.
///         </item>
///         <item>
///             <b>Notes:</b> the note-on at T, its release at <c>min(T + D + 1, end)</c> as a note-on of velocity
///             0, which is what the engine sends. No retail release is clamped.
///         </item>
///         <item><b>Channel:</b> the track header's logical channel on every channel message.</item>
///         <item>
///             <b>Controllers 103 to 108 and 119</b> are consumed by the engine and never sent, so they become
///             text (<c>HMI CC105=1</c>). The engine's claim of an output channel (CC 105 = 1 on a non-drum
///             group) sends Reset All Controllers, so <c>Bc 79 00</c> is written once per non-drum logical
///             channel, at that channel's first CC 105 = 1 in play order, before its text: 901 on retail.
///         </item>
///         <item>
///             <b>Drums are written as the file has them</b> (owner default): FALL.EXE never sends CC 7 on
///             channel 9 and scales drum velocities by it instead, which changes 7,775 of the 15,279 retail drum
///             velocities at default volumes. A General MIDI player applies the CC 7 itself.
///         </item>
///         <item>
///             <b>FE events</b> become text at their own key. The global loop becomes the markers
///             <c>loopStart</c> (before every track event of its tick) and <c>loopEnd</c> (at the <c>FE 15</c>'s
///             own key, before its text): events at the loop end's tick in lower tracks play before the jump, those
///             in higher tracks never play once looping.
///         </item>
///         <item>
///             <b>SysEx</b> is written as an <c>F7</c> escape with the raw payload, exactly what FALL.EXE hands the
///             driver. No retail file has one, so this is checked against the code only, never against HMIMDRV.
///         </item>
///     </list>
///     <para>
///         The file plays once straight through. Not represented, and stated here: the loops themselves (every
///         retail loop repeats forever), the engine's channel allocation and drum scaling, the one-tick seam
///         where tracks below the FE 15's resume a tick late (58 songs), the note cut at each jump, and three
///         tracks whose branch point restores a program that differs from the one in force at the loop end
///         (RAINING and FM_RAIN track 6, FM_SWIM2 track 3). The restore pairs are kept in the branch point text.
///     </para>
/// </summary>
internal static class HmiMidiConverter
{
    /// <summary>The tempo written at tick 0: 120 ticks a second at division 60.</summary>
    public const int MicrosecondsPerQuarter = 500_000;

    /// <summary>The only timer rate the 1:1 tick mapping holds for (every shipped song declares it).</summary>
    public const int SupportedTimerRateHz = 120;

    /// <summary>The General MIDI drum channel, which the engine never reallocates and sends no CC 121 for.</summary>
    public const int DrumChannel = 9;

    private const int HeaderPhase = -1;
    private const int ReleasePhase = 0;
    private const int TrackPhase = 1;

    /// <summary>Converts <paramref name="song" /> for <paramref name="device" />.</summary>
    /// <exception cref="NotSupportedException">The song's timer rate is not 120 Hz.</exception>
    /// <exception cref="InvalidOperationException">No track names the device.</exception>
    public static HmiMidiConversion Convert(HmiFile song, ushort device = HmiFile.DefaultDevice)
    {
        ArgumentNullException.ThrowIfNull(song);
        if (song.TimerRateHz != SupportedTimerRateHz)
        {
            throw new NotSupportedException(
                $"{song.Name} declares a {song.TimerRateHz} Hz timer; the converter maps one {SupportedTimerRateHz} Hz tick to one SMF tick.");
        }

        var selection = song.Select(device);
        if (selection.Tracks.Count == 0)
        {
            throw new InvalidOperationException(
                $"{song.Name}: no track lists device 0x{device:X4} (its tracks list {DescribeDevices(song)}).");
        }

        var items = new List<(MergeKey Key, byte[] Bytes)>();
        AddHeaderItems(song, selection, items);
        var claims = FindChannelClaims(selection);
        var tally = new Tally();
        foreach (var track in selection.Tracks)
        {
            AddTrackItems(track, selection, claims, items, tally);
        }

        items.Sort(static (a, b) => MergeKey.Compare(a.Key, b.Key));
        var body = StandardMidiWriter.BuildTrackBody(items.Select(static i => (i.Key.Tick, i.Bytes)),
            selection.EndTick);
        return new HmiMidiConversion(
            StandardMidiWriter.WriteFormat0(XmidiFile.TicksPerQuarterNote, body),
            selection,
            tally.NoteOns,
            tally.ClampedReleases,
            tally.ReleasesAfterMute,
            tally.ResetAllControllers);
    }

    /// <summary>The song text (<c>FF 01</c> at tick 0): tag, source name, timer and the declared PPQN, tempo and meter.</summary>
    public static string DescribeSong(HmiFile song)
    {
        ArgumentNullException.ThrowIfNull(song);

        return string.Create(CultureInfo.InvariantCulture,
            $"{song.Tag}; source {song.SourceName ?? "none"}; timer {song.TimerRateHz} Hz; declared PPQN {song.PulsesPerQuarterNote}, tempo {song.DescribeDeclaredTempo()}, meter {song.DescribeDeclaredMeter()}");
    }

    /// <summary>A track's text (<c>FF 01</c> at tick 0): index, channel, devices and the name block when there is one.</summary>
    public static string DescribeTrack(HmiTrack track)
    {
        ArgumentNullException.ThrowIfNull(track);

        var devices = string.Join(" ", track.Devices.Select(static d => d.ToString("X4", CultureInfo.InvariantCulture)));
        return track.Name is null
            ? string.Create(CultureInfo.InvariantCulture, $"HMI track {track.Index}: channel {track.Channel}, devices {devices}")
            : string.Create(CultureInfo.InvariantCulture,
                $"HMI track {track.Index}: channel {track.Channel}, devices {devices}, name '{track.Name}'");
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

    private static void AddHeaderItems(HmiFile song, HmiSelection selection, List<(MergeKey Key, byte[] Bytes)> items)
    {
        var n = 0;
        items.Add((Header(n++), Meta(0x03, song.Name)));
        items.Add((Header(n++), Meta(0x01, DescribeSong(song))));
        items.Add((Header(n++), [
            0xFF, 0x51, 0x03, (byte)((MicrosecondsPerQuarter >> 16) & 0xFF), (byte)((MicrosecondsPerQuarter >> 8) & 0xFF),
            (byte)(MicrosecondsPerQuarter & 0xFF)
        ]));
        foreach (var track in selection.Tracks)
        {
            items.Add((Header(n++), Meta(0x01, DescribeTrack(track))));
        }

        // The loop start sits before every track event of its tick (no retail track has a channel event at that
        // tick ahead of its branch point) and after that tick's releases.
        if (selection.Loop is { } loop)
        {
            items.Add((new MergeKey(loop.StartTick, TrackPhase, -1, 0, 0), Meta(0x06, "loopStart")));
        }
    }

    /// <summary>
    ///     Each non-drum logical channel's first CC 105 = 1 in play order (tick, track, event): where the engine
    ///     claims an output channel for the whole group and sends CC 121.
    /// </summary>
    private static Dictionary<int, (long Tick, int Track, int Event)> FindChannelClaims(HmiSelection selection)
    {
        var claims = new Dictionary<int, (long Tick, int Track, int Event)>();
        foreach (var track in selection.Tracks)
        {
            if (track.Channel == DrumChannel)
            {
                continue;
            }

            for (var i = 0; i < track.Events.Count; i++)
            {
                var candidate = track.Events[i];
                if (candidate.Kind != HmiEventKind.Controller || candidate.Data1 != 105 || candidate.Data2 != 1)
                {
                    continue;
                }

                var key = (candidate.Tick, track.Index, i);
                if (!claims.TryGetValue(track.Channel, out var first) || key.CompareTo(first) < 0)
                {
                    claims[track.Channel] = key;
                }

                // A track's first claim is its earliest.
                break;
            }
        }

        return claims;
    }

    private static void AddTrackItems(HmiTrack track, HmiSelection selection,
        Dictionary<int, (long Tick, int Track, int Event)> claims, List<(MergeKey Key, byte[] Bytes)> items,
        Tally tally)
    {
        var channel = (byte)track.Channel;
        var cc105Events = track.Events
            .Where(static e => e.Kind == HmiEventKind.Controller && e.Data1 == 105)
            .Select(static e => (e.Tick, Value: e.Data2))
            .ToList();
        for (var i = 0; i < track.Events.Count; i++)
        {
            var hmiEvent = track.Events[i];
            var key = new MergeKey(hmiEvent.Tick, TrackPhase, track.Index, i, 0);
            switch (hmiEvent.Kind)
            {
                case HmiEventKind.NoteOn:
                {
                    var due = hmiEvent.Tick + hmiEvent.Duration + 1;
                    var release = Math.Min(due, selection.EndTick);
                    if (due > selection.EndTick)
                    {
                        tally.ClampedReleases++;
                    }

                    if (IsMutedBefore(cc105Events, release))
                    {
                        tally.ReleasesAfterMute++;
                    }

                    items.Add((key, [(byte)(0x90 | channel), hmiEvent.Data1, hmiEvent.Data2]));
                    items.Add((new MergeKey(release, ReleasePhase, hmiEvent.Tick, track.Index, i),
                        [(byte)(0x90 | channel), hmiEvent.Data1, 0]));
                    tally.NoteOns++;
                    break;
                }
                case HmiEventKind.Controller when IsConsumedController(hmiEvent.Data1):
                {
                    var sub = 0;
                    if (hmiEvent.Data1 == 105 && hmiEvent.Data2 == 1 &&
                        claims.TryGetValue(track.Channel, out var claim) && claim == (hmiEvent.Tick, track.Index, i))
                    {
                        items.Add((key, [(byte)(0xB0 | channel), 121, 0]));
                        tally.ResetAllControllers++;
                        sub = 1;
                    }

                    items.Add((key with { Third = sub },
                        Meta(0x01, string.Create(CultureInfo.InvariantCulture, $"HMI CC{hmiEvent.Data1}={hmiEvent.Data2}"))));
                    break;
                }
                case HmiEventKind.Controller:
                    items.Add((key, [(byte)(0xB0 | channel), hmiEvent.Data1, hmiEvent.Data2]));
                    break;
                case HmiEventKind.PolyAftertouch:
                    items.Add((key, [(byte)(0xA0 | channel), hmiEvent.Data1, hmiEvent.Data2]));
                    break;
                case HmiEventKind.ProgramChange:
                    items.Add((key, [(byte)(0xC0 | channel), hmiEvent.Data1]));
                    break;
                case HmiEventKind.ChannelPressure:
                    items.Add((key, [(byte)(0xD0 | channel), hmiEvent.Data1]));
                    break;
                case HmiEventKind.PitchBend:
                    items.Add((key, [(byte)(0xE0 | channel), hmiEvent.Data1, hmiEvent.Data2]));
                    break;
                case HmiEventKind.SysEx:
                    items.Add((key, [
                        0xF7, .. StandardMidiWriter.EncodeVariableLength(hmiEvent.Payload.Length),
                        .. hmiEvent.Payload.Span
                    ]));
                    break;
                case HmiEventKind.EndOfTrack:
                    break;
                default:
                {
                    var sub = 0;
                    if (selection.Loop is { } loop && loop.TrackIndex == track.Index && loop.EventIndex == i)
                    {
                        items.Add((key, Meta(0x06, "loopEnd")));
                        sub = 1;
                    }

                    items.Add((key with { Third = sub }, Meta(0x01, DescribeFeEvent(hmiEvent))));
                    break;
                }
            }
        }
    }

    /// <summary>
    ///     True when the track's last CC 105 before <paramref name="release" />'s tick is 0: the engine has muted the
    ///     track and would not send the release. The releases of a tick fire before its track events.
    /// </summary>
    private static bool IsMutedBefore(List<(long Tick, byte Value)> cc105Events, long release)
    {
        byte? last = null;
        foreach (var (tick, value) in cc105Events)
        {
            if (tick >= release)
            {
                break;
            }

            last = value;
        }

        return last == 0;
    }

    private static MergeKey Header(int n)
    {
        return new MergeKey(0, HeaderPhase, n, 0, 0);
    }

    private static byte[] Meta(byte type, string text)
    {
        var payload = Encoding.Latin1.GetBytes(text);
        return [0xFF, type, .. StandardMidiWriter.EncodeVariableLength(payload.Length), .. payload];
    }

    /// <summary>A merge key, compared field by field: tick, phase (-1 header, 0 release, 1 track event), then three tie-breakers.</summary>
    private readonly record struct MergeKey(long Tick, int Phase, long First, long Second, long Third)
    {
        public static int Compare(MergeKey a, MergeKey b)
        {
            return (a.Tick, a.Phase, a.First, a.Second, a.Third).CompareTo((b.Tick, b.Phase, b.First, b.Second, b.Third));
        }
    }

    private sealed class Tally
    {
        public int NoteOns { get; set; }

        public int ClampedReleases { get; set; }

        public int ReleasesAfterMute { get; set; }

        public int ResetAllControllers { get; set; }
    }
}

/// <summary>One HMI song converted to a standard MIDI file (see <see cref="HmiMidiConverter.Convert" />).</summary>
/// <param name="Bytes">The format 0 file.</param>
/// <param name="Selection">The tracks converted and dropped, the end tick and the global loop.</param>
/// <param name="NoteOns">Note-ons written; each has exactly one release.</param>
/// <param name="ClampedReleases">Releases moved back to the end tick because T + D + 1 lay past it (0 on retail).</param>
/// <param name="ReleasesAfterMute">
///     Releases written although their track's last CC 105 before them was 0, which FALL.EXE would not send
///     (0 on retail).
/// </param>
/// <param name="ResetAllControllers">CC 121 messages written, one per non-drum logical channel (901 on retail).</param>
internal sealed record HmiMidiConversion(
    byte[] Bytes,
    HmiSelection Selection,
    int NoteOns,
    int ClampedReleases,
    int ReleasesAfterMute,
    int ResetAllControllers);
