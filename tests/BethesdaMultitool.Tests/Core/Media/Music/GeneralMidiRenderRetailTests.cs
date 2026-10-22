using System.Globalization;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Audio;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Media.Music;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Media.Music;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>): the General MIDI renderer with the real bank (GeneralUser GS 2.0.3 BETA,
///     committed at <c>data/GeneralUser-GS/</c>, resolved by <see cref="RealAssetPaths.Music.GeneralUserGsBank" /> and
///     loaded through the pin; a checkout without it fails rather than skips) on the install's MIDI.BSA, against the
///     validation of TestOutput/quiet-music-investigation-20261020/DESIGN.md section 4:
///     <list type="bullet">
///         <item>
///             V-GM1: OVERSNOW.HMI's section levels against the game's General MIDI captures on the same bank, D at
///             master volume 127 and C at 128, measured on the lossless captures in song time
///             (TestOutput/music-s2-gm-renderer-20261021, receipts/scripts/capture_sections.py, out/capture_sections.txt),
///             each section within 1.3 dB (the 0.8 dB per section of Codex's MeltySynth-against-DOSMid pair, plus 0.5 dB,
///             recorded before enforcing); the constant offset is reported, never removed. The C3-B constant was matched
///             on a different MeltySynth setup (64 voices, OVSN_127.MID through MeltySynth's own sequencer), predicted
///             -0.54 to +0.36 dB from capture D per section and -0.005 dB over the 80 s it was matched on
///             (receipts/out/section_rms.txt), so that 80 s level is held to 0.25 dB on this renderer: outside it, the
///             constant is derived once again. Capture C is held to the band on intro, first20, choir and bassoon, and its
///             near misses (a device that keeps the data bytes of 128, and no Init phase) must leave it there; its
///             strings80 and song80, where the dropped strings leave the other instruments alone, are pinned to their
///             first measurement (see the test). The drum near miss on capture D (velocities the engine did not scale) is
///             reported, not gated. Not gated: the per-2 s windows and the octave bands (V-RESET's 62 to 125 Hz band
///             among them), for which no band was calibrated on this synthesizer pair.
///         </item>
///         <item>
///             V-LOOP-GM: OVERSNOW.HMI at passes:4 against capture D's own passes 2 to 4, section by section, with the
///             stored stream as the far miss and the jump without its note cut reported (a blind spot on OVERSNOW).
///         </item>
///         <item>V-DET: two renders of one song write the same bytes; a render at another master volume does not.</item>
///         <item>
///             V-GM2's survey on the product's synthesizer: every General MIDI and unnamed song renders once through, the
///             levels reported per song, only GDNGN11 reaches the 256-voice limit (its sustain pedal holds 161 notes), and
///             only the NRPN songs (GDAY___D, GDUNGN4) and CC 70 meet a controller MeltySynth ignores. The FluidSynth
///             comparison the design names is dev-only and not here.
///         </item>
///         <item>
///             S2b's census: at master volume 128 the device stage drops 2,236 messages once through (1,952 CC 7 and 284
///             drum notes) and 2,238 straight through (TestOutput/music-s2-gm-renderer-20261021, receipts/out/s2_census.txt).
///         </item>
///     </list>
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class GeneralMidiRenderRetailTests
{
    /// <summary>V-GM1's band per section (dB).</summary>
    private const double Band = 1.3;

    /// <summary>
    ///     The gate on song80, the whole 80 s clip the C3-B constant was matched on (dB): predicted -0.005 dB, so a
    ///     renderer setup that moved the matched level is seen.
    /// </summary>
    private const double MatchedBand = 0.25;

    /// <summary>song80's place in <see cref="Sections" />.</summary>
    private const int Song80 = 5;

    /// <summary>OVERSNOW's loop length: its FE 15 at tick 9,849 jumps back to tick 14.</summary>
    private const long PassTicks = 9_835;

    /// <summary>The MIDI.BSA the captures played (TestOutput/daggerfall-music-dosbox-capture-20261016/plan.txt:53).</summary>
    private const string MidiBsaSha256 = "bfb1366f8bc65b05aeab06aae8d767f6f9f534152a03102a6c090ec3777d9997";

    /// <summary>The sections of song time (seconds): intro, first20, choir, bassoon, strings80, song80.</summary>
    private static readonly (string Name, double From, double To)[] Sections =
    [
        ("intro", 0.3, 13.7), ("first20", 0, 20), ("choir", 14, 27.3), ("bassoon", 27.6, 54.4), ("strings80", 55, 80),
        ("song80", 0, 80)
    ];

    /// <summary>Capture D (run D-snow-m127, master 127) from sample 2,062,944: the section levels (dBFS).</summary>
    private static readonly double[] CaptureD = [-44.198, -38.750, -34.629, -30.350, -25.041, -28.668];

    /// <summary>Capture C (run C-snow, master 128) from sample 1,804,959, 5.85 s before D's start: the section levels.</summary>
    private static readonly double[] CaptureC = [-44.286, -44.350, -44.337, -31.992, -28.507, -31.754];

    /// <summary>The capture C sections held to <see cref="Band" />: intro, first20, choir and bassoon.</summary>
    private const int CaptureCBandSections = 4;

    /// <summary>
    ///     strings80 and song80 at master 128 from capture C (dB), as first measured on this renderer in BMT cycle 28
    ///     (2026-10-22): the strings are silent in both (62 to 125 Hz over strings80: capture C -60.5 dB, this render
    ///     -60.1 dB), and the rest of the mix is quieter here at 250 to 1,000 Hz (+3.4 and +5.3 dB in the capture, +0.6
    ///     and +2.9 dB against capture D at master 127, where the strings cover it): the two synthesizers' balance on the
    ///     instruments the strings leave alone, not the engine's (TestOutput/gm-triage-20261022/bands.txt, ffmpeg octave
    ///     filters on a mono mix).
    /// </summary>
    private static readonly double[] CaptureCFirstMeasurement = [-2.540, -1.524];

    /// <summary>The pin on <see cref="CaptureCFirstMeasurement" /> (dB): a render change at master 128 is seen.</summary>
    private const double FirstMeasurementBand = 0.25;

    /// <summary>
    ///     V-LOOP-GM's sections of a pass in pass-1 song time (seconds): intro, choir, bassoon, strings80 and the pass
    ///     from 0.3 s (the first 14 ticks are not replayed).
    /// </summary>
    private static readonly (string Name, double From, double To)[] PassSections =
    [
        ("intro", 0.3, 13.7), ("choir", 14, 27.3), ("bassoon", 27.6, 54.4), ("strings80", 55, 80), ("pass", 0.3, 80)
    ];

    /// <summary>
    ///     Capture D's passes 2 to 4, each at its measured shift from pass 1 (81.9633, 163.9146 and 245.8650 s, the
    ///     120 Hz timer's 81.9583, 163.9167 and 245.8750 within 10 ms): the section levels (dBFS) of
    ///     <see cref="PassSections" /> (TestOutput/music-s2-gm-renderer-20261021, receipts/review/capture_passes.py,
    ///     out/capture_passes.txt). Pass 5 ends past the capture.
    /// </summary>
    private static readonly double[][] CapturePasses =
    [
        [-44.114, -34.662, -30.349, -25.072, -28.673],
        [-44.115, -34.678, -30.405, -25.113, -28.720],
        [-44.186, -34.657, -30.341, -25.084, -28.683]
    ];

    /// <summary>The controllers MeltySynth ignores that MIDI.BSA's General MIDI songs send once through.</summary>
    private static readonly string[] IgnoredKinds = ["CC 70", "CC 98", "CC 99"];

    private static MeltySynthGmRenderer Renderer()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        // The bank is committed (data/GeneralUser-GS/), so a missing one is a broken checkout: it fails, never skips.
        var path = RealAssetPaths.Music.GeneralUserGsBank();
        Assert.NotNull(path);
        Assert.True(File.Exists(path),
            $"GeneralUser GS 2.0.3 BETA is committed at data/GeneralUser-GS/GeneralUser-GS.sf2, but {path} is " +
            "missing: this checkout is broken; restore the file from git.");
        return new MeltySynthGmRenderer(GeneralMidiBank.LoadPinned(path));
    }

    private static Dictionary<string, HmiFile> MidiBsa(bool pinned)
    {
        var arena2 = RealAssetPaths.Classics.Daggerfall();
        Assert.SkipWhen(arena2 is null, RealAssetPaths.SkipMessage("Daggerfall (ARENA2)"));
        var path = Path.Combine(arena2, "MIDI.BSA");
        Assert.SkipWhen(!File.Exists(path), RealAssetPaths.SkipMessage("MIDI.BSA"));
        if (pinned)
        {
            Assert.Equal(MidiBsaSha256, Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path))));
        }

        using var archive = ArchiveReader.Open(path);
        var songs = new Dictionary<string, HmiFile>(StringComparer.Ordinal);
        foreach (var entry in archive.ListFiles())
        {
            var bytes = archive.ReadFile(entry.FullPath);
            Assert.NotNull(bytes);
            songs.Add(entry.Name, HmiFile.Parse(bytes, entry.Name));
        }

        return songs;
    }

    private static HmiPlayback Play(HmiFile song, int masterVolume, HmiLoopExport? loop = null)
    {
        return HmiPlayer.Play(song, song.Select(HmiFile.DefaultDevice), masterVolume, loop ?? HmiLoopExport.Once);
    }

    /// <summary>
    ///     V-GM1 on capture D: OVERSNOW.HMI at master volume 127, once through, each section within the band, and song80,
    ///     the 80 s the C3-B constant was matched on, within 0.25 dB. The drum near miss (the stored drum velocities,
    ///     which the engine scales by the drum volume: mean 32.5 against 27.0 in the design's census) is reported; the
    ///     design accepts that it may stay inside the band.
    /// </summary>
    [Fact]
    public void Oversnow_AtMasterVolume127_IsCaptureDSectionBySection()
    {
        var renderer = Renderer();
        var playback = Play(MidiBsa(true)["OVERSNOW.HMI"], HmiPlayer.DefaultMasterVolume);

        var levels = Levels(renderer, playback.Messages, playback.EndTick, out var render);
        var unscaled = Levels(renderer, DrumsUnscaled(playback), playback.EndTick, out _);

        Report("capture D, master 127", levels, CaptureD);
        Report("near miss, drum velocities unscaled", unscaled, CaptureD);
        TestContext.Current.TestOutputHelper?.WriteLine(Deviations(unscaled, CaptureD).Max(Math.Abs) > Band
            ? "the drum near miss falls outside the band"
            : "the drum near miss stays inside the band: V-GM1 cannot see the drum scaling");
        var matched = levels[Song80] - CaptureD[Song80];
        TestContext.Current.TestOutputHelper?.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"C3-B on this renderer: song80 {matched:+0.000;-0.000} dB from capture D (gate {MatchedBand} dB; outside it, MeltySynthGmRenderer.MatchedGainDb is derived once again from this renderer, -4.5 dB less this offset)"));
        Assert.Empty(render.Dropped);
        Assert.All(Deviations(levels, CaptureD), static d => Assert.InRange(d, -Band, Band));
        Assert.InRange(matched, -MatchedBand, MatchedBand);
    }

    /// <summary>
    ///     V-GM1 with S2b and V-RESET on capture C: OVERSNOW.HMI at master volume 128, its 12 CC 7 of 128 dropped by the
    ///     device stage, so its strings and choir (channels 0, 3, 5) stay at the Init phase's 0, as captured: intro,
    ///     first20, choir and bassoon within the band. Near misses, each outside it on those sections: a device that keeps
    ///     the data bytes of 128 (sent here as 127, which MeltySynth plays within 0.07 dB of the 128 it would read), and
    ///     the render without the Init phase. strings80 and song80 are pinned to their first measurement
    ///     (<see cref="CaptureCFirstMeasurement" />, -2.54 and -1.52 dB): with channels 3 and 5 (the strings, 252 of the
    ///     section's 448 notes) silent in the game and here, what remains is the synthesizers' balance on the other
    ///     instruments, which no band was calibrated for. The first run, which held all six sections to the band, failed
    ///     on those two alone.
    /// </summary>
    [Fact]
    public void Oversnow_AtMasterVolume128_IsCaptureC_AndItsNearMissesAreNot()
    {
        var renderer = Renderer();
        var playback = Play(MidiBsa(true)["OVERSNOW.HMI"], HmiPlayer.LoadedSaveMasterVolume);

        var levels = Levels(renderer, playback.Messages, playback.EndTick, out var render);
        var kept = Levels(renderer, [.. playback.Messages.Select(Kept)], playback.EndTick, out _);
        var noReset = Levels(renderer, [.. playback.Messages.Where(static m => m.Phase != HmiPlayer.InitPhase)],
            playback.EndTick, out _);

        Report("capture C, master 128", levels, CaptureC);
        Report("near miss, data bytes of 128 kept", kept, CaptureC);
        Report("near miss, no Init phase", noReset, CaptureC);
        var deviations = Deviations(levels, CaptureC);
        Assert.Equal(new GmMessageCount("CC 7", 12), Assert.Single(render.Dropped));
        Assert.All(deviations.Take(CaptureCBandSections), static d => Assert.InRange(d, -Band, Band));
        Assert.All(deviations.Skip(CaptureCBandSections).Zip(CaptureCFirstMeasurement),
            static pair => Assert.InRange(pair.First - pair.Second, -FirstMeasurementBand, FirstMeasurementBand));
        Assert.True(Deviations(kept, CaptureC).Take(CaptureCBandSections).Max(Math.Abs) > Band,
            "keeping the data bytes of 128 must leave the band");
        Assert.True(Deviations(noReset, CaptureC).Take(CaptureCBandSections).Max(Math.Abs) > Band,
            "the render without the Init phase must leave the band");
    }

    /// <summary>
    ///     V-LOOP-GM: OVERSNOW.HMI at passes:4, master volume 127, passes 2 to 4 section by section against capture D's
    ///     own passes, which repeat at the 120 Hz timer's loop length within 10 ms, each within V-GM1's band. The far
    ///     miss, the stored stream (the bells alone after the first loop end), must leave it in passes 2 and 3 (it ends
    ///     before pass 4). The jump without its note cut is reported: on OVERSNOW the cut releases one bell, struck on the
    ///     jump's own tick (TestOutput/music-s2-gm-renderer-20261021, receipts/out/review_census.txt), so it is expected
    ///     inside the band, a blind spot of this gate; so are the restore pairs, which replay the state the channels
    ///     already hold (DESIGN.md section 4, V-LOOP-GM). V-JUMP's message comparison sees both, rejecting the no-cut
    ///     and no-restore readings on OVERSNOW (TestOutput/re-batch-20261022/loop-jump).
    /// </summary>
    [Fact]
    public void Oversnow_FourPasses_IsCaptureDPassByPass()
    {
        var renderer = Renderer();
        var song = MidiBsa(true)["OVERSNOW.HMI"];
        var playback = Play(song, HmiPlayer.DefaultMasterVolume, HmiLoopExport.ForPasses(4));
        var stream = Play(song, HmiPlayer.DefaultMasterVolume, HmiLoopExport.Stream);

        var levels = PassLevels(renderer, playback.Messages, playback.EndTick);
        var noCut = PassLevels(renderer, [.. playback.Messages.Where(m => !IsJumpRelease(playback, m))],
            playback.EndTick);
        var streamed = PassLevels(renderer, stream.Messages, stream.EndTick);

        for (var pass = 0; pass < CapturePasses.Length; pass++)
        {
            ReportPass("passes:4", pass + 2, levels[pass], CapturePasses[pass]);
            ReportPass("near miss, no note cut at the jumps", pass + 2, noCut[pass], CapturePasses[pass]);
            ReportPass("far miss, the stored stream", pass + 2, streamed[pass], CapturePasses[pass]);
        }

        TestContext.Current.TestOutputHelper?.WriteLine(Inside(noCut)
            ? "the note-cut near miss stays inside the band: V-LOOP-GM cannot see the jump's note cut on OVERSNOW (V-JUMP's comparison does)"
            : "the note-cut near miss leaves the band");
        Assert.Equal((3, 39_354L), (playback.Jumps, playback.EndTick));
        Assert.True(Inside(levels), "passes 2 to 4 must each be within the band of capture D's");
        Assert.False(Inside(streamed[..2]), "the stored stream must leave the band in passes 2 and 3");
    }

    /// <summary>V-DET with the real bank: two renders write the same bytes; a render at master volume 100 does not.</summary>
    [Fact]
    public void Render_TwoRunsWriteTheSameBytes()
    {
        var renderer = Renderer();
        var song = MidiBsa(false)["OVERSNOW.HMI"];

        var first = Digest(renderer, Play(song, HmiPlayer.DefaultMasterVolume));
        var second = Digest(renderer, Play(song, HmiPlayer.DefaultMasterVolume));
        var quieter = Digest(renderer, Play(song, 100));

        Assert.Equal(first, second);
        Assert.NotEqual(first, quieter);
    }

    /// <summary>
    ///     V-GM2's survey on the product's synthesizer: the 71 General MIDI songs and 21.HMI render once through at master
    ///     volume 127, and only GDAY___D and GDUNGN4 send controllers MeltySynth ignores besides CC 70. Exactly one song
    ///     reaches the 256-voice limit, where MeltySynth takes a sounding voice for a new note (the render line and the
    ///     receipt say so): GDNGN11, whose channel 6 holds the sustain pedal (CC 64) from tick 4,029 to 6,176 over all 161
    ///     of its notes, each playing on GeneralUser GS's stereo pairs, though no more than 13 notes are ever held at
    ///     once; the next song peaks at 154 voices (D7). The design assumed no song would reach it; BMT cycle 28's first
    ///     run measured this one (TestOutput/gm-triage-20261022). Each song's levels, voices, re-strikes and tail are
    ///     reported, not gated (the songs whose tail runs to the 10 s limit are listed): the design's reference for this
    ///     survey is FluidSynth, dev-only.
    /// </summary>
    [Fact]
    public void GeneralMidiSongs_RenderOnceThrough_Survey()
    {
        var renderer = Renderer();
        var songs = MidiBsa(false);
        var generalMidi = songs.Keys.Where(static name => DaggerfallSongDevices.Classify(name).Class != DaggerfallSongDeviceClass.Fm)
            .Order(StringComparer.Ordinal).ToList();
        var nrpn = new List<string>();
        var limited = new List<string>();
        var voiceLimited = new List<string>();

        foreach (var name in generalMidi)
        {
            var playback = Play(songs[name], HmiPlayer.DefaultMasterVolume);
            var render = renderer.Render(playback.Messages, playback.EndTick, new NullSink(),
                TestContext.Current.CancellationToken);

            Assert.Empty(render.Dropped);
            Assert.All(render.Ignored, static i => Assert.Contains(i.Kind, IgnoredKinds));
            if (render.PolyphonyLimitReached)
            {
                voiceLimited.Add(name);
            }

            if (render.Ignored.Any(static i => i.Kind is "CC 98" or "CC 99"))
            {
                nrpn.Add(name);
            }

            if (render.TailEnd == GmTailEnd.Limit)
            {
                limited.Add(name);
            }

            TestContext.Current.TestOutputHelper?.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{name}: {render.SongSeconds:F3} s + {render.TailSeconds:F3} s ({render.TailEnd}), RMS {render.RmsDbfs:F2} dBFS, peak {render.PeakDbfs:F2} dBFS, {render.SamplesBeyondFullScale} beyond full scale, polyphony {render.PolyphonyPeak}, re-struck {render.RestruckNotes}, ignored {string.Join(", ", render.Ignored.Select(static i => i.Kind + " x" + i.Count.ToString(CultureInfo.InvariantCulture)))}"));
        }

        TestContext.Current.TestOutputHelper?.WriteLine("tails at the 10 s limit: " +
                                                        (limited.Count == 0 ? "none" : string.Join(", ", limited)));
        TestContext.Current.TestOutputHelper?.WriteLine("at the 256-voice limit: " +
                                                        (voiceLimited.Count == 0 ? "none" : string.Join(", ", voiceLimited)));
        Assert.Equal(72, generalMidi.Count);
        string[] nrpnSongs = ["GDAY___D.HMI", "GDUNGN4.HMI"];
        Assert.Equal(nrpnSongs, nrpn);
        string[] voiceLimitedSongs = ["GDNGN11.HMI"];
        Assert.Equal(voiceLimitedSongs, voiceLimited);
    }

    /// <summary>
    ///     S2b's census over MIDI.BSA at master volume 128: the messages the device stage drops (the stage a render
    ///     counts), by kind, once through and straight through, read from the playback alone.
    /// </summary>
    [Theory]
    [InlineData(false, 1_952, 284)]
    [InlineData(true, 1_954, 284)]
    public void MasterVolume128_DropCensus(bool stream, int volumes, int drumNotes)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var songs = MidiBsa(true);

        var dropped = songs.Values
            .SelectMany(song => Play(song, HmiPlayer.LoadedSaveMasterVolume, stream ? HmiLoopExport.Stream : null).Messages)
            .Where(static m => !GmDeviceStage.Passes(m.Bytes))
            .GroupBy(static m => GmDeviceStage.Describe(m.Bytes), StringComparer.Ordinal)
            .ToDictionary(static g => g.Key, static g => g.Count(), StringComparer.Ordinal);

        Assert.Equal(131, songs.Count);
        Assert.Equal(new Dictionary<string, int>(StringComparer.Ordinal) { ["CC 7"] = volumes, ["drum note-on"] = drumNotes },
            dropped);
    }

    /// <summary>A section's level less the capture's, per section.</summary>
    private static double[] Deviations(double[] levels, double[] capture)
    {
        return [.. levels.Select((level, i) => level - capture[i])];
    }

    /// <summary>
    ///     Whether every section of every pass lies within the band of capture D's same pass; a section the render does
    ///     not reach (NaN) does not.
    /// </summary>
    private static bool Inside(double[][] levels)
    {
        for (var pass = 0; pass < levels.Length; pass++)
        {
            foreach (var deviation in Deviations(levels[pass], CapturePasses[pass]))
            {
                if (double.IsNaN(deviation) || Math.Abs(deviation) > Band)
                {
                    return false;
                }
            }
        }

        return true;
    }

    private static void Report(string label, double[] levels, double[] capture)
    {
        TestContext.Current.TestOutputHelper?.WriteLine(label + ": " + string.Join("; ", Sections.Select((s, i) =>
            string.Create(CultureInfo.InvariantCulture, $"{s.Name} {levels[i]:F3} ({levels[i] - capture[i]:+0.000;-0.000})"))));
    }

    private static void ReportPass(string label, int pass, double[] levels, double[] capture)
    {
        TestContext.Current.TestOutputHelper?.WriteLine(label + ", pass " + pass.ToString(CultureInfo.InvariantCulture) +
            ": " + string.Join("; ", PassSections.Select((s, i) => string.Create(CultureInfo.InvariantCulture,
                $"{s.Name} {levels[i]:F3} ({levels[i] - capture[i]:+0.000;-0.000})"))));
    }

    /// <summary>The message as a device that keeps a data byte of 128 would play it: each such byte sent as 127.</summary>
    private static HmiPlayedMessage Kept(HmiPlayedMessage message)
    {
        if (GmDeviceStage.Passes(message.Bytes))
        {
            return message;
        }

        var bytes = (byte[])message.Bytes.Clone();
        for (var i = 1; i < bytes.Length; i++)
        {
            if (bytes[i] == 0x80)
            {
                bytes[i] = 0x7F;
            }
        }

        return message with { Bytes = bytes };
    }

    /// <summary>
    ///     A velocity-0 note-on a jump sends: its note cut (the engine's CC 108), sent by the FE 15 a pass jumps from,
    ///     before the restore pairs.
    /// </summary>
    private static bool IsJumpRelease(HmiPlayback playback, HmiPlayedMessage message)
    {
        return message is { Phase: HmiPlayer.TrackPhase, Bytes: [var status, _, 0] } && (status & 0xF0) == 0x90 &&
               playback.PlayedEvents[(int)message.Order].Event.Kind == HmiEventKind.GlobalLoopEnd;
    }

    /// <summary>The playback with every drum note at its stored velocity, which the engine scales by the drum volume.</summary>
    private static HmiPlayedMessage[] DrumsUnscaled(HmiPlayback playback)
    {
        return
        [
            .. playback.Messages.Select(m => m is { Phase: HmiPlayer.TrackPhase, Sub: 0, Bytes: [0x99, _, _] } &&
                                             playback.PlayedEvents[(int)m.Order].Event is { Kind: HmiEventKind.NoteOn } note
                ? m with { Bytes = [0x99, note.Data1, note.Data2] }
                : m)
        ];
    }

    private static double[] Levels(GmRenderer renderer, IReadOnlyList<HmiPlayedMessage> messages, long endTick,
        out GmRender render)
    {
        var sink = new SectionSink();
        render = renderer.Render(messages, endTick, sink, TestContext.Current.CancellationToken);
        return sink.MeasuredLevels();
    }

    /// <summary>Passes 2 to 4's section levels (<see cref="PassSink" />).</summary>
    private static double[][] PassLevels(GmRenderer renderer, IReadOnlyList<HmiPlayedMessage> messages, long endTick)
    {
        var sink = new PassSink();
        renderer.Render(messages, endTick, sink, TestContext.Current.CancellationToken);
        return sink.MeasuredLevels();
    }

    private static string Digest(GmRenderer renderer, HmiPlayback playback)
    {
        using var stream = new MemoryStream();
        var writer = new MusicWaveWriter(stream, MusicSampleFormat.Pcm16);
        renderer.Render(playback.Messages, playback.EndTick, writer, TestContext.Current.CancellationToken);
        writer.Complete();
        return Convert.ToHexStringLower(SHA256.HashData(stream.ToArray()));
    }

    /// <summary>The frame a second of song time begins at.</summary>
    private static long FrameAt(double seconds)
    {
        return (long)Math.Round(seconds * GmRenderer.SampleRate);
    }

    /// <summary>Each section's energy, summed as the frames arrive: 10 log10 of the mean square over both channels.</summary>
    private sealed class SectionSink : IGmRenderSink
    {
        private readonly double[] _energy = new double[Sections.Length];
        private long _frame;

        public void Write(ReadOnlySpan<float> left, ReadOnlySpan<float> right)
        {
            for (var i = 0; i < left.Length; i++, _frame++)
            {
                var energy = ((double)left[i] * left[i]) + ((double)right[i] * right[i]);
                for (var s = 0; s < Sections.Length; s++)
                {
                    if (_frame >= FrameAt(Sections[s].From) && _frame < FrameAt(Sections[s].To))
                    {
                        _energy[s] += energy;
                    }
                }
            }
        }

        public double[] MeasuredLevels()
        {
            Assert.True(_frame >= FrameAt(80), "the render covers the sections");
            return
            [
                .. Sections.Select((s, i) => 10 * Math.Log10(_energy[i] / (2.0 * (FrameAt(s.To) - FrameAt(s.From)))))
            ];
        }
    }

    /// <summary>
    ///     The energy of passes 2 to 4's sections, summed as the frames arrive: pass k's section [from, to) of pass-1
    ///     song time lies (k - 1) x 9,835 ticks later in the render. A section the render does not reach is NaN.
    /// </summary>
    private sealed class PassSink : IGmRenderSink
    {
        private readonly long[] _from;
        private readonly long[] _to;
        private readonly double[] _energy;
        private long _frame;

        public PassSink()
        {
            var windows = CapturePasses.Length * PassSections.Length;
            _from = new long[windows];
            _to = new long[windows];
            _energy = new double[windows];
            for (var pass = 0; pass < CapturePasses.Length; pass++)
            {
                var shift = GmRenderer.TicksToFrames((pass + 1) * PassTicks);
                for (var s = 0; s < PassSections.Length; s++)
                {
                    _from[(pass * PassSections.Length) + s] = shift + FrameAt(PassSections[s].From);
                    _to[(pass * PassSections.Length) + s] = shift + FrameAt(PassSections[s].To);
                }
            }
        }

        public void Write(ReadOnlySpan<float> left, ReadOnlySpan<float> right)
        {
            for (var i = 0; i < left.Length; i++, _frame++)
            {
                var energy = ((double)left[i] * left[i]) + ((double)right[i] * right[i]);
                for (var window = 0; window < _energy.Length; window++)
                {
                    if (_frame >= _from[window] && _frame < _to[window])
                    {
                        _energy[window] += energy;
                    }
                }
            }
        }

        public double[][] MeasuredLevels()
        {
            var levels = new double[CapturePasses.Length][];
            for (var pass = 0; pass < levels.Length; pass++)
            {
                levels[pass] = new double[PassSections.Length];
                for (var s = 0; s < PassSections.Length; s++)
                {
                    var window = (pass * PassSections.Length) + s;
                    levels[pass][s] = _frame >= _to[window]
                        ? 10 * Math.Log10(_energy[window] / (2.0 * (_to[window] - _from[window])))
                        : double.NaN;
                }
            }

            return levels;
        }
    }

    private sealed class NullSink : IGmRenderSink
    {
        public void Write(ReadOnlySpan<float> left, ReadOnlySpan<float> right)
        {
            // The survey reads the render's own measurements.
        }
    }
}
