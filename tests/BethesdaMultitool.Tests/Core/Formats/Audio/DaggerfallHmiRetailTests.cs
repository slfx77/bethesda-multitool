using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Audio;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Audio;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>): Daggerfall's music through the strict HMI decoder and the converter, on the
///     retail <c>ARENA2\MIDI.BSA</c> (131 songs) and the loose <c>DAGGER\TEST.HMI</c>. The decoder's figures were
///     measured twice before this code existed: by the FALL.EXE investigator and by an independent verifier
///     (TestOutput/daggerfall-hmi-re-20261013 and -verify-20261013). The straight play's figures and digests (a stream)
///     come from the engine-faithful Python converter (TestOutput/daggerfall-hmi-engine-faithful-20261013, scripts/
///     retail_pins.py, out/retail_pins.txt), whose channel messages equal those the EMULATED FALL.EXE player sends,
///     song by song, on all 131 songs (out/retail_convert.txt). The once-through, passes and music-start figures come
///     from the S1 package's mirror of the staged C# (TestOutput/music-s1-hmi-loop-20261021, receipts/scripts/
///     retail_once.py, out/retail_once.txt), whose stream mode reproduces every straight-play pin here byte for byte;
///     the restores that change the state were also counted from the songs' events alone (restore_state_check.py),
///     the reset census the test's own way over the once messages (reset_census.py), and the seam's dropped events
///     against a play without the seam (seam_census.py), each script's output under receipts/out.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class DaggerfallHmiRetailTests
{
    private const string MidiBsaMd5 = "29ae111b567ec82c55404c351f2a3ae0";
    private const string TestHmiMd5 = "89f1cbbc131e5a3e963fd8c2aff62d00";

    private static string RequireArena2()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.Daggerfall();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Daggerfall (ARENA2)"));
        return root;
    }

    private static List<HmiFile> LoadMidiBsa(out byte[] archiveBytes)
    {
        var path = Path.Combine(RequireArena2(), "MIDI.BSA");
        Assert.SkipWhen(!File.Exists(path), RealAssetPaths.SkipMessage("MIDI.BSA"));
        archiveBytes = File.ReadAllBytes(path);

        using var archive = ArchiveReader.Open(path);
        var songs = new List<HmiFile>();
        foreach (var entry in archive.ListFiles())
        {
            var bytes = archive.ReadFile(entry.FullPath);
            Assert.NotNull(bytes);
            songs.Add(HmiFile.Parse(bytes, entry.Name));
        }

        return songs;
    }

    [Fact]
    public void MidiBsa_EverySongDecodesStrictly_WithTheVerifiedHeaders()
    {
        var songs = LoadMidiBsa(out var archive);

        Assert.Equal(MidiBsaMd5, Md5(archive));
        Assert.Equal(131, songs.Count);
        Assert.Equal(131, songs.Select(static s => s.Name.ToUpperInvariant()).Distinct().Count());
        Assert.All(songs, static s => Assert.True(HmiFile.IsHmiFileName(s.Name)));
        Assert.All(songs, static s => Assert.Equal((480, 120, 256), (s.PulsesPerQuarterNote, s.TimerRateHz,
            s.NoteOffSlots)));

        // The 16-byte trailer: "*.mid" on 129 songs, a real name on two.
        Assert.Equal(129, songs.Count(static s => s.SourceName == "*.mid"));
        Assert.Equal("fmover_c.mid", songs.Single(static s => s.Name == "FMOVER_C.HMI").SourceName);
        Assert.Equal("dungeon8.mid", songs.Single(static s => s.Name == "DUNGEON8.HMI").SourceName);

        var tracks = songs.SelectMany(static s => s.Tracks.Select(t => (Song: s, Track: t))).ToList();
        Assert.Equal(1_286, tracks.Count);
        Assert.All(tracks, static p => Assert.Equal(new ushort[] { 0xA000, 0xA002, 0xA00A }, p.Track.Devices));
        Assert.All(tracks, static p => Assert.Equal(p.Track.Events.Count - 2, p.Track.EventCountField));
        Assert.All(tracks, static p => Assert.Equal(
            HmiFile.TrackHeaderLength + p.Song.ControllerSlotCount + 1 + 6 * p.Track.BranchTable.Count,
            p.Track.DataOffset));
        Assert.All(tracks, static p => Assert.Null(p.Track.Name));
    }

    [Fact]
    public void MidiBsa_EventCensus_IsTheVerifiedOne()
    {
        var songs = LoadMidiBsa(out _);
        var events = songs.SelectMany(static s => s.Tracks)
            .SelectMany(static t => t.Events.Select(e => (Track: t, Event: e)))
            .ToList();

        int CountOf(HmiEventKind kind)
        {
            return events.Count(p => p.Event.Kind == kind);
        }

        Assert.Equal(104_827, CountOf(HmiEventKind.NoteOn));
        Assert.Equal(122_058, CountOf(HmiEventKind.Controller));
        Assert.Equal(20_532, CountOf(HmiEventKind.PitchBend));
        Assert.Equal(855, CountOf(HmiEventKind.ProgramChange));
        Assert.Equal(0, CountOf(HmiEventKind.PolyAftertouch) + CountOf(HmiEventKind.ChannelPressure) +
                        CountOf(HmiEventKind.SysEx) + CountOf(HmiEventKind.LocalBranch) + CountOf(HmiEventKind.GlobalBranch));
        Assert.Equal((1_290, 1, 1, 132, 130), (CountOf(HmiEventKind.BranchPoint), CountOf(HmiEventKind.LoopStart),
            CountOf(HmiEventKind.LoopEnd), CountOf(HmiEventKind.GlobalLoopStart), CountOf(HmiEventKind.GlobalLoopEnd)));
        Assert.Equal(1_286, CountOf(HmiEventKind.EndOfTrack));

        var controllers = new SortedDictionary<int, int>(events.Where(static p => p.Event.Kind == HmiEventKind.Controller)
            .GroupBy(static p => (int)p.Event.Data1).ToDictionary(static g => g.Key, static g => g.Count()));
        Assert.Equal(new SortedDictionary<int, int>
        {
            [0] = 306, [1] = 626, [6] = 106, [7] = 60_920, [10] = 54_851, [64] = 593, [70] = 23, [91] = 615,
            [93] = 617, [98] = 106, [99] = 2, [105] = 2_572, [119] = 29, [121] = 202, [123] = 490
        }, controllers);

        var channel = events.Where(static p => p.Event.IsChannelMessage).ToList();
        Assert.Equal(221_268, channel.Count(static p => !p.Event.HasStatusByte));
        Assert.Equal(27_004, channel.Count(static p => p.Event.HasStatusByte));
        Assert.Equal(3_087, channel.Count(static p => p.Event.StreamChannel != p.Track.Channel));

        var notes = events.Where(static p => p.Event.Kind == HmiEventKind.NoteOn).Select(static p => p.Event).ToList();
        Assert.Equal((24, 108), (notes.Min(static n => n.Data1), notes.Max(static n => n.Data1)));
        Assert.Equal((0, 16_974), (notes.Min(static n => n.Duration), notes.Max(static n => n.Duration)));
        Assert.Equal(37, notes.Count(static n => n.Duration == 0));
        Assert.DoesNotContain(notes, static n => n.Data2 == 0);

        // Every track claims its channel first, at tick 0, and releases it last before FF 2F; and every track's
        // last note is a velocity-1 tail note, 69 on 887 tracks and 60 on 399.
        var allTracks = songs.SelectMany(static s => s.Tracks).ToList();
        Assert.All(allTracks, static t => Assert.Equal((0L, HmiEventKind.Controller, (byte)105, (byte)1),
            (t.Events[0].Tick, t.Events[0].Kind, t.Events[0].Data1, t.Events[0].Data2)));
        Assert.All(allTracks, static t => Assert.Equal((HmiEventKind.Controller, (byte)105, (byte)0),
            (t.Events[^2].Kind, t.Events[^2].Data1, t.Events[^2].Data2)));
        var tails = allTracks.Select(static t => t.Events.Last(static e => e.Kind == HmiEventKind.NoteOn))
            .GroupBy(static e => (e.Data1, e.Data2)).ToDictionary(static g => g.Key, static g => g.Count());
        Assert.Equal(2, tails.Count);
        Assert.Equal(887, tails[((byte)69, (byte)1)]);
        Assert.Equal(399, tails[((byte)60, (byte)1)]);
    }

    [Fact]
    public void MidiBsa_LinksBetweenEvents_HoldAsVerified()
    {
        var songs = LoadMidiBsa(out _);
        var tracks = songs.SelectMany(static s => s.Tracks).ToList();

        // Branch tables and FE 10 both ways: every entry lands on its FE 10 (the decoder refuses otherwise) and
        // every FE 10 is in its track's table.
        Assert.Equal(1_290, tracks.Sum(static t => t.BranchTable.Count));
        Assert.Equal(1_290, tracks.Sum(static t => t.Events.Count(e => e.Kind == HmiEventKind.BranchPoint &&
            t.BranchTable.Any(b => t.Offset + b.Offset == e.Offset && b.Id == e.BranchId))));

        // Every FE 14 is followed, on its tick, by an FE 10.
        var fe14 = tracks.SelectMany(static t => t.Events.Select((e, i) => (Track: t, Index: i, Event: e)))
            .Where(static p => p.Event.Kind == HmiEventKind.GlobalLoopStart).ToList();
        Assert.Equal(132, fe14.Count);
        Assert.All(fe14, static p => Assert.Equal((HmiEventKind.BranchPoint, p.Event.Tick),
            (p.Track.Events[p.Index + 1].Kind, p.Track.Events[p.Index + 1].Tick)));

        // Each FE 15's counter is its track's FE 14 count byte (+2); the control, +3, never matches; its id is in
        // its track's branch table.
        var fe15 = tracks.SelectMany(static t => t.Events.Where(static e => e.Kind == HmiEventKind.GlobalLoopEnd)
            .Select(e => (Track: t, Event: e))).ToList();
        Assert.Equal(130, fe15.Count);
        Assert.Equal(130, fe15.Count(static p => CounterAt(p.Track, p.Event, 2)));
        Assert.Equal(0, fe15.Count(static p => CounterAt(p.Track, p.Event, 3)));
        Assert.Equal(130, fe15.Count(static p => p.Track.BranchTable.Any(b => b.Id == p.Event.BranchId)));

        // Each (song, branch id) sits on one tick in every track: 133 of 133.
        var pairs = songs.SelectMany(static s => s.Tracks.SelectMany(static t => t.Events)
                .Where(static e => e.Kind == HmiEventKind.BranchPoint)
                .GroupBy(static e => e.BranchId)
                .Select(static g => g.Select(static e => e.Tick).Distinct().Count()))
            .ToList();
        Assert.Equal(133, pairs.Count);
        Assert.All(pairs, static ticks => Assert.Equal(1, ticks));

        Assert.Equal(124, songs.Count(static s => s.Tracks.Select(static t => t.EndTick).Distinct().Count() == 1));

        // The global loop end is in track 0 in 72 songs and a later track in 58; FOLK3 has none.
        var loops = songs.Select(static s => s.Select(HmiFile.DefaultDevice).Loop).ToList();
        Assert.Equal(72, loops.Count(static l => l is { TrackIndex: 0 }));
        Assert.Equal(58, loops.Count(static l => l is { TrackIndex: > 0 }));
        Assert.Equal(["FOLK3.HMI"], songs.Where(static s => s.LoopEndTick is null).Select(static s => s.Name));
    }

    [Fact]
    public void MidiBsa_PerSongFigures_AreTheVerifiedOnes()
    {
        var songs = LoadMidiBsa(out _).ToDictionary(static s => s.Name, StringComparer.OrdinalIgnoreCase);

        (int Tracks, int Events, int NoteOns, long? LoopStart, long? LoopEnd, long End) Figures(string name)
        {
            var song = songs[name];
            return (song.Tracks.Count, song.Tracks.Sum(static t => t.Events.Count), song.NoteOnCount,
                song.LoopStartTick, song.LoopEndTick, song.EndTick);
        }

        Assert.Equal((4, 5_614, 454, 0L, 26_128L, 26_926L), Figures("D1.HMI"));
        Assert.Equal((3, 282, 224, (long?)null, (long?)null, 4_231L), Figures("FOLK3.HMI"));
        Assert.Equal((23, 754, 576, 18L, 3_508L, 4_085L), Figures("TAVERN.HMI"));
        Assert.Equal((24, 603, 286, 14L, 14_263L, 14_935L), Figures("DUNGEON6.HMI"));
        Assert.Equal((10, 1_683, 813, 29L, 5_789L, 1_199_310L), Figures("SUNNYDAY.HMI"));
        Assert.Equal(224.383, songs["D1.HMI"].TicksToSeconds(songs["D1.HMI"].EndTick), 3);

        // SUNNYDAY's track 5 rests 1,192,560 ticks (2 h 46 min) after tick 6,750, as Arena's XMIDI version does.
        var track5 = songs["SUNNYDAY.HMI"].Tracks[5].Events;
        var gap = track5.Zip(track5.Skip(1), static (a, b) => (Gap: b.Tick - a.Tick, From: a.Tick)).Max();
        Assert.Equal((1_192_560L, 6_750L), gap);

        // TAVERN track 22 holds the one local loop: FE 12 and FE 13 around branch point 0x100.
        var tavern = songs["TAVERN.HMI"].Tracks[22];
        Assert.Equal(0x100, tavern.Events.Single(static e => e.Kind == HmiEventKind.LoopEnd).BranchId);
    }

    [Fact]
    public void MidiBsa_ConvertsToWhatTheEmulatedEngineSends()
    {
        var songs = LoadMidiBsa(out _);
        var totals = new Dictionary<string, long>(StringComparer.Ordinal);
        var digests = new Dictionary<string, (string Sha256, int Length)>(StringComparer.Ordinal);

        void Add(string key, long value = 1)
        {
            totals[key] = totals.GetValueOrDefault(key) + value;
        }

        foreach (var song in songs)
        {
            // The stored stream straight through: the play the 10-13 emulation validated (every loop counter at 0).
            var conversion = HmiMidiConverter.Convert(song, loop: HmiLoopExport.Stream);
            var playback = conversion.Playback;
            Add("bytes", conversion.Bytes.Length);
            Add("end", conversion.Selection.EndTick);
            Add("dropped", conversion.Selection.DroppedTracks.Count);
            Add("notesSent", playback.NotesSent);
            Add("releasesPlayed", playback.Releases);
            Add("claims", playback.Claims);
            Add("replayed", playback.ReplayedMessages);
            Add("drumNotes", playback.DrumNotes);
            Add("drumChanged", playback.DrumVelocitiesChanged);
            Add("unsent", playback.ReleasesAtStop + playback.ReleasesNotSent + playback.MutedEvents);
            if (song.Tracks.Any(t => playback.OutputChannels[t.Index] != t.Channel))
            {
                Add("songsMoved");
            }

            var (division, events) = StandardMidiTestReader.Read(conversion.Bytes);
            Assert.Equal(60, division);
            Assert.Equal(conversion.Selection.EndTick, events[^1].Tick);
            foreach (var (_, bytes) in events)
            {
                switch (bytes[0] & 0xF0)
                {
                    case 0x90:
                        Add(bytes[2] == 0 ? "noteVelocity0" : "noteVelocity");
                        break;
                    case 0xB0:
                        Add("controller");
                        Add(bytes[1] == 121 ? "cc121" : "otherController");
                        if (bytes is [0xB9, 0x07, _])
                        {
                            Add("drumVolume");
                        }

                        break;
                    case 0xE0:
                        Add("bend");
                        break;
                    case 0xC0:
                        Add("program");
                        break;
                    default:
                        if (bytes is [0xFF, 0x06, ..])
                        {
                            Add(bytes.AsSpan(3).SequenceEqual("loopStart"u8) ? "loopStart" : "loopEnd");
                        }

                        break;
                }
            }

            // At a tick where one note is released and struck again, the release comes first.
            foreach (var tick in events.GroupBy(static e => e.Tick))
            {
                var notes = tick.Select(static e => e.Bytes).Where(static b => (b[0] & 0xF0) == 0x90).ToList();
                foreach (var note in notes.GroupBy(static b => (b[0], b[1])))
                {
                    var list = note.ToList();
                    var release = list.FindIndex(static b => b[2] == 0);
                    var strike = list.FindIndex(static b => b[2] != 0);
                    if (release >= 0 && strike >= 0)
                    {
                        Add("restrike");
                        Add(release < strike ? "restrikeReleaseFirst" : "restrikeStrikeFirst");
                    }
                }
            }

            digests[song.Name] = (System.Convert.ToHexStringLower(SHA256.HashData(conversion.Bytes)), conversion.Bytes.Length);
        }

        // Every note sent and released; 78 drum notes go out at velocity 0 (their channel's volume scales them to
        // nothing), so 104,827 + 78 note-ons of velocity 0 and 104,827 - 78 of more. Keeping the file's velocities
        // (the near miss) would give 104,827 each.
        Assert.Equal((104_827, 104_827), (totals["notesSent"], totals["releasesPlayed"]));
        Assert.Equal((104_749, 104_905), (totals["noteVelocity"], totals["noteVelocity0"]));
        Assert.Equal((15_279, 7_777), (totals["drumNotes"], totals["drumChanged"]));

        // CC 7 is sent on channel 9 like everywhere else (264 times); suppressing it would leave 0.
        Assert.Equal(264, totals["drumVolume"]);
        Assert.Equal(120_358, totals["controller"]); // the 119,457 the stream sends plus 901 CC 121
        Assert.Equal((901, 1_103), (totals["claims"], totals["cc121"])); // the 901 plus the stream's own 202
        Assert.Equal(20_532, totals["bend"]);
        Assert.Equal(855, totals["program"]);
        Assert.Equal((130, 130), (totals["loopStart"], totals["loopEnd"]));
        Assert.Equal(3_196_707, totals["end"]);

        // The channel groups claim output channels in play order: 113 of the 131 songs play on channels other than
        // the ones their headers name.
        Assert.Equal(113, totals["songsMoved"]);
        Assert.Equal(0, totals["replayed"]);
        Assert.Equal((0, 0), (totals["dropped"], totals["unsent"]));
        Assert.Equal((140, 140), (totals["restrike"], totals["restrikeReleaseFirst"]));
        Assert.False(totals.ContainsKey("restrikeStrikeFirst"));
        Assert.Equal(1_656_657, totals["bytes"]);

        Assert.Equal(("175447edafdef380d190c152921a601ce4f39dc434dc8d0d64a1e94f7958711c", 25_181), digests["D1.HMI"]);
        Assert.Equal(("a4ddeb5bada77c446d5ad385115feacd549bc90e15f5786d041b828a5ebb0c9d", 4_543), digests["09.HMI"]);
        Assert.Equal(("164cb6ecaac381cd3d96474aabe0446f0738002ccb3ce37999421f799ca418b7", 7_518), digests["DUNGEON6.HMI"]);
        Assert.Equal(("f993766bf9e0847a4173326278fd46915993ee77b083817d2c608650e27d084b", 9_279), digests["TAVERN.HMI"]);
        Assert.Equal(("ab463b7eca611ee0c1021542c05f62431acb2781bb8c3c41d255dfa15bc7f1de", 9_635), digests["FMOVER_C.HMI"]);
    }

    [Fact]
    public void MidiBsa_OnceThrough_StopsWhereTheGameJumps()
    {
        var songs = LoadMidiBsa(out _);
        var totals = new Dictionary<string, long>(StringComparer.Ordinal);
        var digests = new Dictionary<string, (string Sha256, int Length, long End)>(StringComparer.Ordinal);
        var songsWithCuts = 0;

        void Add(string key, long value)
        {
            totals[key] = totals.GetValueOrDefault(key) + value;
        }

        foreach (var song in songs)
        {
            // The default (owner decisions D2 and D3: the .mid once through, C6's choice B): the intro and one pass, as
            // the game plays a looping song.
            var conversion = HmiMidiConverter.Convert(song);
            var playback = conversion.Playback;
            var selection = conversion.Selection;
            var events = StandardMidiTestReader.Read(conversion.Bytes).Events;

            // Every looping song ends at its own FE 15's tick; FOLK3, with none, at its end of track.
            if (selection.Loop is { } loop)
            {
                Assert.Equal((HmiStop.GlobalLoopEnd, loop.EndTick, 0),
                    (playback.Stop, playback.EndTick, playback.Jumps));
            }
            else
            {
                Assert.Equal((HmiStop.EndOfTrack, selection.EndTick), (playback.Stop, playback.EndTick));
            }

            Assert.Equal(playback.EndTick, events[^1].Tick);
            Add("end", playback.EndTick);
            Add("noteOns", playback.NoteOns);
            Add("cut", playback.ReleasesAtStop);
            Add("bytes", conversion.Bytes.Length);
            Add("drumNotes", playback.DrumNotes);
            Add("drumChanged", playback.DrumVelocitiesChanged);
            Add("unsent", playback.ReleasesNotSent + playback.MutedEvents);
            Add("markers", events.Count(static e => e.Bytes is [0xFF, 0x06, ..]));
            songsWithCuts += playback.ReleasesAtStop > 0 ? 1 : 0;
            digests[song.Name] = (System.Convert.ToHexStringLower(SHA256.HashData(conversion.Bytes)),
                conversion.Bytes.Length, playback.EndTick);
        }

        // Straight through the same songs end at 3,196,707 ticks with 104,827 note-ons (the stream's pins above): the
        // tails a looping song never reaches are gone, and 100 notes still sounding at 42 loop ends are released there,
        // as the jump's CC 108 releases them in the game. A once file carries no loop markers.
        Assert.Equal(1_847_466, totals["end"]);
        Assert.Equal(102_621, totals["noteOns"]);
        Assert.Equal((100, 42), (totals["cut"], songsWithCuts));
        Assert.Equal((14_429, 6_991), (totals["drumNotes"], totals["drumChanged"]));
        Assert.Equal((0, 0), (totals["markers"], totals["unsent"]));
        Assert.Equal(1_611_210, totals["bytes"]);

        // SUNNYDAY's loop ends at 5,789 (its stream runs to 1,199,310); OVERSNOW's at 9,849 (31,002), where track 6's
        // bell struck on that tick is cut; FOLK3 has no loop, so its file is its stream's.
        Assert.Equal(("b3fc0f291fdb8437945d67b4ded6bb6dd87e2e13c532a9d055c8dd976a36e5d3", 11_648, 5_789L),
            digests["SUNNYDAY.HMI"]);
        Assert.Equal(("031f2cffab0394f752069ccdab78c27aa9ad398bdbbeee3cff19aaec71b5b363", 13_940, 9_849L),
            digests["OVERSNOW.HMI"]);
        Assert.Equal(("3c0e24d5e8f66cca17cda1c5cb9b7747a10e29315de9aa7f6d28fdcf2ca49785", 11_043, 9_849L),
            digests["FMOVER_S.HMI"]);
        Assert.Equal(("b8ee6c8fec6abd66c32d3a77fea96d15c1a142bb844de268a64d2fa375d8c60e", 25_028, 26_128L),
            digests["D1.HMI"]);
        Assert.Equal(("95e6a93bcda84234a23430d0e3a0e64049db3cc2477c0009b26cf4fc065efcbe", 2_977, 4_231L),
            digests["FOLK3.HMI"]);
        var folk3 = songs.Single(static s => s.Name == "FOLK3.HMI");
        Assert.Equal(folk3.ToStandardMidi(loop: HmiLoopExport.Stream), folk3.ToStandardMidi());
    }

    [Fact]
    public void MidiBsa_OnceThrough_IsTheStraightPlaysPrefix_ThenTheStopsReleases()
    {
        // What the 10-13 emulation validated is the straight play (every counter at 0); once through must be exactly
        // its prefix up to the FE 15 in engine order, plus the stop's releases, which must be the notes struck in that
        // prefix and not yet released (counted from the prefix's own strikes and releases, not from the player's list).
        foreach (var song in LoadMidiBsa(out _))
        {
            var selection = song.Select(HmiFile.DefaultDevice);
            var once = HmiPlayer.Play(song, selection);
            var stream = HmiPlayer.Play(song, selection, loop: HmiLoopExport.Stream);
            var body = once.Messages.Where(static m => m.Phase is not (HmiPlayer.InitPhase or HmiPlayer.StopPhase))
                .Select(Key).ToList();
            var straight = stream.Messages.Where(static m => m.Phase != HmiPlayer.InitPhase).Take(body.Count)
                .Select(Key).ToList();
            Assert.Equal(straight, body);

            var sounding = new Dictionary<(int Channel, int Note), int>();
            foreach (var message in once.Messages.Where(static m => m.Bytes[0] is >= 0x90 and <= 0x9F))
            {
                var key = (message.Bytes[0] & 0x0F, (int)message.Bytes[1]);
                sounding[key] = sounding.GetValueOrDefault(key) + message.Phase switch
                {
                    HmiPlayer.TrackPhase => 1,
                    _ => -1
                };
            }

            Assert.All(sounding, static p => Assert.Equal(0, p.Value));
            Assert.All(once.Messages.Where(static m => m.Phase == HmiPlayer.StopPhase),
                m => Assert.Equal((once.EndTick, (byte)0), (m.Tick, m.Bytes[2])));
        }

        static (long Tick, int Phase, long Order, long Sub, string Bytes) Key(HmiPlayedMessage m)
        {
            return (m.Tick, m.Phase, m.Order, m.Sub, System.Convert.ToHexString(m.Bytes));
        }
    }

    [Fact]
    public void MidiBsa_TwoPasses_JumpAsFallExeIsRead()
    {
        // Read (RE13:57-63, :132) and emulated: V-JUMP ran FALL.EXE 1.07's player with its loop counters as stored
        // against the S1 package's Python mirror of this code, and the emulated jumps reproduce these figures (the
        // cuts, the restores, the four program changes, the end ticks, the seam's nine events) and the mirror's
        // passes:2 play and file (channel messages and end tick) on all 130 looping MIDI.BSA songs
        // (TestOutput/re-batch-20261022/loop-jump, REPORT-from-journal.md and VERDICT-from-journal.json). The C# was
        // not run there: these figures, OVERSNOW's file and the whole passes:2 population below pin it to the mirror.
        var songs = LoadMidiBsa(out _);
        long jumps = 0;
        long cutAtJumps = 0;
        long restored = 0;
        long restorePairs = 0;
        long end = 0;
        long noteOns = 0;
        long cutAtStop = 0;
        var jumpStatuses = new Dictionary<int, int>();
        var seamEvents = 0;
        var seamSongs = 0;
        var seamPass1 = 0;
        var seamPass2 = 0;
        var changes = new List<(string Song, int Channel, int Was, int Restored)>();
        var files = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var song in songs)
        {
            // Every song's whole passes:2 file, FOLK3's (no loop: its stream's) included, for the population pin below.
            files[song.Name] = HmiMidiConverter.Convert(song, loop: HmiLoopExport.ForPasses(2)).Bytes;
            var selection = song.Select(HmiFile.DefaultDevice);
            if (selection.Loop is not { } loop)
            {
                Assert.Equal("FOLK3.HMI", song.Name);
                continue;
            }

            var playback = HmiPlayer.Play(song, selection, loop: HmiLoopExport.ForPasses(2));
            jumps += playback.Jumps;
            cutAtJumps += playback.ReleasesAtJumps;
            restored += playback.RestoredMessages;
            end += playback.EndTick;
            noteOns += playback.NoteOns;
            cutAtStop += playback.ReleasesAtStop;

            // The seam, seen where it changes what plays: an event of a track below the FE 15's on the FE 15's own
            // stored tick plays in pass 1, before the FE 15, and one tick late in pass 2 it would fall after the stop,
            // so pass 2 drops it. Counted from the file, then looked up in the play: without the seam pass 2 would
            // play every one of them on its last tick.
            var atLoopEnd = selection.Tracks.Where(t => t.Index < loop.TrackIndex)
                .SelectMany(t => Enumerable.Range(0, t.Events.Count).Where(i => t.Events[i].Tick == loop.EndTick)
                    .Select(i => (t.Index, i)))
                .ToHashSet();
            seamEvents += atLoopEnd.Count;
            seamSongs += atLoopEnd.Count > 0 ? 1 : 0;
            seamPass1 += playback.PlayedEvents.Count(p =>
                p.Pass == 1 && atLoopEnd.Contains((p.TrackIndex, p.EventIndex)));
            seamPass2 += playback.PlayedEvents.Count(p =>
                p.Pass == 2 && atLoopEnd.Contains((p.TrackIndex, p.EventIndex)));

            // The restore pairs on the loop's branch points, counted from the file: each is replayed once per jump.
            restorePairs += selection.Tracks.Sum(t => t.Events
                .First(e => e.Kind == HmiEventKind.BranchPoint && e.BranchId == loop.BranchId).GetRestorePairs().Count);

            // The jump's note cut (track index order) sends what the once stop (group order) sends at the same FE 15.
            var jumpOrder = Enumerable.Range(0, playback.PlayedEvents.Count).Single(i =>
                playback.PlayedEvents[i] is { Pass: 1 } played && played.TrackIndex == loop.TrackIndex &&
                played.EventIndex == loop.EventIndex);
            Assert.Equal(
                HmiPlayer.Play(song, selection).Messages.Where(static m => m.Phase == HmiPlayer.StopPhase)
                    .Select(static m => System.Convert.ToHexString(m.Bytes)),
                playback.Messages.Where(m => m.Phase == HmiPlayer.TrackPhase && m.Order == jumpOrder &&
                                             m.Bytes[0] is >= 0x90 and <= 0x9F)
                    .Select(static m => System.Convert.ToHexString(m.Bytes)));
            foreach (var message in playback.Messages.Where(m =>
                         m.Phase == HmiPlayer.TrackPhase && m.Order == jumpOrder))
            {
                jumpStatuses[message.Bytes[0] >> 4] = jumpStatuses.GetValueOrDefault(message.Bytes[0] >> 4) + 1;
            }

            // A restore that changes the channel's state: the jump's program change against the last one before it.
            var programs = new Dictionary<int, int>();
            foreach (var message in playback.Messages.Where(static m => m.Bytes[0] is >= 0xC0 and <= 0xCF))
            {
                var channel = message.Bytes[0] & 0x0F;
                if (message.Order == jumpOrder)
                {
                    if (programs.GetValueOrDefault(channel, -1) != message.Bytes[1])
                    {
                        changes.Add((song.Name, channel, programs.GetValueOrDefault(channel, -1), message.Bytes[1]));
                    }

                    continue;
                }

                if (message.Order > jumpOrder)
                {
                    break;
                }

                programs[channel] = message.Bytes[1];
            }
        }

        // One jump per song, and its note cut releases exactly the 100 notes the once stop releases; every restore pair
        // replayed once, by the jump's messages 518 programs (Cn) and 160 pitch bends (En), no controller (no shipped
        // jump restores CC 7). The seam drops 9 events in 9 songs from pass 2 that pass 1 plays (the package's
        // receipts/out/seam_census.txt: without it pass 2 plays all 9).
        Assert.Equal((130, 100L, 104L), (jumps, cutAtJumps, cutAtStop));
        Assert.Equal((678L, 678L), (restorePairs, restored));
        Assert.Equal([(0x9, 100), (0xC, 518), (0xE, 160)], jumpStatuses.OrderBy(static p => p.Key)
            .Select(static p => (p.Key, p.Value)));
        Assert.Equal((9, 9, 9, 0), (seamEvents, seamSongs, seamPass1, seamPass2));
        Assert.Equal((3_685_304L, 204_786L), (end, noteOns));

        // OVERSNOW at passes:2, the whole file: its track 6 bell on the loop end's tick is played once, in pass 1. The
        // pinned file's channel messages and end tick are the emulated player's (V-JUMP compared this file, under the
        // old label); its song text carries the jump rule label (HmiLoopExport.JumpRuleStatus), so the label moves this
        // pin (TestOutput/music-s1-vjump-label-20261022, receipts/out/label_pins.txt).
        var oversnow = HmiMidiConverter.Convert(songs.Single(static s => s.Name == "OVERSNOW.HMI"),
            loop: HmiLoopExport.ForPasses(2)).Bytes;
        Assert.Equal(("3a1b1625934f8fc9ad10ddfeededd79c7a82b3d375513d47fca366b52f3fdbda", 26_209),
            (System.Convert.ToHexStringLower(SHA256.HashData(oversnow)), oversnow.Length));

        // Every song's passes:2 file as one population: the 131 files' total and the SHA-256 of their concatenation in
        // ordinal song-name order. V-JUMP compared the mirror's passes:2 files with the emulated player on all 130
        // looping songs (its F2 check), so this ties the C# to it on every song, not through OVERSNOW alone; the 130
        // carry the jump rule label, FOLK3's file none (TestOutput/music-s1-vjump-label-20261022,
        // receipts/out/label_pins.txt, section 5).
        using var population = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var file in files.Values)
        {
            population.AppendData(file);
        }

        var populationBytes = files.Values.Sum(static f => (long)f.Length);
        Assert.Equal(("da5401758cbd09a2965138ee393f8f3489057a1543bc6c625b34c6c4efa53eb9", 3_002_332L),
            (System.Convert.ToHexStringLower(population.GetHashAndReset()), populationBytes));

        // Four tracks restore a program other than the one in force at the jump (in MIDI.BSA's order); every other
        // restore repeats the state, so only these songs (and the synthetic vector) change what sounds when the
        // restores are left out. V-JUMP's message comparison rejects that no-restore reading on 103 songs, every one
        // whose branch points hold a restore pair, and its emulated jumps change exactly these four programs.
        Assert.Equal(
        [
            ("GMAGE_3.HMI", 0, 60, 70), ("RAINING.HMI", 5, 48, 45), ("FM_RAIN.HMI", 5, 48, 45),
            ("FM_SWIM2.HMI", 3, 68, 71)
        ], changes);
    }

    [Fact]
    public void MidiBsa_MusicStartReset_MattersOnlyWhereEveryVolumeIs127()
    {
        // The Init phase leaves CC 7 = 0 on every non-drum channel. Over the once spans no channel strikes a note on a
        // tick before its first CC 7: 97 strike one ahead of it on the same tick, which a General MIDI device, applying
        // CC 7 to the notes already sounding, makes inaudible, so on General MIDI at master 127 the reset changes no
        // note (on the FM driver whether a CC 7 reaches a sounding note is open: DESIGN.md S3, S3a's census). 129
        // channels send only CC 7 = 127, which master 128 makes a data byte of 128 a General MIDI device drops (S2b):
        // those stay at the reset's 0, OVERSNOW's strings and choir among them (capture C).
        var aheadSameTick = 0;
        var aheadEarlierTick = 0;
        var songsAhead = new HashSet<string>(StringComparer.Ordinal);
        var all127 = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        var notesAll127 = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var song in LoadMidiBsa(out _))
        {
            var playback = HmiPlayer.Play(song, song.Select(HmiFile.DefaultDevice));
            var firstStrike = new Dictionary<int, (int Index, long Tick)>();
            var firstVolume = new Dictionary<int, (int Index, long Tick)>();
            var volumes = new Dictionary<int, List<int>>();
            var strikes = new Dictionary<int, int>();
            for (var i = 0; i < playback.Messages.Count; i++)
            {
                var message = playback.Messages[i];
                var channel = message.Bytes[0] & 0x0F;
                if (message.Phase == HmiPlayer.InitPhase || channel == HmiPlayer.DrumChannel)
                {
                    continue;
                }

                if (message.Bytes is [>= 0x90 and <= 0x9F, _, > 0])
                {
                    firstStrike.TryAdd(channel, (i, message.Tick));
                    strikes[channel] = strikes.GetValueOrDefault(channel) + 1;
                }
                else if (message.Bytes is [>= 0xB0 and <= 0xBF, 7, var value])
                {
                    firstVolume.TryAdd(channel, (i, message.Tick));
                    if (!volumes.TryGetValue(channel, out var list))
                    {
                        list = [];
                        volumes[channel] = list;
                    }

                    list.Add(value);
                }
            }

            foreach (var (channel, strike) in firstStrike.OrderBy(static p => p.Key))
            {
                var hasVolume = firstVolume.TryGetValue(channel, out var firstCc7);
                if (!hasVolume || strike.Index < firstCc7.Index)
                {
                    songsAhead.Add(song.Name);
                    if (!hasVolume || strike.Tick < firstCc7.Tick)
                    {
                        aheadEarlierTick++;
                    }
                    else
                    {
                        aheadSameTick++;
                    }
                }

                if (volumes.TryGetValue(channel, out var values) && values.TrueForAll(static v => v == 127))
                {
                    if (!all127.TryGetValue(song.Name, out var channels))
                    {
                        channels = [];
                        all127[song.Name] = channels;
                    }

                    channels.Add(channel);
                    notesAll127[song.Name] = notesAll127.GetValueOrDefault(song.Name) + strikes[channel];
                }
            }
        }

        Assert.Equal((97, 0, 51), (aheadSameTick, aheadEarlierTick, songsAhead.Count));
        Assert.Equal((129, 54), (all127.Values.Sum(static c => c.Count), all127.Count));
        Assert.Equal([0, 3, 5], all127["OVERSNOW.HMI"]);
        Assert.Equal(327, notesAll127["OVERSNOW.HMI"]);
        Assert.Equal([0, 1, 7, 8], all127["SUNNYDAY.HMI"]);
        Assert.Equal(203, notesAll127["SUNNYDAY.HMI"]);
    }

    [Fact]
    public void MidiBsa_DrumsAndChannels_AreTheEnginesOnTheSongsThatShowThem()
    {
        var songs = LoadMidiBsa(out _).ToDictionary(static s => s.Name, StringComparer.OrdinalIgnoreCase);

        // 09.HMI's track 3 strikes note 55 at velocity 100 at tick 0, before any channel-9 CC 7: a freshly
        // initialized driver's drum volume is 0, so it goes out at velocity 0 (Assumed: the first song after the
        // driver starts; in the game the previous song's last drum volume would apply).
        var nine = StandardMidiTestReader.Describe(HmiMidiConverter.Convert(songs["09.HMI"]).Bytes);
        Assert.Contains("0 99 37 00", nine);
        Assert.DoesNotContain("0 99 37 64", nine);

        // D1.HMI's channels 4, 5 and 6 claim first and play on 0, 1 and 2; its drums stay on 9.
        var d1 = HmiMidiConverter.Convert(songs["D1.HMI"]).Playback.OutputChannels;
        Assert.Equal([(4, 0), (5, 1), (6, 2), (9, 9)],
            songs["D1.HMI"].Tracks.Select(t => (t.Channel, d1[t.Index])));

        // DUNGEON6.HMI fills all 15 free channels (the most any song needs: no channel stealing on retail data).
        Assert.Equal(15, HmiMidiConverter.Convert(songs["DUNGEON6.HMI"]).Playback.Claims);
    }

    [Fact]
    public void TestHmi_HasNamedDeviceSpecificTracks()
    {
        var path = Path.Combine(Path.GetDirectoryName(RequireArena2())!, "TEST.HMI");
        Assert.SkipWhen(!File.Exists(path), RealAssetPaths.SkipMessage("DAGGER\\TEST.HMI"));
        var bytes = File.ReadAllBytes(path);
        Assert.Equal(TestHmiMd5, Md5(bytes));

        var song = HmiFile.Parse(bytes, "TEST.HMI");

        Assert.Equal(13, song.Tracks.Count);
        Assert.Null(song.SourceName);
        Assert.Equal("126 BPM", song.DescribeDeclaredTempo());
        Assert.Equal((1_961, 2_595), (song.NoteOnCount, song.Tracks.Sum(static t => t.Events.Count)));
        Assert.All(song.Tracks, static t => Assert.Empty(t.BranchTable));
        Assert.All(song.Tracks, static t => Assert.Equal(t.Events.Count - 2, t.EventCountField));

        // Every track is named, and its bracket letters are its devices: F = A002 (FM), G = A000, U = A00A. The
        // name block ends the header structures, so the data starts right after it.
        foreach (var track in song.Tracks)
        {
            Assert.NotNull(track.Name);
            var letters = track.Name[1..track.Name.IndexOf(']', StringComparison.Ordinal)];
            var named = letters.Select(static c => c switch
            {
                'F' => (ushort)0xA002,
                'G' => (ushort)0xA000,
                _ => (ushort)0xA00A
            }).Order();
            Assert.Equal(named, track.Devices.Order());
            Assert.Equal(HmiFile.TrackHeaderLength + song.ControllerSlotCount + 2 + track.Name.Length,
                track.DataOffset);
        }

        Assert.Equal("[FGU]SYN BASS 1", song.Tracks[0].Name);
        Assert.Equal("[F]STAR THEME", song.Tracks[2].Name);
        Assert.Equal("[GU]STAR THEME", song.Tracks[12].Name);

        Assert.Equal([2, 11], song.Select(0xA000).DroppedTracks.Select(static t => t.Index));
        Assert.Equal([5, 12], song.Select(0xA002).DroppedTracks.Select(static t => t.Index));
        Assert.Equal([2, 5, 11], song.Select(0xA00A).DroppedTracks.Select(static t => t.Index));
        Assert.Equal(6_863, song.EndTick);
        Assert.Null(song.LoopEndTick);

        // FALL.EXE's device rule: a listed A000 also plays on A001 (MPU-401) and A008 (AWE32), a listed A002 on A009.
        Assert.Equal([2, 11], song.Select(0xA001).DroppedTracks.Select(static t => t.Index));
        Assert.Equal([2, 11], song.Select(0xA008).DroppedTracks.Select(static t => t.Index));
        Assert.Equal([5, 12], song.Select(0xA009).DroppedTracks.Select(static t => t.Index));

        var conversion = HmiMidiConverter.Convert(song);
        Assert.Equal([2, 11], conversion.Selection.DroppedTracks.Select(static t => t.Index));
        Assert.Equal(11, StandardMidiTestReader.Describe(conversion.Bytes)
            .Count(static l => l.StartsWith("0 FF01 HMI track ", StringComparison.Ordinal)));
        Assert.Equal("f6a9fac4462f6bc09d7e5dd6c8e511fef0ba4a00268bb01156b72f5c3556c5d4",
            System.Convert.ToHexStringLower(SHA256.HashData(conversion.Bytes)));
        Assert.Equal("434b19ebf2e226bcd6aecfca79b92dee802c71ead079c6ea3d02beecc62e36ff",
            System.Convert.ToHexStringLower(SHA256.HashData(HmiMidiConverter.Convert(song, 0xA009).Bytes)));

        // TEST.HMI's drum track sets CC 7 eleven times (127 and 110 at tick 0, then 101 to 119); only its first drum note
        // (tick 0, velocity 11, ahead of those CC 7s) plays at velocity 0 under a fresh driver, and all 525 change because
        // every later volume is below 127.
        Assert.Equal((525, 525), (conversion.Playback.DrumNotes, conversion.Playback.DrumVelocitiesChanged));
    }

    private static bool CounterAt(HmiTrack track, HmiEvent loopEnd, int fromFe14)
    {
        return track.Events.Any(e => e.Kind == HmiEventKind.GlobalLoopStart &&
                                     e.Offset - track.Offset + fromFe14 == loopEnd.CounterOffset);
    }

    // MD5 here is a FILE IDENTITY check against a published digest, not a security primitive.
#pragma warning disable CA5351
    private static string Md5(byte[] bytes)
    {
        return System.Convert.ToHexStringLower(MD5.HashData(bytes));
    }
#pragma warning restore CA5351
}
