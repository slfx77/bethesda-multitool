using System.Buffers.Binary;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Audio;
using BethesdaMultitool.Core.Media.Audio.Fuz;
using BethesdaMultitool.Core.Utils;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Opens Skyrim's sound and voice archives, Xbox 360, Steam and Special Edition, through the Assets browser and
///     decodes the selected music and voice line. The expected frames and peaks are FFmpeg's own decode of the
///     extracted members (ffprobe: wmav2); the original's two releases store these members byte for byte alike, and
///     Special Edition stores them in other bytes that decode to the same samples
///     (<c>TestOutput/matrix-plan-20261116/SKSE-AUDIO-TEST/oracle/se_audio.py</c>, which reads the archives itself).
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class SkyrimXwmaAssetAudioRetailTests
{
    private const string Xbox = "Builds/The Elder Scrolls V - Skyrim (2011-9-27, X360 - Final)/extracted/Data/";
    private const string Steam = "Builds/The Elder Scrolls V - Skyrim (2026-6-16, Steam - Final)/Data/";

    private const string SpecialEdition =
        "Builds/The Elder Scrolls V - Skyrim Special Edition (2026-8-31, Steam - Final)/Data/";
    private const string Music = "music/explore/snow/palette/day/a/mus_palette_snowy_day_a_01.xwm";
    private const string Voice = "sound/voice/skyrim.esm/maleslycynical/mq101__000bd157_1.fuz";

    [Theory]
    [InlineData(Xbox + "Skyrim - Sounds.bsa", Music, 32_000, 2, 929_792, 2_840)]
    [InlineData(Xbox + "Skyrim - Voices.bsa", Voice, 44_100, 1, 266_240, 30_008)]
    [InlineData(Steam + "Skyrim - Sounds.bsa", Music, 32_000, 2, 929_792, 2_840)]
    [InlineData(Steam + "Skyrim - Voices.bsa", Voice, 44_100, 1, 266_240, 30_008)]
    [InlineData(SpecialEdition + "Skyrim - Sounds.bsa", Music, 32_000, 2, 929_792, 2_840)]
    [InlineData(SpecialEdition + "Skyrim - Voices_en0.bsa", Voice, 44_100, 1, 266_240, 30_008)]
    public async Task SelectedMusicAndVoiceLineDecodeToMeasuredPcm(string archivePath, string memberPath,
        int sampleRate, int channels, int frames, int peak)
    {
        ArgumentNullException.ThrowIfNull(memberPath);
        BucketBTestGuard.SkipUnlessEnabled();
        var archive = RealAssetPaths.SampleFile(archivePath);
        Assert.SkipWhen(archive is null, RealAssetPaths.SkipMessage(archivePath));
        Assert.SkipUnless(FfmpegLocator.IsAvailable, "FFmpeg is required to decode retail XWMA.");
        var token = TestContext.Current.CancellationToken;
        using var session = AssetBrowseSession.OpenArchive(archive, sniffContent: true, cancellationToken: token);
        var node = Find(session, memberPath);

        Assert.Equal(memberPath, node.VirtualPath.Replace('\\', '/'), ignoreCase: true);
        Assert.Equal(AssetNodeKind.Audio, node.Kind);
        Assert.True(AssetAudioSource.CanPlay(node));
        var audio = Assert.IsType<PlayableAudio>(await AssetAudioSource.LoadAsync(session, node, token));
        Assert.Equal((sampleRate, channels, 16, frames), (audio.SampleRate, audio.Channels, audio.BitsPerSample,
            audio.FrameCount));

        var wave = RiffWaveFile.Parse(audio.Riff, node.Name);
        Assert.Equal((sampleRate, channels, 16), (wave.SampleRate, wave.Channels, wave.BitsPerSample));
        Assert.Equal(frames * channels * 2, wave.DataLength);
        Assert.InRange(PcmPeak(audio.Riff.AsSpan(PlayableAudio.WavHeaderBytes)), peak - 2, peak + 2);
    }

    /// <summary>Exported as WAV, the voice line writes its sound and, beside it, its 10,030 LIP bytes as a loose .lip.</summary>
    [Theory]
    [InlineData(Xbox + "Skyrim - Voices.bsa")]
    [InlineData(Steam + "Skyrim - Voices.bsa")]
    [InlineData(SpecialEdition + "Skyrim - Voices_en0.bsa")]
    public async Task ExportedVoiceLineWritesItsSoundAndItsLipBytes(string archivePath)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var archive = RealAssetPaths.SampleFile(archivePath);
        Assert.SkipWhen(archive is null, RealAssetPaths.SkipMessage(archivePath));
        Assert.SkipUnless(FfmpegLocator.IsAvailable, "FFmpeg is required to decode retail XWMA.");
        var token = TestContext.Current.CancellationToken;
        using var session = AssetBrowseSession.OpenArchive(archive, sniffContent: true, cancellationToken: token);
        var node = Find(session, Voice);
        var stored = FuzReader.Read(AssetSelectionExtraction.ReadSelected(session.FileSystem, node), token).Lip.ToArray();
        var output = Directory.CreateTempSubdirectory();
        try
        {
            var results = new Results();
            await AssetSelectionExtraction.RunAsync(session, [node], Options with { Audio = "wav" }, output.FullName,
                false, results, _ => { }, token);

            var result = Assert.Single(results);
            Assert.True(result.Success, result.Error);
            var files = Directory.GetFiles(output.FullName, "*", SearchOption.AllDirectories);
            Assert.Equal(2, files.Length);
            var sound = Assert.Single(files, file => file.EndsWith("mq101__000bd157_1.wav", StringComparison.OrdinalIgnoreCase));
            var lip = Assert.Single(files, file => file.EndsWith("mq101__000bd157_1.lip", StringComparison.OrdinalIgnoreCase));
            var wave = RiffWaveFile.Parse(await File.ReadAllBytesAsync(sound, token), sound);
            Assert.Equal((44_100, 1, 16, 266_240 * 2), (wave.SampleRate, wave.Channels, wave.BitsPerSample, wave.DataLength));
            Assert.Equal(10_030, stored.Length);
            Assert.Equal(stored, await File.ReadAllBytesAsync(lip, token));
        }
        finally
        {
            output.Delete(recursive: true);
        }
    }

    /// <summary>
    ///     Every MQ101 voice line in the Xbox 360 Voices.bsa plays: 159 lines, 70 of them with LIP bytes. 157 decode to
    ///     their stored length; two, whose packet positions end 512 samples into a WMA frame, 512 samples short
    ///     (XwmaFile.WholeFramePcmBytes; build 93's first run refused them).
    /// </summary>
    [Fact]
    public async Task EveryMq101VoiceLineOfTheXbox360VoicesArchivePlays()
    {
        const string archivePath = Xbox + "Skyrim - Voices.bsa";
        BucketBTestGuard.SkipUnlessEnabled();
        var archive = RealAssetPaths.SampleFile(archivePath);
        Assert.SkipWhen(archive is null, RealAssetPaths.SkipMessage(archivePath));
        Assert.SkipUnless(FfmpegLocator.IsAvailable, "FFmpeg is required to decode retail XWMA.");
        var token = TestContext.Current.CancellationToken;
        using var session = AssetBrowseSession.OpenArchive(archive, sniffContent: true, cancellationToken: token);
        var lines = Files(session.Root)
            .Where(node => node.Name.StartsWith("mq101__", StringComparison.OrdinalIgnoreCase) &&
                           node.Name.EndsWith(".fuz", StringComparison.OrdinalIgnoreCase))
            .ToList();

        Assert.Equal(159, lines.Count);
        var withLip = 0;
        var shortLines = new List<string>();
        foreach (var line in lines)
        {
            var data = AssetSelectionExtraction.ReadSelected(session.FileSystem, line);
            var stream = AssetAudioSource.TryReadXwmaStream(data, token, out var lip);
            Assert.NotNull(stream);
            withLip += lip is null ? 0 : 1;
            var audio = Assert.IsType<PlayableAudio>(await AssetAudioSource.LoadAsync(session, line, token));
            var declared = XwmaFile.ReadLayout(stream).DecodedBytes;
            var pcmBytes = audio.FrameCount * audio.Channels * 2;
            if (pcmBytes != declared)
            {
                Assert.Equal(declared - 1_024, pcmBytes);
                shortLines.Add(line.Name);
            }
        }

        Assert.Equal(70, withLip);
        Assert.Equal(ShortLines, shortLines.Order(StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase);
    }

    private static readonly string[] ShortLines = ["mq101__00026330_1.fuz", "mq101__000cd670_1.fuz"];

    /// <summary>
    ///     Every MQ101 voice line in Special Edition's Voices_en0.bsa plays: 589 lines in 22 voice types, 499 with LIP
    ///     bytes. Their sound totals 139,407,360 PCM bytes, the sum of FFmpeg's own decode of each line's stream as
    ///     <c>se_audio.py</c> extracts it; three end 512 samples into a WMA frame and decode 512 samples short of their
    ///     stated length, as two do on the Xbox 360.
    /// </summary>
    [Fact]
    public async Task EveryMq101VoiceLineOfTheSpecialEditionVoicesArchivePlays()
    {
        const string archivePath = SpecialEdition + "Skyrim - Voices_en0.bsa";
        BucketBTestGuard.SkipUnlessEnabled();
        var archive = RealAssetPaths.SampleFile(archivePath);
        Assert.SkipWhen(archive is null, RealAssetPaths.SkipMessage(archivePath));
        Assert.SkipUnless(FfmpegLocator.IsAvailable, "FFmpeg is required to decode retail XWMA.");
        var token = TestContext.Current.CancellationToken;
        using var session = AssetBrowseSession.OpenArchive(archive, sniffContent: true, cancellationToken: token);
        var lines = Files(session.Root)
            .Where(node => node.Name.StartsWith("mq101__", StringComparison.OrdinalIgnoreCase) &&
                           node.Name.EndsWith(".fuz", StringComparison.OrdinalIgnoreCase))
            .ToList();

        Assert.Equal(589, lines.Count);
        var withLip = 0;
        long total = 0;
        var shortLines = new List<string>();
        foreach (var line in lines)
        {
            var data = AssetSelectionExtraction.ReadSelected(session.FileSystem, line);
            var stream = AssetAudioSource.TryReadXwmaStream(data, token, out var lip);
            Assert.NotNull(stream);
            withLip += lip is null ? 0 : 1;
            var audio = Assert.IsType<PlayableAudio>(await AssetAudioSource.LoadAsync(session, line, token));
            var declared = XwmaFile.ReadLayout(stream).DecodedBytes;
            var pcmBytes = audio.FrameCount * audio.Channels * 2;
            total += pcmBytes;
            if (pcmBytes != declared)
            {
                Assert.Equal(declared - 1_024, pcmBytes);
                shortLines.Add(string.Join('/', line.VirtualPath.Replace('\\', '/').Split('/')[^2..]));
            }
        }

        Assert.Equal(499, withLip);
        Assert.Equal(139_407_360L, total);
        Assert.Equal(SpecialEditionShortLines, shortLines.Order(StringComparer.OrdinalIgnoreCase),
            StringComparer.OrdinalIgnoreCase);
    }

    private static readonly string[] SpecialEditionShortLines =
    [
        "maleeventonedaccented/mq101__0003ea81_1.fuz", "maleyoungeager/mq101__00026330_1.fuz",
        "maleyoungeager/mq101__000cd670_1.fuz"
    ];

    private static readonly AssetExtractionOptions Options = new(null, false, false, null, false, false,
        null, false, false, false, null, false, null, 0, null);

    private static AssetNode Find(AssetBrowseSession session, string memberPath)
    {
        var node = session.Root;
        foreach (var segment in memberPath.Split('/'))
        {
            node = Assert.Single(node.Children, child => child.Name.Equals(segment, StringComparison.OrdinalIgnoreCase));
        }

        return node;
    }

    private static IEnumerable<AssetNode> Files(AssetNode node) =>
        node.Children.Count == 0 ? [node] : node.Children.SelectMany(Files);

    private static int PcmPeak(ReadOnlySpan<byte> samples)
    {
        var peak = 0;
        for (var offset = 0; offset < samples.Length; offset += 2)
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
