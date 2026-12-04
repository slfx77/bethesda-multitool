using System.Globalization;
using System.Security.Cryptography;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Audio;
using BethesdaMultitool.Core.Formats.Battlespire;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Xngine.Flic;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Core.Utils;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Localization;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Battlespire;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>): the talk screen's clips and voices of both Battlespire builds as the speaker box
///     reads them (BS-DIALOGUE-SPRITE), against figures measured before the code by independent Python decodes (the
///     package's design/scripts d01_sk_pins.py and d02_near_misses.py; the read's and the verification's FLC census):
///     the Scamp's SK set (talk 16, 32 and 48 frames, wait 16, 32, 46 and 48, all 71 ms), its cut in the game's colors
///     (SHA-256 of the B, G, R, A bytes; the near misses computed here must give d02's other hashes), no pixel outside
///     the cut moving, the loop-back image, the voice archive (775 entries, the same 103,935,786 bytes on the CD and in
///     the Steam image), SK1A11's and SK1A21's schedules, and which code the conversations show. FLC.BSA is
///     byte-identical in the two builds, so every clip pin holds for both.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class BattlespireTalkScreenRetailTests
{
    private const string SteamBuild = @"Builds\An Elder Scrolls Legend - Battlespire (2026-8-31, Steam - Final)";

    private const string FirstFrame = "6e0e71b8e67ba210f41ec304b11d53564ccba0bcc85981e96f1cc222c8412169";
    private const string TalkLastFrame = "c3ded853a6b1e4eb45eb7410226893d63c78e6762b203c851246601e525788a1";
    private const string WaitLastFrame = "41303db426f07983cb1f01978b02d602a7b11243afc3de463223150dbee1be3b";
    private const string RgbaOrder = "52f1c4969e29112033281e96863b49fc3301bcf0cc2050539512a0ecba417dd6";
    private const string Unwidened = "c302881a8821a5f6e774dcc457aa0264d7698b62ce57e593d949ff6c80c80dbf";
    private const string CutFromTop = "8efdd11fd11f1f5ad90599d56397e3ebfd5261297ac370a034afb1eae2d3324a";
    private const string StoredColors = "77b5d84d5f7105850f942588af680094c37fb940816fb94d3779679b308c09f3";
    private const string WavesSha256 = "3ec1908375fbfb1f36cce13959c963a54d27de8e3dae15a623f4e0f2b7bc6d7a";

    private static readonly IStringCatalog Strings = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));
    private static readonly string[] TalkClips = ["SKTALK00.FLC", "SKTALK01.FLC", "SKTALK02.FLC"];
    private static readonly string[] WaitClips = ["SKWAIT00.FLC", "SKWAIT01.FLC", "SKWAIT02.FLC", "SKWAIT03.FLC"];
    private static readonly int[] TalkFrames = [16, 32, 48];
    private static readonly int[] WaitFrames = [16, 32, 46, 48];
    private static readonly byte[] PixelColor = [16, 33, 24, 255];
    private static readonly string[] Sk1A11Clips = ["SKTALK00.FLC", "SKTALK01.FLC", "SKTALK01.FLC"];
    private static readonly int[] Sk1A11Starts = [0, 1278, 3621];
    private static readonly string[] Sk1A21Clips = ["SKTALK00.FLC", "SKTALK01.FLC", "SKTALK00.FLC", "SKWAIT01.FLC"];
    private static readonly int[] Sk1A21Starts = [0, 1278, 3621, 4828];

    /// <summary>
    ///     SK's set: SKTALK00 to 02 and SKWAIT00 to 03 (the game's <c>0?</c> counts), of 16, 32, 48 and 16, 32, 46, 48
    ///     frames, every delay 71 ms (read 5, verify 65). Near miss: the guard clips (none for SK).
    /// </summary>
    [Theory]
    [InlineData("steam")]
    [InlineData("cd")]
    public void TheScampsSetIsTheGamesClips(string build)
    {
        var (_, data) = Install(build);
        using var screen = Screen(data);
        var set = screen.Set("SK");
        var cancellationToken = TestContext.Current.CancellationToken;

        Assert.Equal(TalkClips, set.Talk);
        Assert.Equal(WaitClips, set.Wait);
        Assert.Equal(TalkFrames, set.Talk.Select(name => set.Clip(name, cancellationToken).FrameCount));
        Assert.Equal(WaitFrames, set.Wait.Select(name => set.Clip(name, cancellationToken).FrameCount));
        Assert.All(set.Talk.Concat(set.Wait),
            name => Assert.Equal(71u, set.Clip(name, cancellationToken).DelayMilliseconds));
    }

    /// <summary>
    ///     The cut in the game's colors: SKTALK00's frame 1 hashes to 6e0e71b8... (SKWAIT03's frame 1 too), its frame
    ///     16 to c3ded853..., SKWAIT03's frame 48 to 41303db4...; cut pixel (160, 144) is index 119, B, G, R, A (16,
    ///     33, 24, 255). The same frame computed here from BMT's FLIC frames gives the pin, and its near misses give
    ///     d02's other hashes: R, G, B order 52f1c496..., x555 unwidened c302881a..., a cut from y 0 8efdd11f..., the
    ///     stored 8-bit colors 77b5d84d.... No pixel outside the cut changes in any of the seven clips (d01).
    /// </summary>
    [Theory]
    [InlineData("steam")]
    [InlineData("cd")]
    public void TheCutIsTheTalkerInTheGamesColors(string build)
    {
        var (_, data) = Install(build);
        var cancellationToken = TestContext.Current.CancellationToken;
        using var screen = Screen(data);
        var set = screen.Set("SK");
        var talk = set.Clip("SKTALK00.FLC", cancellationToken);
        var wait = set.Clip("SKWAIT03.FLC", cancellationToken);

        Assert.Equal(FirstFrame, Sha(talk.ToBgra(0)));
        Assert.Equal(TalkLastFrame, Sha(talk.ToBgra(15)));
        Assert.Equal(FirstFrame, Sha(wait.ToBgra(0)));
        Assert.Equal(WaitLastFrame, Sha(wait.ToBgra(47)));
        Assert.Equal((byte)119, talk.IndexAt(0, 160, 144));
        Assert.Equal(PixelColor, talk.ToBgra(0).AsSpan((144 * BattlespireTalkClip.CropWidth + 160) * 4, 4).ToArray());

        using var archive = ArchiveReader.Open(HostPath.TryResolveExisting(data, BattlespireTalkScreen.ArchiveName)!);
        var first = Flic(archive, "SKTALK00.FLC").Frames[0];
        Assert.Equal(FirstFrame, Hash(first, BattlespireTalkClip.CropY, false, Widened));
        Assert.Equal(RgbaOrder, Hash(first, BattlespireTalkClip.CropY, true, Widened));
        Assert.Equal(Unwidened, Hash(first, BattlespireTalkClip.CropY, false, static value => (byte)(value >> 3 << 3)));
        Assert.Equal(CutFromTop, Hash(first, 0, false, Widened));
        Assert.Equal(StoredColors, Hash(first, BattlespireTalkClip.CropY, false, static value => value));
        foreach (var name in TalkClips.Concat(WaitClips))
        {
            Assert.Equal(0, MovedOutsideTheCut(Flic(archive, name)));
        }
    }

    /// <summary>The speaker hides the Scamp's clear parchment edge and preserves the wings over it in DSWAIT00 frame 7.</summary>
    [Theory]
    [InlineData("steam")]
    [InlineData("cd")]
    public void TheSpeakerCropsOnlyTheUnobscuredRim(string build)
    {
        var (_, data) = Install(build);
        var token = TestContext.Current.CancellationToken;
        using var screen = Screen(data);
        var scamp = BattlespireTalkSchedule.Build(screen.Set("SK"), "SK1A11", TimeSpan.Zero, token);
        var rest = new BattlespireSpeakerPicture(scamp).Rest;
        var expected = scamp.Clips[0].Clip.ToBgra(0);
        Assert.Equal(FirstFrame, Sha(expected));
        Assert.Equal((320, 288), (rest.Width, rest.Height));
        Array.Clear(expected, 282 * 320 * 4, 6 * 320 * 4);
        Assert.Equal(expected, rest.PremultipliedBgra);

        var winged = BattlespireTalkSchedule.Build(screen.Set("DS"), "DS", TimeSpan.FromSeconds(5), token);
        var picture = new BattlespireSpeakerPicture(winged);
        var waitStart = TimeSpan.FromMilliseconds(4250);
        var (wait, first) = winged.ImageAt(waitStart);
        Assert.Equal(("DSWAIT00.FLC", 0), (wait.Name, first));
        var clear = wait.ToBgra(first);
        Array.Clear(clear, 282 * 320 * 4, 6 * 320 * 4);
        Assert.Equal(clear, picture.At(waitStart).PremultipliedBgra);

        var position = TimeSpan.FromMilliseconds(4760);
        var (clip, frame) = winged.ImageAt(position);
        Assert.Equal(("DSWAIT00.FLC", 6), (clip.Name, frame));
        var wings = picture.At(position);
        Assert.Equal((320, 288), (wings.Width, wings.Height));
        Assert.Equal(clip.ToBgra(frame), wings.PremultipliedBgra);
        Assert.Equal(clear, picture.At(waitStart).PremultipliedBgra);
    }

    /// <summary>
    ///     SK1A11 (57,028 samples: 5,172.608 ms) schedules SKTALK00 at 0, SKTALK01 at 1,278 and SKTALK01 at 3,621;
    ///     SK1A21 (54,867: 4,976.599 ms) SKTALK00, SKTALK01, SKTALK00 and, from 4,828 ms, past the 4 s window, SKWAIT01
    ///     (d01's independent run of the rule). SKTALK00's loop-back image (1,207 to 1,277 ms, after its leading delay
    ///     and 16 images) is the frame-1 object Rest is. Near miss: talk clips to the voice's end (SKTALK at 4,828).
    /// </summary>
    [Theory]
    [InlineData("steam")]
    [InlineData("cd")]
    public void TheScampsLinesFollowTheNoSoundRule(string build)
    {
        var (_, data) = Install(build);
        var cancellationToken = TestContext.Current.CancellationToken;
        using var screen = Screen(data);
        var set = screen.Set("SK");

        var first = BattlespireTalkSchedule.Build(set, "SK1A11", Samples(57_028), cancellationToken);
        var second = BattlespireTalkSchedule.Build(set, "SK1A21", Samples(54_867), cancellationToken);
        var picture = new BattlespireSpeakerPicture(first);

        Assert.Equal(51_726_077L, Samples(57_028).Ticks);
        Assert.Equal(Sk1A11Clips, first.Clips.Select(static clip => clip.Clip.Name));
        Assert.Equal(Sk1A11Starts, first.Clips.Select(static clip => (int)clip.Start.TotalMilliseconds));
        Assert.Equal(Sk1A21Clips, second.Clips.Select(static clip => clip.Clip.Name));
        Assert.Equal(Sk1A21Starts, second.Clips.Select(static clip => (int)clip.Start.TotalMilliseconds));
        Assert.Same(picture.Rest, picture.At(TimeSpan.FromMilliseconds(1240)));
        Assert.NotSame(picture.Rest, picture.At(TimeSpan.FromMilliseconds(1200)));
    }

    /// <summary>
    ///     The voices: the CD's loose batspire\WAVES.BSA and the Steam build's BATSPIRE\WAVES.BSA inside
    ///     Battlespire.bin are the same 103,935,786 bytes (SHA-256 3ec19083...), 775 entries; SK1A11.WAV is 57,072
    ///     bytes of RIFF PCM, 11,025 Hz, 8-bit mono, its data chunk 57,028 bytes (read 3.1, verify S5 and 43).
    /// </summary>
    [Theory]
    [InlineData("steam")]
    [InlineData("cd")]
    public void TheVoicesAreWavesBsa(string build)
    {
        var (install, _) = Install(build);
        if (build == "steam")
        {
            var image = HostPath.TryResolveExisting(install, BattlespireVoiceArchive.ImageName);
            Assert.SkipWhen(image is null, RealAssetPaths.SkipMessage("Battlespire.bin of the Steam build"));
            var bytes = BattlespireVoiceArchive.ExtractFromImage(image);
            Assert.NotNull(bytes);
            Assert.Equal((103_935_786, WavesSha256), (bytes.Length, Sha(bytes)));
        }
        else
        {
            var loose = HostPath.TryResolveExisting(install, BattlespireVoiceArchive.ArchiveName);
            Assert.SkipWhen(loose is null, RealAssetPaths.SkipMessage("WAVES.BSA of the CD"));
            using var stream = File.OpenRead(loose);
            Assert.Equal(WavesSha256, Convert.ToHexStringLower(SHA256.HashData(stream)));
        }

        using var voices = BattlespireVoiceArchive.Open(install);
        var voice = voices.Read("sk1a11.wav");

        Assert.Equal(775, voices.Count);
        Assert.NotNull(voice);
        var wave = RiffWaveFile.Parse(voice, "SK1A11.WAV");
        Assert.Equal((57_072, 11_025, 8, 1, 57_028), (voice.Length, wave.SampleRate, wave.BitsPerSample,
            wave.Channels, wave.DataLength));
        Assert.Equal(Samples(57_028), BattlespireDialogueSpeaker.DurationOf(voice, "SK1A11.WAV"));
    }

    /// <summary>
    ///     The codes the conversations show (ours: the most used, read 1.2 and verify 9): SK1 SK, KA1 WR (its one
    ///     talker a Wraith; the near miss, the prefix rule, would name KA, which has no clips), DL1 ML (7 of 14), DG1
    ///     WR (its two random markers' rows share it). 478 talker records: 438 spawn markers, 26 flats, 14 OBJDs
    ///     (verify 16). Every one of the 75 conversations shows a code whose set has a talk and a wait clip.
    /// </summary>
    [Theory]
    [InlineData("steam")]
    [InlineData("cd")]
    public void EveryConversationShowsACodeWithClips(string build)
    {
        var (_, data) = Install(build);
        var cancellationToken = TestContext.Current.CancellationToken;
        var (texts, levels) = BattlespireTalkInstall.ReadArchives(data, cancellationToken);
        var view = BattlespireDialogueView.Build(texts, levels, Strings, cancellationToken);
        using var screen = Screen(data);

        Assert.All(Codes(view, "SK1"), static code => Assert.Equal("SK", code));
        Assert.Equal("WR", Assert.Single(Codes(view, "KA1").Distinct()));
        Assert.Equal("ML", Assert.Single(Codes(view, "DL1").Distinct()));
        Assert.Equal("WR", Assert.Single(Codes(view, "DG1").Distinct()));
        var talkers = view.Install.Talkers;
        Assert.Equal(478, talkers.Count);
        Assert.Equal(438, talkers.Count(static talker => BattlespireTalkAnimation.IsSpawnMarker(talker.Owner,
            talker.Sprite)));
        Assert.Equal(26, talkers.Count(static talker => talker.Owner == "FLAD" &&
                                                        !BattlespireTalkAnimation.IsSpawnMarker(talker.Owner,
                                                            talker.Sprite)));
        Assert.Equal(14, talkers.Count(static talker => talker.Owner == "OBJD"));
        Assert.Equal(75, view.Talkers.Count);
        Assert.All(view.Talkers, talker =>
        {
            var set = screen.Set(Assert.IsType<string>(talker.Animation.Shown));
            Assert.NotEmpty(set.Talk);
            Assert.NotEmpty(set.Wait);
        });
    }

    private static byte Widened(byte value)
    {
        return BsiDisplayPalette.Widen5(value >> 3);
    }

    private static (string Install, string Data) Install(string build)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var install = build == "steam"
            ? RealAssetPaths.SampleDirectory(SteamBuild)
            : RealAssetPaths.Classics.BattlespireCd();
        Assert.SkipWhen(install is null, RealAssetPaths.SkipMessage("the Battlespire " + build + " build"));
        return (install, HostPath.ResolveDirectory(install, "GAMEDATA"));
    }

    private static BattlespireTalkScreen Screen(string data)
    {
        var screen = BattlespireTalkScreen.Open(data);
        Assert.NotNull(screen);
        return screen;
    }

    private static List<string?> Codes(BattlespireDialogueView view, string prefix)
    {
        return view.Talkers.Where(talker => talker.Prefix == prefix)
            .Select(static talker => talker.Animation.Shown).ToList();
    }

    private static TimeSpan Samples(int frames)
    {
        return TimeSpan.FromTicks(frames * TimeSpan.TicksPerSecond / 11_025);
    }

    private static FlicFile Flic(ArchiveHandle archive, string name)
    {
        var bytes = archive.ReadFile(name);
        Assert.NotNull(bytes);
        return FlicFile.ParseBounded(bytes, name, new FlicDecodeLimits(), FlicPlayback.Format,
            TestContext.Current.CancellationToken);
    }

    /// <summary>The pixels of frames 2..N that differ from frame 1 outside the cut.</summary>
    private static int MovedOutsideTheCut(FlicFile flic)
    {
        var first = flic.Frames[0].Image.Indices;
        var moved = 0;
        foreach (var frame in flic.Frames.Skip(1))
        {
            var indices = frame.Image.Indices;
            for (var pixel = 0; pixel < indices.Length; pixel++)
            {
                var (x, y) = (pixel % flic.Width, pixel / flic.Width);
                var inside = x < BattlespireTalkClip.CropWidth && y >= BattlespireTalkClip.CropY &&
                             y < BattlespireTalkClip.CropY + BattlespireTalkClip.CropHeight;
                if (!inside && indices[pixel] != first[pixel])
                {
                    moved++;
                }
            }
        }

        return moved;
    }

    /// <summary>A cut of a decoded frame from row <paramref name="top" />, colored by a channel rule, hashed.</summary>
    private static string Hash(FlicFrame frame, int top, bool rgba, Func<byte, byte> channel)
    {
        var bytes = new byte[BattlespireTalkClip.CropWidth * BattlespireTalkClip.CropHeight * 4];
        var at = 0;
        for (var y = top; y < top + BattlespireTalkClip.CropHeight; y++)
        {
            for (var x = 0; x < BattlespireTalkClip.CropWidth; x++)
            {
                var (red, green, blue, _) =
                    frame.Palette.GetEntry(frame.Image.Indices[y * BattlespireTalkClip.ScreenWidth + x]);
                bytes[at++] = channel(rgba ? red : blue);
                bytes[at++] = channel(green);
                bytes[at++] = channel(rgba ? blue : red);
                bytes[at++] = byte.MaxValue;
            }
        }

        return Sha(bytes);
    }

    private static string Sha(byte[] bytes)
    {
        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }
}
