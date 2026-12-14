using System.Buffers.Binary;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Audio;
using BethesdaMultitool.Core.Media.Audio.Fuz;
using BethesdaMultitool.Core.Utils;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>) checks that Fallout 76's sounds, music and voice lines reach the player through
///     Explore &gt; Assets. Its PCM WAV effects pass through as stored; its XWMA music and effects and its FUZ voice
///     lines (lip data, then an XWMA stream) decode through FFmpeg (<see cref="XwmaFile" />), the route Skyrim's take.
/// </summary>
/// <remarks>
///     Measured December 14, 2026 on the Steam install, from the archives read directly (SeventySix - Sounds01.ba2
///     dated June 16, 2026; Sounds02.ba2 and Voices.ba2 September 20): every .wav is PCM (format tag 1; 11 of
///     Sounds02's at 24 bits, the rest at 16), and every .xwm and every voice line's stream is WMA v2 (tag 0x161) with
///     a dpds packet table. The decoded lengths, frames and peaks are FFmpeg 9.1's decode of the same members with the
///     arguments <see cref="XwmaFile" /> passes: every 100th .xwm and every 500th .fuz of each archive, in path order,
///     decoded with no error, four of them 512 samples short of their packet table (each table ends inside a WMA frame,
///     <see cref="XwmaFile.WholeFramePcmBytes" />). A game update can change these counts; the test names the archive
///     it read.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class FalloutSeventySixAudioRetailTests
{
    private const string Sounds01 = "SeventySix - Sounds01.ba2";
    private const string Sounds02 = "SeventySix - Sounds02.ba2";
    private const string Voices = "SeventySix - Voices.ba2";

    private static readonly string[] ShortSamples =
    [
        "sound/fx/amb/insects/amb_daytime_cricket_woodpile_oneshot_01.xwm",
        "sound/fx/npc/overgrown/rusher/npc_overgrown_rusher_idle_03.xwm",
        "sound/fx/ui/pipboy/game/atomcommand/ui_pipboy_game_atomcommand_point_01.xwm",
        "sound/fx/ui/pipboy/radio/staticbursts/ui_pipboy_radio_staticburst_03.xwm"
    ];

    /// <summary>
    ///     Every member of the sound and voice archives is listed as a sound the player is offered, except the voice
    ///     archive's loose lip files; every WAV is PCM and reaches the player as its stored bytes, and every XWMA
    ///     stream (a FUZ voice line's included) states a layout the decoder takes.
    /// </summary>
    /// <param name="archive">The archive in the Data folder.</param>
    /// <param name="waves16">Its 16-bit PCM <c>.wav</c> files.</param>
    /// <param name="waves24">Its 24-bit PCM <c>.wav</c> files.</param>
    /// <param name="xwms">Its <c>.xwm</c> files.</param>
    /// <param name="fuzes">Its <c>.fuz</c> voice lines.</param>
    /// <param name="withLip">The voice lines that carry lip data.</param>
    /// <param name="lips">Its loose <c>.lip</c> files, which are not sounds.</param>
    [Theory]
    [InlineData(Sounds01, 4_169, 0, 15_222, 0, 0, 0)]
    [InlineData(Sounds02, 899, 11, 4_782, 0, 0, 0)]
    [InlineData(Voices, 0, 0, 0, 123_442, 85_401, 85_401)]
    public void EveryMemberIsOfferedToThePlayerInAFormItsRouteTakes(string archive, int waves16, int waves24,
        int xwms, int fuzes, int withLip, int lips)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = ArchivePath(archive);
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage($"Fallout 76 {archive}"));
        var token = TestContext.Current.CancellationToken;
        using var session = AssetBrowseSession.OpenArchive(path!, sniffContent: true, cancellationToken: token);

        var counts = new int[6];
        var problems = new List<string>();
        foreach (var node in Files(session.Root))
        {
            token.ThrowIfCancellationRequested();
            var extension = Path.GetExtension(node.Name).ToLowerInvariant();
            if (extension == ".lip")
            {
                counts[5]++;
                Assert.NotEqual(AssetNodeKind.Audio, node.Kind);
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
                case ".fuz":
                    counts[3]++;
                    if (AssetAudioSource.TryReadXwmaStream(bytes, token, out var lip) is not { } stream)
                    {
                        problems.Add($"{node.VirtualPath}: no XWMA stream");
                        break;
                    }

                    counts[4] += lip is null ? 0 : 1;
                    problems.AddRange(LayoutProblem(node, stream));
                    break;
                default:
                    problems.Add($"{node.VirtualPath}: an unexpected sound");
                    break;
            }
        }

        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems.Take(20)));
        Assert.Equal(new[] { waves16, waves24, xwms, fuzes, withLip, lips }, counts);
    }

    /// <summary>
    ///     A music track, a stereo voice line with no lip data and a mono one with lip data decode to the frames and
    ///     peak FFmpeg gives for the same member.
    /// </summary>
    /// <param name="archive">The archive in the Data folder.</param>
    /// <param name="member">The member's path in the archive.</param>
    /// <param name="sampleRate">The decoded sample rate.</param>
    /// <param name="channels">The decoded channel count.</param>
    /// <param name="frames">The decoded frames.</param>
    /// <param name="peak">The largest absolute sample.</param>
    /// <returns>A task that completes when the member was decoded.</returns>
    [Theory]
    [InlineData(Sounds01, "music/76/mus_76_explore_forest_dusk_01.xwm", 48_000, 2, 13_690_880, 14_202)]
    [InlineData(Voices, "sound/voice/seventysix.esm/76trailervoicetype/003c297e_1.fuz", 48_000, 2, 4_057_088, 32_768)]
    [InlineData(Voices, "sound/voice/seventysix.esm/robotprotectron/00003b1e_1.fuz", 44_100, 1, 360_448, 12_833)]
    public async Task SelectedMusicAndVoiceLinesDecodeToMeasuredPcm(string archive, string member, int sampleRate,
        int channels, int frames, int peak)
    {
        ArgumentNullException.ThrowIfNull(member);
        BucketBTestGuard.SkipUnlessEnabled();
        var path = ArchivePath(archive);
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage($"Fallout 76 {archive}"));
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
    ///     and channels and decodes to its packet table's length, except the four whose table ends inside a WMA frame,
    ///     which decode to the last whole frame. 168 of the 247 voice lines sampled carry lip data.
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
        foreach (var (archive, extension, step) in new[] { (Sounds01, ".xwm", 100), (Sounds02, ".xwm", 100),
                     (Voices, ".fuz", 500) })
        {
            var path = ArchivePath(archive);
            Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage($"Fallout 76 {archive}"));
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

        Assert.Equal(new Dictionary<string, int> { [Sounds01] = 153, [Sounds02] = 48, [Voices] = 247 }, sampled);
        Assert.Equal(168, withLip);
        Assert.Equal(ShortSamples, shortOnes.Order(StringComparer.Ordinal));
    }

    /// <summary>Exported as WAV, a voice line with lip data writes its sound and, beside it, its 3,412 lip bytes.
    /// </summary>
    /// <returns>A task that completes when the export was checked.</returns>
    [Fact]
    public async Task AnExportedVoiceLineWritesItsSoundAndItsLipBytes()
    {
        const string member = "sound/voice/seventysix.esm/robotprotectron/00003b1e_1.fuz";
        BucketBTestGuard.SkipUnlessEnabled();
        var path = ArchivePath(Voices);
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage($"Fallout 76 {Voices}"));
        Assert.SkipUnless(FfmpegLocator.IsAvailable, "FFmpeg is required to decode retail XWMA.");
        var token = TestContext.Current.CancellationToken;
        using var session = AssetBrowseSession.OpenArchive(path!, sniffContent: true, cancellationToken: token);
        var node = Find(session, member);
        var stored = FuzReader.Read(AssetSelectionExtraction.ReadSelected(session.FileSystem, node), token).Lip
            .ToArray();
        var output = Directory.CreateTempSubdirectory("bmt-fo76-voice-");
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
                file => file.EndsWith("00003b1e_1.wav", StringComparison.OrdinalIgnoreCase));
            var lip = Assert.Single(files,
                file => file.EndsWith("00003b1e_1.lip", StringComparison.OrdinalIgnoreCase));
            var wave = RiffWaveFile.Parse(await File.ReadAllBytesAsync(sound, token), sound);
            Assert.Equal((44_100, 1, 16, 360_448 * 2),
                (wave.SampleRate, wave.Channels, wave.BitsPerSample, wave.DataLength));
            Assert.Equal(3_412, stored.Length);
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
        var master = RealAssetPaths.Masters.SeventySix();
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

        return layout is { DecodedBytes: not null, Channels: 1 or 2, Rate: 44_100 or 48_000 }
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
