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
///     Opt-in (<c>RUN_BUCKET_B=1</c>) checks that the Xbox 360 voice lines of Fallout 3, New Vegas and Oblivion reach
///     the speaker box as PCM: the voice index lists every line of the build's voice archive, and a sampled line,
///     resolved by its plugin, INFO, response and voice through the route the Dialogue tab takes, decodes through
///     <see cref="DialogueAudioPayload.PlayableAsync" /> to the PCM FFmpeg gives outside the app.
/// </summary>
/// <remarks>
///     Measured December 17, 2026 outside the app (TestOutput/matrix-plan-20261116/XMA-VOICES/oracle: voices.py,
///     layouts.py and depth.py): Python read each archive from the public BSA layout, and FFmpeg 9.1 decoded every
///     4,000th line (path order, lower case, ordinal) by file path. Fallout 3's 25,815 lines are RIFF chunks data,
///     XMA2, seek; New Vegas's 52,647 are fmt (XMA2, 0x166), seek, data, and each decoded length equals the PlayLength
///     of its own fmt chunk; Oblivion's 21,639 (7,611 female, 14,028 male) are fmt (XMA, 0x165), data, seek. The peaks
///     allow 2 for another FFmpeg build.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class Xbox360XmaVoicesRetailTests
{
    private const string Fallout3 = "Fallout 3 (2008-8-22, X360 - Final)/Data/Fallout - Voices.bsa";
    private const string NewVegas = "Fallout - New Vegas (2010-8-22, X360 - Final)/Data/Fallout - Voices1.bsa";

    private const string Oblivion = "The Elder Scrolls IV - Oblivion (2006-2-13, X360 - Final)/Data2/" +
                                    "Voices Dialogue/Oblivion - Voices Dialogue.bsa";

    /// <summary>The sampled lines: archive, path, and the rate, channels, frames and peak FFmpeg gave.</summary>
    private static readonly (string Archive, string Path, int Rate, int Channels, int Frames, int Peak)[] Samples =
    [
        (Fallout3, "fallout3.esm/creatureferalghoul/genericferalghoul_attack_0007ae76_1.xma", 44_100, 1, 91_648,
            21_144),
        (Fallout3, "fallout3.esm/femaleadult02/genericbrotherhood_hit_00086ceb_1.xma", 44_100, 1, 42_785, 27_271),
        (Fallout3, "fallout3.esm/femaleold01/genericfriendlyfire_hit_000345b8_1.xma", 44_100, 1, 38_239, 21_693),
        (Fallout3, "fallout3.esm/maleadult01defaultb/dialogueme_megdocchurchmed_00022860_1.xma", 44_100, 1, 274_579,
            23_232),
        (Fallout3, "fallout3.esm/maleadult05/dialoguegnr_hello_000a6d4f_1.xma", 44_100, 1, 111_337, 23_222),
        (Fallout3, "fallout3.esm/malegroupraider/genericraider_hello_00028d88_1.xma", 44_100, 1, 184_594, 18_274),
        (Fallout3, "fallout3.esm/maleuniquesimms/ms11_hello_000bea20_1.xma", 44_100, 1, 138_861, 29_359),
        (NewVegas, "falloutnv.esm/creatureferalghoul/genericferalghoul_attack_0007ae76_1.xma", 24_000, 1, 27_176,
            17_331),
        (NewVegas, "falloutnv.esm/femaleadult02/vdialoguen_greeting_001564c0_1.xma", 24_000, 1, 28_463, 28_500),
        (NewVegas, "falloutnv.esm/femaleadult04/vms29a_vms29avfsgloriavang_00126f8c_6.xma", 24_000, 1, 62_103, 18_144),
        (NewVegas, "falloutnv.esm/femaleadult09/vdialoguethestrip_greeting_001756ad_1.xma", 24_000, 1, 150_671, 24_271),
        (NewVegas, "falloutnv.esm/femaleold02/vdialoguen_greeting_00163c0d_1.xma", 24_000, 1, 109_035, 18_019),
        (NewVegas, "falloutnv.esm/maleadult01default/vdialogueg_murdernocrime_00175131_1.xma", 24_000, 1, 51_538,
            20_822),
        (NewVegas, "falloutnv.esm/maleadult01defaultb/ves34vault_greeting_0015e9da_1.xma", 24_000, 1, 51_491, 21_994),
        (NewVegas, "falloutnv.esm/maleadult03/vdialogueh_greeting_0017574f_1.xma", 24_000, 1, 82_849, 30_241),
        (NewVegas, "falloutnv.esm/maleadult05/generic_hello_0017529a_1.xma", 24_000, 1, 13_288, 15_766),
        (NewVegas, "falloutnv.esm/maleadult06/vdialogues_vdialoguesharec_00140405_1.xma", 24_000, 1, 179_894, 17_945),
        (NewVegas, "falloutnv.esm/maleadult09/vdialoguefreeside_greeting_001555a0_1.xma", 24_000, 1, 88_873, 14_439),
        (NewVegas, "falloutnv.esm/maleold01/vdialoguen_greeting_001564ea_1.xma", 24_000, 1, 114_374, 18_870),
        (NewVegas, "falloutnv.esm/maleuniquecaesar/vdialoguecaesar_greeting_00152a16_2.xma", 24_000, 1, 125_840,
            13_194),
        (NewVegas, "falloutnv.esm/robotvictor/vdialoguesecuritron_murder_0015ef0b_1.xma", 48_000, 1, 61_472, 29_033),
        (Oblivion, "oblivion.esm/argonian/f/arenadialogue_greeting_0002a7c1_1.xma", 44_100, 1, 254_539, 32_638),
        (Oblivion, "oblivion.esm/breton/m/ms16_guilbertjemanetopic_00023e88_3.xma", 44_100, 1, 174_937, 31_797),
        (Oblivion, "oblivion.esm/high elf/m/ms10_greeting_0003c2a5_1.xma", 44_100, 1, 256_006, 32_154),
        (Oblivion, "oblivion.esm/imperial/m/dark08whodunit_dovesidrantopic_0002870f_1.xma", 44_100, 1, 454_504,
            32_003),
        (Oblivion, "oblivion.esm/imperial/m/tg06atonement_tg06theranis_000104de_1.xma", 44_100, 1, 447_315, 31_636),
        (Oblivion, "oblivion.esm/redguard/f/nqdwilderness_infogeneral_0018bc7b_1.xma", 44_100, 1, 215_478, 27_984)
    ];

    /// <summary>
    ///     Every voice line of the archive is in the index, and each sampled line resolves to its one file and plays as
    ///     the PCM FFmpeg gave outside the app.
    /// </summary>
    /// <param name="archive">The archive, below Sample/Builds.</param>
    /// <param name="lines">The archive's voice lines, counted outside the app.</param>
    /// <param name="sampled">How many of <see cref="Samples" /> lie in it.</param>
    /// <returns>A task that completes when every sample was checked.</returns>
    [Theory]
    [InlineData(Fallout3, 25_815, 7)]
    [InlineData(NewVegas, 52_647, 14)]
    [InlineData(Oblivion, 21_639, 6)]
    public async Task EveryLineIsIndexedAndSampledLinesPlayAsPcm(string archive, int lines, int sampled)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var relative = "Builds/" + archive;
        var path = RealAssetPaths.SampleFile(relative);
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage(relative));
        Assert.SkipUnless(FfmpegLocator.IsAvailable, "FFmpeg is required to decode retail XMA.");
        var token = TestContext.Current.CancellationToken;
        await using var source = BethesdaBrowseSource.Open(ExploreSourcePlanner.Create(path, token),
            cancellationToken: token);
        var files = source.Session.FileSystem;
        var index = DialogueAudioIndex.Create(files.EnumerateFiles("sound/voice/"), token);
        Assert.Equal(lines, index.Entries.Count(static entry =>
            Path.GetExtension(entry.Audio.Path).Equals(".xma", StringComparison.OrdinalIgnoreCase)));

        var samples = Samples.Where(sample => sample.Archive == archive).ToArray();
        Assert.Equal(sampled, samples.Length);
        foreach (var (_, line, rate, channels, frames, peak) in samples)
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
            var (bytes, convertedPcm) = await payload.PlayableAsync(candidate.Audio.Path, token);

            Assert.True(convertedPcm, line);
            var wave = RiffWaveFile.Parse(bytes.Span, line);
            Assert.Equal((rate, channels, 16, frames * channels * 2),
                (wave.SampleRate, wave.Channels, wave.BitsPerSample, wave.DataLength));
            Assert.InRange(PcmPeak(bytes.Span[PlayableAudio.WavHeaderBytes..]), peak - 2, peak + 2);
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
