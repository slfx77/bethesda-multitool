using System.Buffers.Binary;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Audio;
using BethesdaMultitool.Core.Media.Audio.Fuz;
using BethesdaMultitool.Core.Utils;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>) checks that Fallout 4's sounds, music and voice lines, the base game's, its six
///     add-ons' and the Creation Club's, reach the player through Explore &gt; Assets. Its PCM WAV effects pass through
///     as stored; its XWMA music and effects and its FUZ voice lines (lip data, then an XWMA stream) decode through
///     FFmpeg (<see cref="XwmaFile" />), the route Skyrim's and Fallout 76's take.
/// </summary>
/// <remarks>
///     Measured December 14, 2026 on the Steam install, from the archives read directly: the fourteen retail archives
///     that hold sounds (Fallout4 - Sounds, Startup, Misc and Voices; each add-on's Main and, for Automatron,
///     Contraptions, Far Harbor and Nuka-World, its Voices_en). Every .wav is PCM (format tag 1; six of the base
///     game's at 24 bits, the rest at 16) and every .xwm and every voice line's stream is WMA v2 (tag 0x161) with a dpds
///     packet table, at 32,000, 44,100 or 48,000 Hz. No archive holds a loose .lip file. Eight of the install's 51
///     Creation Club archives (cc*.ba2, BA2 version 8) hold sounds: 61 PCM effects at 16 bits and four XWMA effects,
///     whose frames and peaks are FFmpeg's command-line decode of each member as the archive stores it; the other 43
///     hold none. The decoded lengths, frames and peaks are FFmpeg 9.1's decode of the same members with the arguments
///     <see cref="XwmaFile" /> passes: every 100th .xwm and every 500th .fuz of each archive, in path order (423),
///     decoded with no error, three of them 512 samples short of their packet table (each table ends inside a WMA
///     frame, <see cref="XwmaFile.WholeFramePcmBytes" />). A game update can change these counts; the test names the
///     archive it read.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class FalloutFourAudioRetailTests
{
    private const string Sounds = "Fallout4 - Sounds.ba2";
    private const string Startup = "Fallout4 - Startup.ba2";
    private const string Misc = "Fallout4 - Misc.ba2";
    private const string Voices = "Fallout4 - Voices.ba2";
    private const string RobotMain = "DLCRobot - Main.ba2";
    private const string RobotVoices = "DLCRobot - Voices_en.ba2";
    private const string Workshop01Main = "DLCworkshop01 - Main.ba2";
    private const string Workshop02Main = "DLCworkshop02 - Main.ba2";
    private const string Workshop03Main = "DLCworkshop03 - Main.ba2";
    private const string Workshop03Voices = "DLCworkshop03 - Voices_en.ba2";
    private const string CoastMain = "DLCCoast - Main.ba2";
    private const string CoastVoices = "DLCCoast - Voices_en.ba2";
    private const string NukaWorldMain = "DLCNukaWorld - Main.ba2";
    private const string NukaWorldVoices = "DLCNukaWorld - Voices_en.ba2";
    private const string CcGaussRifle = "ccBGSFO4018-GaussRiflePrototype - Main.ba2";
    private const string CcHorseArmor = "ccBGSFO4038-HorseArmor - Main.ba2";
    private const string CcTesCan = "ccBGSFO4046-TesCan - Main.ba2";
    private const string CcHeavyFlamer = "ccBGSFO4116-HeavyFlamer - Main.ba2";
    private const string CcHandmadeShotgun = "ccFRSFO4001-HandmadeShotgun - Main.ba2";
    private const string CcHalloween = "ccFSVFO4007-Halloween - Main.ba2";
    private const string CcRemnants = "ccOTMFO4001-Remnants - Main.ba2";
    private const string CcGrenade = "ccSBJFO4003-Grenade - Main.ba2";

    private static readonly string[] ShortSamples =
    [
        "sound/fx/ui/pipboy/burstdrivea/ui_pipboy_burstdrivea_02.xwm",
        "sound/fx/ui/terminal/harddrive/a/ui_terminal_harddrive_a_05.xwm",
        "sound/voice/dlccoast.esm/dlc03femalecaptainavery/0003e419_2.fuz"
    ];

    /// <summary>
    ///     Every sound member of the archive (its .wav, .xwm and .fuz files; the add-ons' Main archives also hold models
    ///     and the like, which are not read here) is listed as a sound the player is offered; every WAV is PCM and reaches
    ///     the player as its stored bytes, and every XWMA stream (a FUZ voice line's included) states a layout the
    ///     decoder takes.
    /// </summary>
    /// <param name="archive">The archive in the Data folder.</param>
    /// <param name="waves16">Its 16-bit PCM <c>.wav</c> files.</param>
    /// <param name="waves24">Its 24-bit PCM <c>.wav</c> files.</param>
    /// <param name="xwms">Its <c>.xwm</c> files.</param>
    /// <param name="fuzes">Its <c>.fuz</c> voice lines.</param>
    /// <param name="withLip">The voice lines that carry lip data.</param>
    [Theory]
    [InlineData(Sounds, 1_941, 6, 6_922, 0, 0)]
    [InlineData(Startup, 0, 0, 25, 0, 0)]
    [InlineData(Misc, 0, 0, 0, 644, 0)]
    [InlineData(Voices, 0, 0, 0, 116_101, 113_369)]
    [InlineData(RobotMain, 82, 0, 430, 0, 0)]
    [InlineData(RobotVoices, 0, 0, 0, 6_112, 6_043)]
    [InlineData(Workshop01Main, 35, 0, 386, 0, 0)]
    [InlineData(Workshop02Main, 132, 0, 444, 0, 0)]
    [InlineData(Workshop03Main, 13, 0, 181, 0, 0)]
    [InlineData(Workshop03Voices, 0, 0, 0, 2_169, 2_162)]
    [InlineData(CoastMain, 88, 0, 651, 0, 0)]
    [InlineData(CoastVoices, 0, 0, 0, 20_897, 18_226)]
    [InlineData(NukaWorldMain, 139, 0, 889, 0, 0)]
    [InlineData(NukaWorldVoices, 0, 0, 0, 12_142, 12_021)]
    [InlineData(CcGaussRifle, 23, 0, 0, 0, 0)]
    [InlineData(CcHorseArmor, 0, 0, 1, 0, 0)]
    [InlineData(CcTesCan, 4, 0, 0, 0, 0)]
    [InlineData(CcHeavyFlamer, 7, 0, 0, 0, 0)]
    [InlineData(CcHandmadeShotgun, 7, 0, 0, 0, 0)]
    [InlineData(CcHalloween, 0, 0, 1, 0, 0)]
    [InlineData(CcRemnants, 0, 0, 2, 0, 0)]
    [InlineData(CcGrenade, 20, 0, 0, 0, 0)]
    public void EverySoundIsOfferedToThePlayerInAFormItsRouteTakes(string archive, int waves16, int waves24,
        int xwms, int fuzes, int withLip)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = ArchivePath(archive);
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage($"Fallout 4 {archive}"));
        var token = TestContext.Current.CancellationToken;
        using var session = AssetBrowseSession.OpenArchive(path!, sniffContent: true, cancellationToken: token);

        var counts = new int[5];
        var lips = 0;
        var problems = new List<string>();
        foreach (var node in Files(session.Root))
        {
            token.ThrowIfCancellationRequested();
            var extension = Path.GetExtension(node.Name).ToLowerInvariant();
            if (extension == ".lip")
            {
                lips++;
                continue;
            }

            if (extension is not (".wav" or ".xwm" or ".fuz"))
            {
                continue;
            }

            if (node.Kind != AssetNodeKind.Audio || !AssetAudioSource.CanPlay(node))
            {
                problems.Add($"{node.VirtualPath}: {node.Kind}, not offered to the player");
                continue;
            }

            var bytes = AssetSelectionExtraction.ReadSelected(session.FileSystem, node);
            switch (extension)
            {
                case ".wav":
                    var bits = PcmBits(bytes);
                    counts[bits == 24 ? 1 : 0]++;
                    if (bits is not (16 or 24))
                    {
                        problems.Add($"{node.VirtualPath}: not 16- or 24-bit PCM");
                    }
                    else if (AssetAudioSource.TryLoad(session, node, token) is not { } sound ||
                             !sound.Riff.AsSpan().SequenceEqual(bytes))
                    {
                        problems.Add($"{node.VirtualPath}: not handed over as stored");
                    }

                    break;
                case ".xwm":
                    counts[2]++;
                    problems.AddRange(LayoutProblem(node, bytes));
                    break;
                default:
                    counts[3]++;
                    if (AssetAudioSource.TryReadXwmaStream(bytes, token, out var lip) is not { } stream)
                    {
                        problems.Add($"{node.VirtualPath}: no XWMA stream");
                        break;
                    }

                    counts[4] += lip is null ? 0 : 1;
                    problems.AddRange(LayoutProblem(node, stream));
                    break;
            }
        }

        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems.Take(20)));
        Assert.Equal(new[] { waves16, waves24, xwms, fuzes, withLip }, counts);
        Assert.Equal(0, lips);
    }

    /// <summary>
    ///     Two music tracks, a stereo voice line with no lip data (a song of Magnolia's), a mono one with lip data
    ///     (Piper's), an Automatron announcer line and the four XWMA effects of the Creation Club archives decode to
    ///     the frames and peak FFmpeg gives for the same member.
    /// </summary>
    /// <param name="archive">The archive in the Data folder.</param>
    /// <param name="member">The member's path in the archive.</param>
    /// <param name="sampleRate">The decoded sample rate.</param>
    /// <param name="channels">The decoded channel count.</param>
    /// <param name="frames">The decoded frames.</param>
    /// <param name="peak">The largest absolute sample.</param>
    /// <returns>A task that completes when the member was decoded.</returns>
    [Theory]
    [InlineData(Sounds, "music/mus_discover_city_01.xwm", 48_000, 2, 813_056, 9_114)]
    [InlineData(Sounds, "music/mus_combat_01.xwm", 48_000, 2, 5_826_560, 16_005)]
    [InlineData(Voices, "sound/voice/fallout4.esm/npcfmagnolia/001d1661_1.fuz", 48_000, 2, 9_705_472, 32_030)]
    [InlineData(Voices, "sound/voice/fallout4.esm/npcfpiper/000190ac_1.fuz", 44_100, 1, 212_992, 16_944)]
    [InlineData(RobotVoices, "sound/voice/dlcrobot.esm/dlc01_announcer_facilitymainframevoicef/000021a4_1.fuz",
        44_100, 1, 26_624, 11_723)]
    [InlineData(CcHorseArmor, "sound/fx/ccbgsfo4038/horsepaenter.xwm", 48_000, 2, 100_352, 9_209)]
    [InlineData(CcHalloween, "sound/fx/creationclub/fsvfo4007/spookysignal01.xwm", 44_100, 1, 456_704, 32_768)]
    [InlineData(CcRemnants, "sound/fx/creationclub/otmfo4001/enclave/drs_footlockerenclave_close.xwm", 44_100, 1,
        69_632, 31_351)]
    [InlineData(CcRemnants, "sound/fx/creationclub/otmfo4001/enclave/drs_footlockerenclave_open.xwm", 44_100, 1,
        59_392, 31_775)]
    public async Task SelectedMusicAndVoiceLinesDecodeToMeasuredPcm(string archive, string member, int sampleRate,
        int channels, int frames, int peak)
    {
        ArgumentNullException.ThrowIfNull(member);
        BucketBTestGuard.SkipUnlessEnabled();
        var path = ArchivePath(archive);
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage($"Fallout 4 {archive}"));
        Assert.SkipUnless(FfmpegLocator.IsAvailable, "FFmpeg is required to decode retail XWMA.");
        var token = TestContext.Current.CancellationToken;
        using var session = AssetBrowseSession.OpenArchive(path!, sniffContent: true, cancellationToken: token);
        var node = Find(session, member);

        Assert.True(AssetAudioSource.CanPlay(node));
        var audio = Assert.IsType<PlayableAudio>(await AssetAudioSource.LoadAsync(session, node, token));
        Assert.Equal((sampleRate, channels, 16, frames),
            (audio.SampleRate, audio.Channels, audio.BitsPerSample, audio.FrameCount));
        var wave = RiffWaveFile.Parse(audio.Riff, node.Name);
        Assert.Equal(frames * channels * 2, wave.DataLength);
        Assert.InRange(PcmPeak(audio.Riff.AsSpan(PlayableAudio.WavHeaderBytes)), peak - 2, peak + 2);
    }

    /// <summary>
    ///     Every 100th <c>.xwm</c> and every 500th <c>.fuz</c> of each archive, in path order, plays at its stored rate
    ///     and channels and decodes to its packet table's length, except the three whose table ends inside a WMA frame,
    ///     which decode to the last whole frame. 299 of the 320 voice lines sampled carry lip data.
    /// </summary>
    /// <returns>A task that completes when every sampled member was decoded.</returns>
    [Fact]
    public async Task SampledSoundsAndVoiceLinesDecodeToTheirPacketTables()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipUnless(FfmpegLocator.IsAvailable, "FFmpeg is required to decode retail XWMA.");
        var token = TestContext.Current.CancellationToken;
        var sampled = new Dictionary<string, int>(StringComparer.Ordinal);
        var shortOnes = new List<string>();
        var withLip = 0;
        foreach (var (archive, extension, step) in new[]
                 {
                     (Sounds, ".xwm", 100), (Startup, ".xwm", 100), (Misc, ".fuz", 500), (Voices, ".fuz", 500),
                     (RobotMain, ".xwm", 100), (RobotVoices, ".fuz", 500), (Workshop01Main, ".xwm", 100),
                     (Workshop02Main, ".xwm", 100), (Workshop03Main, ".xwm", 100), (Workshop03Voices, ".fuz", 500),
                     (CoastMain, ".xwm", 100), (CoastVoices, ".fuz", 500), (NukaWorldMain, ".xwm", 100),
                     (NukaWorldVoices, ".fuz", 500)
                 })
        {
            var path = ArchivePath(archive);
            Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage($"Fallout 4 {archive}"));
            using var session = AssetBrowseSession.OpenArchive(path!, sniffContent: true, cancellationToken: token);
            var members = Files(session.Root)
                .Where(node => node.Name.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
                .OrderBy(node => Key(node.VirtualPath), StringComparer.Ordinal)
                .Where((_, index) => index % step == 0)
                .ToList();
            sampled[archive] = members.Count;
            foreach (var node in members)
            {
                var bytes = AssetSelectionExtraction.ReadSelected(session.FileSystem, node);
                var stream = Assert.IsType<byte[]>(AssetAudioSource.TryReadXwmaStream(bytes, token, out var lip));
                withLip += lip is null ? 0 : 1;
                var (layoutChannels, layoutRate, declared) = XwmaFile.ReadLayout(stream);
                var audio = Assert.IsType<PlayableAudio>(await AssetAudioSource.LoadAsync(session, node, token));
                Assert.Equal((layoutRate, layoutChannels), (audio.SampleRate, audio.Channels));
                var pcmBytes = audio.FrameCount * audio.Channels * 2;
                var tableBytes = Assert.NotNull(declared);
                if (pcmBytes != tableBytes)
                {
                    Assert.Equal(XwmaFile.WholeFramePcmBytes(tableBytes, audio.Channels, audio.SampleRate), pcmBytes);
                    shortOnes.Add(Key(node.VirtualPath));
                }
            }
        }

        Assert.Equal(new Dictionary<string, int>
        {
            [Sounds] = 70,
            [Startup] = 1,
            [Misc] = 2,
            [Voices] = 233,
            [RobotMain] = 5,
            [RobotVoices] = 13,
            [Workshop01Main] = 4,
            [Workshop02Main] = 5,
            [Workshop03Main] = 2,
            [Workshop03Voices] = 5,
            [CoastMain] = 7,
            [CoastVoices] = 42,
            [NukaWorldMain] = 9,
            [NukaWorldVoices] = 25
        }, sampled);
        Assert.Equal(299, withLip);
        Assert.Equal(ShortSamples, shortOnes.Order(StringComparer.Ordinal));
    }

    /// <summary>Exported as WAV, a voice line with lip data writes its sound and, beside it, its 30,128 lip bytes.
    /// </summary>
    /// <returns>A task that completes when the export was checked.</returns>
    [Fact]
    public async Task AnExportedVoiceLineWritesItsSoundAndItsLipBytes()
    {
        const string member = "sound/voice/fallout4.esm/npcfpiper/000190ac_1.fuz";
        BucketBTestGuard.SkipUnlessEnabled();
        var path = ArchivePath(Voices);
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage($"Fallout 4 {Voices}"));
        Assert.SkipUnless(FfmpegLocator.IsAvailable, "FFmpeg is required to decode retail XWMA.");
        var token = TestContext.Current.CancellationToken;
        using var session = AssetBrowseSession.OpenArchive(path!, sniffContent: true, cancellationToken: token);
        var node = Find(session, member);
        var stored = FuzReader.Read(AssetSelectionExtraction.ReadSelected(session.FileSystem, node), token).Lip
            .ToArray();
        var output = Directory.CreateTempSubdirectory("bmt-fo4-voice-");
        try
        {
            var results = new Results();
            await AssetSelectionExtraction.RunAsync(session, [node], Options with { Audio = "wav" }, output.FullName,
                false, results, _ => { }, token);

            var result = Assert.Single(results);
            Assert.True(result.Success, result.Error);
            var files = Directory.GetFiles(output.FullName, "*", SearchOption.AllDirectories);
            Assert.Equal(2, files.Length);
            var sound = Assert.Single(files,
                file => file.EndsWith("000190AC_1.wav", StringComparison.OrdinalIgnoreCase));
            var lip = Assert.Single(files,
                file => file.EndsWith("000190AC_1.lip", StringComparison.OrdinalIgnoreCase));
            var wave = RiffWaveFile.Parse(await File.ReadAllBytesAsync(sound, token), sound);
            Assert.Equal((44_100, 1, 16, 212_992 * 2),
                (wave.SampleRate, wave.Channels, wave.BitsPerSample, wave.DataLength));
            Assert.Equal(30_128, stored.Length);
            Assert.Equal(stored, await File.ReadAllBytesAsync(lip, token));
        }
        finally
        {
            output.Delete(recursive: true);
        }
    }

    private static readonly AssetExtractionOptions Options = new(null, false, false, null, false, false,
        null, false, false, false, null, false, null, 0, null);

    private static string? ArchivePath(string archive)
    {
        var master = RealAssetPaths.Masters.Fallout4();
        if (master is null)
        {
            return null;
        }

        var path = Path.Combine(Path.GetDirectoryName(master)!, archive);
        return File.Exists(path) ? path : null;
    }

    /// <summary>The order the sample is drawn in: the member path with forward slashes, lower case, ordinal.</summary>
    private static string Key(string virtualPath) => virtualPath.Replace('\\', '/').ToLowerInvariant();

    /// <summary>
    ///     The problems a stream's layout shows: none when <see cref="XwmaFile.ReadLayout" /> takes it, finds a packet
    ///     table and states one of the rates and channel counts the archives hold.
    /// </summary>
    private static IEnumerable<string> LayoutProblem(AssetNode node, byte[] stream)
    {
        (int Channels, int Rate, int? DecodedBytes) layout;
        try
        {
            layout = XwmaFile.ReadLayout(stream);
        }
        catch (InvalidDataException e)
        {
            return [$"{node.VirtualPath}: {e.Message}"];
        }

        return layout is { DecodedBytes: not null, Channels: 1 or 2, Rate: 32_000 or 44_100 or 48_000 }
            ? []
            : [$"{node.VirtualPath}: {layout.Channels} channels at {layout.Rate} Hz, table {layout.DecodedBytes}"];
    }

    /// <summary>The bits per sample of a RIFF WAVE whose first fmt chunk says PCM (tag 1); 0 otherwise.</summary>
    private static int PcmBits(byte[] riff)
    {
        if (riff.Length < 12 || !riff.AsSpan(0, 4).SequenceEqual("RIFF"u8) ||
            !riff.AsSpan(8, 4).SequenceEqual("WAVE"u8))
        {
            return 0;
        }

        for (var position = 12; position + 8 <= riff.Length;)
        {
            var size = BinaryPrimitives.ReadUInt32LittleEndian(riff.AsSpan(position + 4));
            if (riff.AsSpan(position, 4).SequenceEqual("fmt "u8) && size >= 16 && position + 24 <= riff.Length)
            {
                return BinaryPrimitives.ReadUInt16LittleEndian(riff.AsSpan(position + 8)) == 1
                    ? BinaryPrimitives.ReadUInt16LittleEndian(riff.AsSpan(position + 22))
                    : 0;
            }

            var next = position + 8L + size + (size & 1);
            if (next > riff.Length)
            {
                break;
            }

            position = (int)next;
        }

        return 0;
    }

    private static AssetNode Find(AssetBrowseSession session, string member)
    {
        var node = session.Root;
        foreach (var segment in member.Split('/'))
        {
            node = Assert.Single(node.Children,
                child => child.Name.Equals(segment, StringComparison.OrdinalIgnoreCase));
        }

        return node;
    }

    private static IEnumerable<AssetNode> Files(AssetNode node) =>
        node.Children.Count == 0 ? [node] : node.Children.SelectMany(Files);

    private static int PcmPeak(ReadOnlySpan<byte> samples)
    {
        var peak = 0;
        for (var offset = 0; offset + 1 < samples.Length; offset += 2)
        {
            peak = Math.Max(peak, Math.Abs((int)BinaryPrimitives.ReadInt16LittleEndian(samples[offset..])));
        }

        return peak;
    }

    private sealed class Results : List<AssetExportResult>, IProgress<AssetExportResult>
    {
        public void Report(AssetExportResult value) => Add(value);
    }
}
