using System.Buffers.Binary;
using System.Globalization;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Audio;
using BethesdaMultitool.Core.Media.Audio.Dialogue;
using BethesdaMultitool.Core.Utils;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>) checks that the Xbox 360 Skyrim voice lines reach the speaker box by the route
///     the Dialogue tab takes: the voice index lists every line of each voice archive, and a sampled line, resolved by
///     its plugin, INFO, response and voice, reaches the speaker box as the XWMA its FUZ stores, which
///     <see cref="DialogueAudioPayload.PlayableAsync" /> leaves as it is (only an <c>.xma</c> line is decoded there).
///     The speaker box hands those bytes to Windows first and then to an installed FFmpeg; this test decodes them with
///     the application's own FFmpeg XWMA decode (<see cref="XwmaFile.DecodeAsync" />, the one Explore &gt; Assets
///     uses), not the speaker box's provider, and compares the PCM with what FFmpeg gave outside the app.
/// </summary>
/// <remarks>
///     Measured December 17, 2026 outside the app (TestOutput/matrix-plan-20261116/SK-X360-VOICE-ROUTE/oracle:
///     voices_skyrim.py, voices_skyrim.txt, others.txt): Python read each archive from the public BSA layout (version
///     104, flags 0x43, nothing compressed), took each line's audio from its FUZ (version 1; a LIP of 0 to 7,321 bytes,
///     then RIFF XWMA) and FFmpeg 9.1 decoded every 8,000th line (path order, lower case, ordinal) by file path. The
///     archives hold 19,875, 41,336 and 438 files; 13 and 10 of the first two are not named as lines (outtakes, "_alt",
///     "duplicate_filename"). The peaks allow 2 for another FFmpeg build.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class SkyrimXbox360VoiceRouteRetailTests
{
    private const string Data = "The Elder Scrolls V - Skyrim (2011-9-27, X360 - Final)/extracted/Data/";
    private const string Voices = Data + "Skyrim - Voices.bsa";
    private const string Voices2 = Data + "Skyrim - Voices2.bsa";
    private const string VoicesExtra = Data + "Skyrim - VoicesExtra.bsa";

    /// <summary>
    ///     The sampled lines: archive, path, the LIP's length in the FUZ as the Python reader found it, and the rate,
    ///     channels, frames and peak FFmpeg gave.
    /// </summary>
    private static readonly (string Archive, string Path, int Lip, int Rate, int Channels, int Frames, int Peak)[]
        Samples =
        [
            (Voices, "skyrim.esm/crdogvoice/da03__0001c4d5_1.fuz", 0, 44_100, 1, 131_072, 26_419),
            (Voices, "skyrim.esm/malecommander/cw_cwcampaignfieldcomissio_00079801_1.fuz", 3_318, 44_100, 1, 104_448,
                25_891),
            (Voices, "skyrim.esm/maleslycynical/mq201party_mq201erikurbusi_000bc2a6_3.fuz", 7_321, 44_100, 1, 204_800,
                31_083),
            (Voices2, "skyrim.esm/crdogvoice/creaturedialoguedog__0005b2f0_1.fuz", 0, 44_100, 1, 10_240, 49),
            (Voices2, "skyrim.esm/femalenord/cwdialoguesoldiers01__0006b13a_1.fuz", 4_390, 44_100, 1, 131_072, 26_236),
            (Voices2, "skyrim.esm/maleargonian/voicepowers_shout01b_000445eb_1.fuz", 423, 44_100, 1, 28_672, 26_379),
            (Voices2, "skyrim.esm/maleelfhaughty/dialoguegeneric__000babe1_1.fuz", 2_219, 44_100, 1, 90_112, 21_373),
            (Voices2, "skyrim.esm/malenordcommander/mq104__000a4a1d_1.fuz", 1_639, 44_100, 1, 51_200, 22_178),
            (Voices2, "skyrim.esm/maleyoungeager/cwsharedco_cwsharedcombats_00073ebd_1.fuz", 1_686, 44_100, 1, 63_488,
                15_008),
            (VoicesExtra, "skyrim.esm/maleuniqueesbern/dialoguefo_dialoguefollowe_0007508e_1.fuz", 2_030, 44_100, 1,
                71_680, 9_806)
        ];

    /// <summary>
    ///     Every voice line of the archive is in the index, and each sampled line resolves to its one file, reaches the
    ///     speaker box as its FUZ's XWMA, and decodes to the PCM FFmpeg gave outside the app.
    /// </summary>
    /// <param name="archive">The archive, below Sample/Builds.</param>
    /// <param name="lines">The archive's voice lines, counted outside the app.</param>
    /// <param name="sampled">How many of <see cref="Samples" /> lie in it.</param>
    /// <returns>A task that completes when every sample was checked.</returns>
    [Theory]
    [InlineData(Voices, 19_862, 3)]
    [InlineData(Voices2, 41_326, 6)]
    [InlineData(VoicesExtra, 438, 1)]
    public async Task EveryLineIsIndexedAndSampledLinesPlayAsPcm(string archive, int lines, int sampled)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var relative = "Builds/" + archive;
        var path = RealAssetPaths.SampleFile(relative);
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage(relative));
        Assert.SkipUnless(FfmpegLocator.IsAvailable, "FFmpeg is required to decode retail XWMA.");
        var token = TestContext.Current.CancellationToken;
        await using var source = BethesdaBrowseSource.Open(ExploreSourcePlanner.Create(path, token),
            cancellationToken: token);
        var files = source.Session.FileSystem;
        var index = DialogueAudioIndex.Create(files.EnumerateFiles("sound/voice/"), token);
        Assert.Equal(lines, index.Entries.Count(static entry =>
            Path.GetExtension(entry.Audio.Path).Equals(".fuz", StringComparison.OrdinalIgnoreCase)));

        var samples = Samples.Where(sample => sample.Archive == archive).ToArray();
        Assert.Equal(sampled, samples.Length);
        foreach (var (_, line, lip, rate, channels, frames, peak) in samples)
        {
            var parts = line.Split('/');
            var stem = Path.GetFileNameWithoutExtension(parts[^1]).Split('_');
            var identity = new DialogueAudioIdentity(parts[0],
                uint.Parse(stem[^2], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture),
                byte.Parse(stem[^1], CultureInfo.InvariantCulture), string.Join('/', parts[1..^1]));
            var candidate = Assert.Single(index.Resolve(identity).Candidates);
            Assert.Equal("sound/voice/" + line, candidate.Audio.Path.Replace('\\', '/'), ignoreCase: true);

            var read = files.TryReadAllBytesBounded(candidate.Audio.Path,
                DialogueAudioPayload.ReadLimit(candidate.Audio.Path));
            Assert.NotNull(read);
            var payload = DialogueAudioPayload.Create(candidate.Audio, read, token);
            Assert.NotNull(payload.Container);
            Assert.Equal(lip, payload.Container.Lip.Length);

            var (bytes, convertedPcm) = await payload.PlayableAsync(candidate.Audio.Path, token);
            Assert.False(convertedPcm, line);
            Assert.True(bytes.Span.SequenceEqual(payload.Audio.Span), line);
            Assert.True(XwmaFile.HasSignature(bytes.Span), line);

            var pcm = await XwmaFile.DecodeAsync(bytes.ToArray(), token);
            var wave = RiffWaveFile.Parse(pcm, line);
            Assert.Equal((rate, channels, 16, frames * channels * 2),
                (wave.SampleRate, wave.Channels, wave.BitsPerSample, wave.DataLength));
            Assert.InRange(PcmPeak(pcm.AsSpan(PlayableAudio.WavHeaderBytes)), peak - 2, peak + 2);
        }
    }

    private static int PcmPeak(ReadOnlySpan<byte> samples)
    {
        var peak = 0;
        for (var offset = 0; offset + 1 < samples.Length; offset += 2)
        {
            peak = Math.Max(peak, Math.Abs((int)BinaryPrimitives.ReadInt16LittleEndian(samples[offset..])));
        }

        return peak;
    }
}
