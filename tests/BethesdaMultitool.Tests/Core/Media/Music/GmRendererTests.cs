using BethesdaMultitool.Core.Formats.Audio;
using BethesdaMultitool.Core.Media.Music;
using BethesdaMultitool.Tests.Core.Formats.Audio;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Media.Music;

/// <summary>
///     The General MIDI renderer (<see cref="GmRenderer" />, <see cref="MeltySynthGmRenderer" />) on a synthetic bank
///     built in the test (<see cref="SoundFontTestBank" />): the tick-to-frame rule, the order and timing the messages
///     play in, the device stage, the music-start reset, the span and the tail, determinism (V-DET of
///     TestOutput/quiet-music-investigation-20261020/DESIGN.md section 4), the settings the synthesizer is actually
///     given (its level, its voices, its reverb), the bank's drum preset, the re-strikes and what MeltySynth ignores.
///     Each test states the near miss it rules out.
/// </summary>
public sealed class GmRendererTests
{
    private static readonly byte[] Claim = [0x00, 0xB0, 0x69, 0x01];

    /// <summary>The bank, built once: the renderers share it, as the shipped one is shared.</summary>
    private static readonly GeneralMidiBank Bank = SoundFontTestBank.Bank();

    /// <summary>
    ///     A tick is round(tick x 367.5) frames, half up. Near miss: rounding half to even puts tick 3 (1,102.5) at 1,102.
    /// </summary>
    [Theory]
    [InlineData(0L, 0L)]
    [InlineData(1L, 368L)]
    [InlineData(2L, 735L)]
    [InlineData(3L, 1_103L)]
    [InlineData(120L, 44_100L)]
    [InlineData(9_849L, 3_619_508L)]
    public void TicksToFrames_IsTheTickTimes367Point5_RoundedHalfUp(long tick, long frame)
    {
        Assert.Equal(frame, GmRenderer.TicksToFrames(tick));
    }

    /// <summary>
    ///     V-DET: two renders of one playback write the same bytes, each from a fresh synthesizer; a render at another
    ///     master volume does not, so the comparison can fail; and the file holds every frame the render reports.
    ///     (VECTOR.HMI would not do: its melody channel sends no CC 7 after the music-start reset's 0 and its drums play
    ///     at the fresh drum volume's velocity 0, so it renders silent at every master volume.)
    /// </summary>
    [Fact]
    public void Render_TwoRunsWriteTheSameBytes()
    {
        var song = HmiFile.Parse(Tone(volumeAt: 0), "TONE.HMI");

        var first = Wave(song, HmiPlayer.DefaultMasterVolume, out var render);
        var second = Wave(song, HmiPlayer.DefaultMasterVolume, out _);
        var quieter = Wave(song, 100, out _);

        Assert.Equal(first, second);
        Assert.NotEqual(first, quieter);
        Assert.Equal(MusicWaveWriter.Pcm16HeaderLength + (4 * render.Frames), first.Length);
    }

    /// <summary>
    ///     The messages play in the .mid writer's merge order (tick, phase, order, place), not in the order they are
    ///     handed over: a release and a new strike of the same key on one tick play release first, so the new note
    ///     sounds. The release's order (5) is above the strike's (2), so only the phase puts it first. Near misses: in
    ///     the order given (the strike first), or by tick and order alone, the release would end the new note at once.
    /// </summary>
    [Fact]
    public void Render_PlaysTheMidWritersMergeOrder()
    {
        HmiPlayedMessage[] messages =
        [
            new(0, HmiPlayer.TrackPhase, 0, 0, [0xB0, 0x07, 0x64]),
            new(0, HmiPlayer.TrackPhase, 1, 0, [0x90, 0x3C, 0x64]),
            new(60, HmiPlayer.TrackPhase, 2, 0, [0x90, 0x3C, 0x64]),
            new(60, HmiPlayer.ReleasePhase, 5, 0, [0x90, 0x3C, 0x00]),
            new(120, HmiPlayer.StopPhase, 1, 0, [0x90, 0x3C, 0x00])
        ];
        var sink = new CollectingSink();

        new MeltySynthGmRenderer(Bank).Render(messages, 120, sink, TestContext.Current.CancellationToken);

        // The direct sound peaks near 0.04 (sample 0.49, velocity and CC 7 100 each about -4 dB, master 0.298, center
        // pan -3 dB); the first note's reverb tail, 0.3 s after its release, is far under the threshold.
        Assert.True(sink.Peak(Seconds(0.8), Seconds(1)) > 0.015, "the note struck on the release's tick sounds");
    }

    /// <summary>A message later than the play's end has nowhere to go: refused, not dropped.</summary>
    [Fact]
    public void Render_RefusesAMessageAfterTheEnd()
    {
        HmiPlayedMessage[] messages = [new(121, HmiPlayer.StopPhase, 0, 0, [0x90, 0x3C, 0x00])];

        Assert.Throws<ArgumentException>(() => new MeltySynthGmRenderer(Bank).Render(messages, 120, new CollectingSink(),
            TestContext.Current.CancellationToken));
    }

    /// <summary>
    ///     The loop count reaches the render: the song's frames end at the play's stop tick, VECTOR's FE 15 at 720 once
    ///     through, 1,440 at passes:2, 2,160 at passes:3 (its loop runs from tick 0): 264,600, 529,200 and 793,800
    ///     frames at 367.5 a tick. Near miss: a render of the stored stream would run to 726; a render refuses the
    ///     stream.
    /// </summary>
    [Theory]
    [InlineData(1, 720L, 264_600L)]
    [InlineData(2, 1_440L, 529_200L)]
    [InlineData(3, 2_160L, 793_800L)]
    public void Render_TheSongsFramesFollowTheLoopCount(int passes, long endTick, long songFrames)
    {
        var song = HmiFile.Parse(HmiMidiConverterTests.Vector(), "VECTOR.HMI");
        var request = new HmiRenderRequest(HmiFile.DefaultDevice, HmiPlayer.DefaultMasterVolume,
            HmiLoopExport.ForPasses(passes), MusicSampleFormat.Pcm16);
        var sink = new CollectingSink();

        var rendering = HmiMusicExport.Render(song, request, new MeltySynthGmRenderer(Bank), sink,
            TestContext.Current.CancellationToken);

        Assert.Equal(endTick, rendering.Playback.EndTick);
        Assert.Equal(songFrames, rendering.Render.SongFrames);
        Assert.Equal(rendering.Render.Frames, sink.Frames);
        var stream = new HmiRenderRequest(HmiFile.DefaultDevice, HmiPlayer.DefaultMasterVolume, HmiLoopExport.Stream,
            MusicSampleFormat.Pcm16);
        var refusal = Assert.Throws<InvalidOperationException>(() => HmiMusicExport.Render(song, stream,
            new MeltySynthGmRenderer(Bank), new CollectingSink(), TestContext.Current.CancellationToken));
        Assert.Equal(HmiMusicExport.StreamRefusal, refusal.Message);
    }

    /// <summary>
    ///     The device stage drops a channel message carrying a data byte of 0x80 or more and passes everything else,
    ///     SysEx included. Near miss: a stage that dropped every CC 7 would drop the CC 7 of 127 too.
    /// </summary>
    [Theory]
    [InlineData(new byte[] { 0xB0, 0x07, 0x80 }, false, "CC 7")]
    [InlineData(new byte[] { 0xB0, 0x07, 0x7F }, true, "CC 7")]
    [InlineData(new byte[] { 0x99, 0x24, 0x80 }, false, "drum note-on")]
    [InlineData(new byte[] { 0x99, 0x24, 0x7F }, true, "drum note-on")]
    [InlineData(new byte[] { 0x92, 0x3C, 0x64 }, true, "note-on")]
    [InlineData(new byte[] { 0xC1, 0x80 }, false, "program change")]
    [InlineData(new byte[] { 0xE0, 0x00, 0x40 }, true, "pitch bend")]
    [InlineData(new byte[] { 0xF0, 0x80, 0x10 }, true, "SysEx")]
    public void DeviceStage_DropsOnlyAMessageCarryingADataByteOf128(byte[] message, bool passes, string kind)
    {
        Assert.Equal(passes, GmDeviceStage.Passes(message));
        Assert.Equal(kind, GmDeviceStage.Describe(message));
    }

    /// <summary>
    ///     S2b with V-RESET: at master volume 128 a channel whose only CC 7 is 127 stays at the music-start reset's 0, as
    ///     capture C shows for OVERSNOW's strings: the engine sends 0x80, the device stage drops it, and the channel is
    ///     silent. Near misses: at 127 the channel sounds; at 128 without the Init phase it sounds at MeltySynth's own
    ///     default volume, 100.
    /// </summary>
    [Fact]
    public void MasterVolume128_LeavesAChannelWhoseOnlyVolumeIs127_AtTheResetsZero()
    {
        var song = HmiFile.Parse(Tone(volumeAt: 0), "TONE.HMI");
        var selection = song.Select(HmiFile.DefaultDevice);
        var at127 = HmiPlayer.Play(song, selection, 127);
        var at128 = HmiPlayer.Play(song, selection, HmiPlayer.LoadedSaveMasterVolume);

        var loud = Render(at127.Messages, at127.EndTick, out _);
        var silent = Render(at128.Messages, at128.EndTick, out var render);
        var noReset = Render([.. at128.Messages.Where(static m => m.Phase != HmiPlayer.InitPhase)], at128.EndTick, out _);

        Assert.Contains(at128.Messages, static m => m.Bytes is [0xB0, 0x07, 0x80]);
        Assert.Equal(new GmMessageCount("CC 7", 1), Assert.Single(render.Dropped));
        Assert.True(loud.Peak(0, Seconds(1)) > 0.01);
        Assert.Equal(0d, silent.Peak(0, silent.Frames));
        Assert.True(noReset.Peak(0, Seconds(1)) > 0.01);
    }

    /// <summary>
    ///     V-RESET on General MIDI: a channel whose first note comes before its first CC 7 is silent until that CC 7,
    ///     since the music-start reset leaves its volume at 0 (MeltySynth's CC 121 keeps CC 7). Near miss: without the
    ///     Init phase it sounds from its first note, at MeltySynth's default volume 100.
    /// </summary>
    [Fact]
    public void InitPhase_KeepsAChannelSilentUntilItsFirstVolume()
    {
        var song = HmiFile.Parse(Tone(volumeAt: 60), "LATE.HMI");
        var playback = HmiPlayer.Play(song, song.Select(HmiFile.DefaultDevice));

        var faithful = Render(playback.Messages, playback.EndTick, out _);
        var noReset = Render([.. playback.Messages.Where(static m => m.Phase != HmiPlayer.InitPhase)],
            playback.EndTick, out _);

        Assert.Equal(45, playback.Messages.Count(static m => m.Phase == HmiPlayer.InitPhase));
        Assert.Equal(0d, faithful.Peak(0, Seconds(0.5)));
        Assert.True(faithful.Peak(Seconds(0.6), Seconds(1)) > 0.01, "the channel sounds after its CC 7");
        Assert.True(noReset.Peak(0, Seconds(0.5)) > 0.01, "without the reset the channel plays at volume 100");
    }

    /// <summary>
    ///     A message takes effect at the first 64-frame block starting at or after its frame (the timing rule every
    ///     receipt states): a note-on at tick 1, frame 368, sounds from the block at 384, and nothing sounds before it.
    ///     Near misses: a sample-exact onset would sound from 368, in the block before; one block late would leave 384
    ///     to 447 silent.
    /// </summary>
    [Fact]
    public void Timing_AMessageTakesEffectAtTheNextBlock()
    {
        HmiPlayedMessage[] messages =
        [
            At(0, 0, [0xB0, 0x07, 0x7F]), At(1, 1, [0x90, 0x3C, 0x7F]), At(60, 2, [0x90, 0x3C, 0x00])
        ];

        var sink = Render(messages, 120, out _);

        Assert.Equal(0d, sink.Peak(0, 384));
        Assert.True(sink.Peak(384, 448) > 0.01, "the note sounds in the block that starts at frame 384");
    }

    /// <summary>
    ///     The level the synthesizer is given is C3-B's, MeltySynth's 0.5 less 4.5 dB (owner decision D3), not only the
    ///     one the description prints: one held note at key 60, velocity 127, CC 7 127 and no reverb send peaks at what
    ///     MeltySynth 2.4.1's arithmetic gives it (Voice.cs:96-97 a note gain of 1 at velocity 127; :199-202 the
    ///     channel's volume times expression, squared, both 16,256 of 16,383 here, Channel.cs:43-46 and :95-98; :209-223
    ///     the centre pan's right channel, the sine of pi / 200 x (100 x 8,192 / 16,383); the envelope 1 while held)
    ///     times the sample's 16,000 of 32,768, within 0.05 dB. Near miss: MeltySynth's own 0.5 is 4.5 dB louder.
    /// </summary>
    [Fact]
    public void Level_IsMeltySynthsDefaultLess4Point5Db()
    {
        HmiPlayedMessage[] messages =
        [
            At(0, 0, [0xB0, 0x5B, 0x00]), At(0, 1, [0xB0, 0x07, 0x7F]), At(0, 2, [0x90, 0x3C, 0x7F]),
            At(60, 3, [0x90, 0x3C, 0x00])
        ];

        var sink = Render(messages, 120, out _);

        var channel = Math.Pow(16_256.0 / 16_383.0, 4);
        var right = Math.Sin(Math.PI / 200 * (100 * 8_192.0 / 16_383.0));
        var expected = 0.5 * Math.Pow(10, -4.5 / 20) * channel * right * (16_000.0 / 32_768.0);
        Assert.Equal(0d, 20 * Math.Log10(sink.Peak(Seconds(0.1), Seconds(0.4)) / expected), 0.05);
    }

    /// <summary>
    ///     The synthesizer holds 256 voices (FluidSynth's default, so a comparison with the captures has no voice-stealing
    ///     confound): a chord of 100 or 255 notes sounds every voice, under the limit; 256 notes reach it, where another
    ///     would take a sounding voice, and the render says so. Near miss: MeltySynth's own 64 would stop the chords at
    ///     64 and reach the limit there.
    /// </summary>
    [Theory]
    [InlineData(100, false)]
    [InlineData(255, false)]
    [InlineData(256, true)]
    public void Polyphony_HoldsTwoHundredFiftySixVoices(int notes, bool limitReached)
    {
        var messages = new List<HmiPlayedMessage> { At(0, 0, [0xB0, 0x5B, 0x00]), At(0, 1, [0xB1, 0x5B, 0x00]) };
        for (var i = 0; i < notes; i++)
        {
            messages.Add(At(0, 2 + i, [(byte)(0x90 | (i / 128)), (byte)(i % 128), 0x64]));
        }

        messages.Add(At(6, 2 + notes, [0xB0, 0x7B, 0x00]));
        messages.Add(At(6, 3 + notes, [0xB1, 0x7B, 0x00]));

        Render(messages, 12, out var render);

        Assert.Equal(notes, render.PolyphonyPeak);
        Assert.Equal(limitReached, render.PolyphonyLimitReached);
    }

    /// <summary>
    ///     Reverb and chorus run (the songs send CC 91 and CC 93): after a note with a full reverb send has stopped, the
    ///     reverb's tail still sounds, while with the send at 0 the output is exactly silent. Near miss: a synthesizer
    ///     made without reverb and chorus is silent in both.
    /// </summary>
    [Fact]
    public void Reverb_SoundsAfterTheNoteStops()
    {
        var wet = Render(Note(0x5B, 0x7F), 24, out _);
        var dry = Render(Note(0x5B, 0x00), 24, out _);

        Assert.True(wet.Peak(Seconds(0.25), Seconds(0.5)) > 1e-5, "the reverb's tail sounds after the note");
        Assert.Equal(0d, dry.Peak(Seconds(0.25), Seconds(0.5)));
    }

    /// <summary>
    ///     Channel 9 plays the bank's drum preset (128:0), whose sample has half the melody's period: 200 rising zero
    ///     crossings in 6,400 frames at key 60, a period of <see cref="SoundFontTestBank.DrumPeriod" />. Near miss: with
    ///     no drum preset MeltySynth falls back to its default preset, the melody, whose 64-frame period gives 100.
    /// </summary>
    [Fact]
    public void Drums_PlayTheBanksDrumPreset()
    {
        HmiPlayedMessage[] messages =
        [
            At(0, 0, [0xB9, 0x5B, 0x00]), At(0, 1, [0xB9, 0x07, 0x7F]), At(0, 2, [0x99, 0x3C, 0x7F]),
            At(60, 3, [0x99, 0x3C, 0x00])
        ];

        var sink = Render(messages, 120, out _);

        var start = Seconds(0.1);
        Assert.Equal(6_400 / SoundFontTestBank.DrumPeriod, sink.RisingCrossings(start, start + 6_400));
    }

    /// <summary>
    ///     A note struck again while it is held keeps both voices in MeltySynth (FluidSynth would release the first), and
    ///     the render counts the re-strike: two voices, one re-strike. Near miss: released between the strikes, the key
    ///     is struck afresh, one voice at a time and no re-strike.
    /// </summary>
    [Theory]
    [InlineData(false, 1, 2)]
    [InlineData(true, 0, 1)]
    public void Restrikes_AreCountedAndKeepTheirFirstVoice(bool releasedBetween, int restruck, int voices)
    {
        var messages = new List<HmiPlayedMessage> { At(0, 0, [0xB0, 0x5B, 0x00]), At(0, 1, [0x90, 0x3C, 0x64]) };
        if (releasedBetween)
        {
            messages.Add(At(6, 2, [0x90, 0x3C, 0x00]));
        }

        messages.Add(At(12, 3, [0x90, 0x3C, 0x64]));
        messages.Add(At(24, 4, [0x90, 0x3C, 0x00]));

        Render(messages, 36, out var render);

        Assert.Equal(restruck, render.RestruckNotes);
        Assert.Equal(voices, render.PolyphonyPeak);
    }

    /// <summary>
    ///     The release tail ends after 0.5 s in a row below -90 dBFS, its last 22,050 frames all below and the frame
    ///     before them not; a 100 s release holds it to the 10 s limit. Near miss: ending at the first quiet frame would
    ///     leave no 0.5 s of quiet.
    /// </summary>
    [Fact]
    public void Tail_EndsAfterHalfASecondBelowMinus90Dbfs_OrAtTenSeconds()
    {
        var tone = HmiFile.Parse(Tone(volumeAt: 0), "TONE.HMI");
        var played = HmiPlayer.Play(tone, tone.Select(HmiFile.DefaultDevice));
        var sink = Render(played.Messages, played.EndTick, out var render);
        var pad = HmiFile.Parse(Tone(volumeAt: 0, program: 1), "PAD.HMI");
        var padPlayed = HmiPlayer.Play(pad, pad.Select(HmiFile.DefaultDevice));
        Render(padPlayed.Messages, padPlayed.EndTick, out var padRender);

        Assert.Equal(GmTailEnd.Quiet, render.TailEnd);
        Assert.InRange(render.TailFrames, GmRenderer.QuietFrames, GmRenderer.MaximumTailFrames - 1);
        var floor = Math.Pow(10, GmRenderer.QuietFloorDbfs / 20);
        Assert.True(sink.Peak(sink.Frames - GmRenderer.QuietFrames, sink.Frames) < floor);
        Assert.True(sink.Peak(sink.Frames - GmRenderer.QuietFrames - 1, sink.Frames - GmRenderer.QuietFrames) >= floor);
        Assert.Equal(GmTailEnd.Limit, padRender.TailEnd);
        Assert.Equal(GmRenderer.MaximumTailFrames, padRender.TailFrames);
    }

    /// <summary>
    ///     What MeltySynth has no handler for is counted, not hidden: an NRPN select (CC 98, which GDAY___D and GDUNGN4
    ///     send) is ignored; a reverb send (CC 91) is not. Near miss: counting every controller would count CC 91.
    /// </summary>
    [Fact]
    public void Ignored_CountsWhatMeltySynthHasNoHandlerFor()
    {
        var song = HmiFile.Parse(HmiSongFixture.Build([
            new HmiSongFixture.Track
            {
                Channel = 0,
                Events =
                [
                    .. Claim, 0x00, 0xB0, 0x07, 0x64, 0x00, 0xB0, 0x5B, 0x28, 0x00, 0xB0, 0x62, 0x10, 0x00, 0x90, 0x3C,
                    0x64, 0x3B, 0x3C, 0xFF, 0x2F, 0x00
                ]
            }
        ], controllers: [0, 7, 10, 91, 93, 98, 0x68, 0x69]), "NRPN.HMI");
        var playback = HmiPlayer.Play(song, song.Select(HmiFile.DefaultDevice));

        Render(playback.Messages, playback.EndTick, out var render);

        Assert.Equal(new GmMessageCount("CC 98", 1), Assert.Single(render.Ignored));
        Assert.Equal(1, render.MessagesIgnored);
        Assert.Equal(playback.Messages.Count, render.MessagesSent);
    }

    /// <summary>The polyphony peak counts the voices sounding together: one, then a three-note chord.</summary>
    [Fact]
    public void PolyphonyPeak_CountsTheVoicesSoundingTogether()
    {
        var single = HmiFile.Parse(Tone(volumeAt: 0), "TONE.HMI");
        var chord = HmiFile.Parse(HmiSongFixture.Build([
            new HmiSongFixture.Track
            {
                Channel = 0,
                Events =
                [
                    .. Claim, 0x00, 0xB0, 0x07, 0x64, 0x00, 0x90, 0x3C, 0x64, 0x3B, 0x00, 0x90, 0x40, 0x64, 0x3B, 0x00,
                    0x90, 0x43, 0x64, 0x3B, 0x3C, 0xFF, 0x2F, 0x00
                ]
            }
        ]), "CHORD.HMI");

        Render(HmiPlayer.Play(single, single.Select(HmiFile.DefaultDevice)), out var one);
        Render(HmiPlayer.Play(chord, chord.Select(HmiFile.DefaultDevice)), out var three);

        Assert.Equal(1, one.PolyphonyPeak);
        Assert.Equal(3, three.PolyphonyPeak);
    }

    /// <summary>
    ///     The renderer is the pinned package (MeltySynth 2.4.1, the version its receipts name) and describes the
    ///     settings the design fixes: 256 voices, reverb and chorus, and the C3-B master volume 4.5 dB under MeltySynth's
    ///     0.5. The tests above hold the synthesizer itself to them (level, voices, reverb).
    /// </summary>
    [Fact]
    public void Renderer_IsThePinnedMeltySynthWithTheDesignsSettings()
    {
        var description = new MeltySynthGmRenderer(Bank).Description;

        Assert.Equal(new Version(2, 4, 1, 0), typeof(MeltySynth.Synthesizer).Assembly.GetName().Version);
        Assert.Equal(("MeltySynth", "2.4.1", 256, true), (description.Synthesizer, description.Version,
            description.MaximumPolyphony, description.ReverbAndChorus));
        Assert.Equal(-4.5, 20 * Math.Log10(description.MasterGain / MeltySynthGmRenderer.DefaultMasterVolume), 5);
        Assert.Equal(SoundFontTestBank.Name, description.Bank.Name);
    }

    /// <summary>
    ///     A one-track song on channel 0: a claim, program <paramref name="program" />, note 60 at velocity 100 held 119
    ///     ticks, the end at 120, and one CC 7: 127 before the note when <paramref name="volumeAt" /> is 0, else 100 at
    ///     tick <paramref name="volumeAt" />, after the note began.
    /// </summary>
    private static byte[] Tone(int volumeAt, byte program = 0)
    {
        byte[] events = volumeAt == 0
            ?
            [
                .. Claim, 0x00, 0xB0, 0x07, 0x7F, 0x00, 0xC0, program, 0x00, 0x90, 0x3C, 0x64, 0x77, 0x78, 0xFF, 0x2F,
                0x00
            ]
            :
            [
                .. Claim, 0x00, 0xC0, program, 0x00, 0x90, 0x3C, 0x64, 0x77, (byte)volumeAt, 0xB0, 0x07, 0x64,
                (byte)(120 - volumeAt), 0xFF, 0x2F, 0x00
            ];
        return HmiSongFixture.Build([new HmiSongFixture.Track { Channel = 0, Events = events }]);
    }

    /// <summary>
    ///     One note at key 60, velocity 127, CC 7 127, controller <paramref name="controller" /> set to
    ///     <paramref name="value" /> first; released at tick 12 (0.1 s).
    /// </summary>
    private static HmiPlayedMessage[] Note(byte controller, byte value)
    {
        return
        [
            At(0, 0, [0xB0, controller, value]), At(0, 1, [0xB0, 0x07, 0x7F]), At(0, 2, [0x90, 0x3C, 0x7F]),
            At(12, 3, [0x90, 0x3C, 0x00])
        ];
    }

    /// <summary>A message a track event sends at <paramref name="tick" />, in play order <paramref name="order" />.</summary>
    private static HmiPlayedMessage At(long tick, long order, byte[] bytes)
    {
        return new HmiPlayedMessage(tick, HmiPlayer.TrackPhase, order, 0, bytes);
    }

    private static byte[] Wave(HmiFile song, int masterVolume, out GmRender render)
    {
        using var stream = new MemoryStream();
        var writer = new MusicWaveWriter(stream, MusicSampleFormat.Pcm16);
        var request = new HmiRenderRequest(HmiFile.DefaultDevice, masterVolume, HmiLoopExport.Once,
            MusicSampleFormat.Pcm16);
        render = HmiMusicExport.Render(song, request, new MeltySynthGmRenderer(Bank), writer,
            TestContext.Current.CancellationToken).Render;
        writer.Complete();
        return stream.ToArray();
    }

    private static CollectingSink Render(IReadOnlyList<HmiPlayedMessage> messages, long endTick, out GmRender render)
    {
        var sink = new CollectingSink();
        render = new MeltySynthGmRenderer(Bank).Render(messages, endTick, sink, TestContext.Current.CancellationToken);
        return sink;
    }

    private static void Render(HmiPlayback playback, out GmRender render)
    {
        Render(playback.Messages, playback.EndTick, out render);
    }

    private static long Seconds(double seconds)
    {
        return (long)Math.Round(seconds * GmRenderer.SampleRate);
    }

    /// <summary>Keeps every rendered frame, for a test to measure.</summary>
    internal sealed class CollectingSink : IGmRenderSink
    {
        private readonly List<float> _left = [];
        private readonly List<float> _right = [];

        public long Frames => _left.Count;

        public void Write(ReadOnlySpan<float> left, ReadOnlySpan<float> right)
        {
            _left.AddRange(left);
            _right.AddRange(right);
        }

        /// <summary>The largest sample magnitude in either channel over frames [from, to).</summary>
        public double Peak(long from, long to)
        {
            double peak = 0;
            for (var i = (int)from; i < Math.Min(to, Frames); i++)
            {
                peak = Math.Max(peak, Math.Max(Math.Abs(_left[i]), Math.Abs(_right[i])));
            }

            return peak;
        }

        /// <summary>
        ///     The left channel's rising zero crossings at frames [from, to): a frame at or above 0 after one below.
        /// </summary>
        public int RisingCrossings(long from, long to)
        {
            var count = 0;
            for (var i = (int)Math.Max(from, 1); i < Math.Min(to, Frames); i++)
            {
                if (_left[i - 1] < 0 && _left[i] >= 0)
                {
                    count++;
                }
            }

            return count;
        }
    }
}
