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
///     (TestOutput/daggerfall-hmi-re-20261013 and -verify-20261013). The conversion's figures and digests come from
///     the engine-faithful Python converter (TestOutput/daggerfall-hmi-engine-faithful-20261013, scripts/
///     retail_pins.py, out/retail_pins.txt), whose channel messages equal those the EMULATED FALL.EXE player sends,
///     song by song, on all 131 songs (out/retail_convert.txt).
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
            var conversion = HmiMidiConverter.Convert(song);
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
