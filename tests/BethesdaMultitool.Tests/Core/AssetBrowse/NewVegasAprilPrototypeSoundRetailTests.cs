using System.Buffers.Binary;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Audio;
using BethesdaMultitool.Core.Formats.Xma;
using BethesdaMultitool.Core.Utils;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>) checks that the April 17, 2010 New Vegas Xbox 360 prototype's sounds reach the
///     player through Explore &gt; Assets. The build ships no plugin: Explore lists its folder as four archives and the
///     credits, and each sound archive opens as Explore opens a chosen archive, with the content sniff. Every
///     <c>.xma</c> is offered to the player and passes the check <see cref="AssetAudioSource.LoadAsync" /> makes before
///     it hands the bytes to FFmpeg (<see cref="XmaWaveInput.TryRead" />); sampled sounds decode to the PCM FFmpeg
///     gives outside the app.
/// </summary>
/// <remarks>
///     Measured December 14, 2026 outside the app (TestOutput/matrix-plan-20261116/NV-LEAKS-AUDIO-TEST: bsa_census.py,
///     ffmpeg_samples.py and ffmpeg_pipe_check.py): Python read both archives from the public version 104 layout.
///     Fallout - Sound.bsa (archive flags 0x53) holds 5,225 members, all XMA with the fmt chunk first and format tag
///     0x166: 4,182 mono and 1,043 stereo, at 146 distinct rates. Fallout - MenuVoices.bsa (flags 0x43) holds 14,570
///     XMA voice lines, all mono (14,320 at 44,100 Hz, 242 at 48,000 and 8 at 22,050), and 1,317 lip files. Every
///     500th XMA of each archive in path order (lower case, backslashes, ordinal) was written out and decoded by FFmpeg
///     9.1 twice, by file path and from stdin with the app's own arguments: all 41 decoded with no error, and both ways
///     gave the same rate, channels, frames and peak. Each decoded length equals the PlayLength of the member's own
///     XMA2 header, except the first sample (stereo), which decodes 8 frames longer. The samples below are Fallout -
///     Sound.bsa's eleven and every 1,000th voice line; the peaks allow 2 for another FFmpeg build.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class NewVegasAprilPrototypeSoundRetailTests
{
    private const string Build = "Fallout - New Vegas (2010-4-17, X360 - Prototype)";
    private const string Sound = "Fallout - Sound.bsa";
    private const string MenuVoices = "Fallout - MenuVoices.bsa";

    /// <summary>The sampled sounds: their archive, path, and the rate, channels, frames and peak FFmpeg gave.</summary>
    private static readonly (string Archive, string Path, int Rate, int Channels, int Frames, int Peak)[] Samples =
    [
        (Sound, @"sound\fx\amb\abandonedshack\amb_abandonedshack_lp.xma", 44_100, 2, 1_662_464, 29_198),
        (Sound, @"sound\fx\amb\strip\partywalladistant\sfx_humanpartywalla_os_07.xma", 44_100, 1, 248_660, 9_577),
        (Sound, @"sound\fx\drs\containers\drs_trashcan_open.xma", 32_000, 1, 32_160, 13_659),
        (Sound, @"sound\fx\fst\dlc05spaceboots\fst_dlc05spaceboots_land.xma", 22_050, 1, 23_628, 28_800),
        (Sound, @"sound\fx\fx\minearc\fx_minearc_03.xma", 32_000, 1, 72_968, 5_687),
        (Sound, @"sound\fx\npc\brahmin\idle_breathing\npc_brahmin_idle_breathing_03.xma", 22_050, 1, 58_517, 10_622),
        (Sound, @"sound\fx\npc\human\npc_human_freezing_01.xma", 22_050, 1, 73_088, 3_257),
        (Sound, @"sound\fx\npc\sporeplant\scream\npc_sporeplant_scream_06.xma", 48_000, 1, 94_672, 28_397),
        (Sound, @"sound\fx\phy\shoppingcart\h\phy_shoppingcart_h_02.xma", 32_000, 1, 38_208, 32_768),
        (Sound, @"sound\fx\voc\robotlibertyprime\combat\voc_robotlibertyprime_combat_25.xma", 32_000, 1, 157_494,
            32_768),
        (Sound, @"sound\fx\wpn\riflerecharger\fire_3d\wpn_rechargerrifle_fire_3d_02.xma", 48_000, 1, 117_152, 32_768),
        (MenuVoices, @"sound\voice\falloutnv.esm\creatureghoul\tempvdialoguej_greeting_0008d1b4_1.xma", 44_100, 1,
            322_124, 24_828),
        (MenuVoices, @"sound\voice\falloutnv.esm\femaleadult01default\tempvfreeform188_greeting_000e8939_1.xma",
            44_100, 1, 245_698, 13_061),
        (MenuVoices, @"sound\voice\falloutnv.esm\femaleadult01default\tempvms18_vms18vms18marjorieto_0010fb19_2.xma",
            44_100, 1, 355_948, 20_622),
        (MenuVoices, @"sound\voice\falloutnv.esm\femaleadult02\tempvms38_vms38vms38redlucytop_00136b03_1.xma",
            44_100, 1, 125_306, 21_977),
        (MenuVoices, @"sound\voice\falloutnv.esm\femaleuniqueboyd\tempvfreeformm_vfreeformmccarr_000f9b6b_1.xma",
            44_100, 1, 33_578, 11_703),
        (MenuVoices, @"sound\voice\falloutnv.esm\maleadult01default\tempvdialoguet_vdialoguetestic_0013a0e6_1.xma",
            44_100, 1, 119_132, 20_695),
        (MenuVoices, @"sound\voice\falloutnv.esm\maleadult01default\tempvfreeformc_vfreeformcampgo_0010774b_1.xma",
            44_100, 1, 427_744, 27_501),
        (MenuVoices, @"sound\voice\falloutnv.esm\maleadult01default\tempvfreeformh_vfreeformhoover_0013d7d5_1.xma",
            44_100, 1, 155_912, 22_764),
        (MenuVoices, @"sound\voice\falloutnv.esm\maleadult01default\tempvhdassassi_greeting_0013a241_1.xma", 44_100, 1,
            86_056, 19_091),
        (MenuVoices, @"sound\voice\falloutnv.esm\maleadult01default\tempvms29_vms29vstreetdenniscr_001205a9_1.xma",
            44_100, 1, 306_822, 22_115),
        (MenuVoices, @"sound\voice\falloutnv.esm\maleadult01defaultb\tempvfreeformv_vms06thomashild_000eeecc_2.xma",
            44_100, 1, 365_386, 26_591),
        (MenuVoices, @"sound\voice\falloutnv.esm\maleadult02\vfreeformv_vvault11audiolo_000e9abe_22.xma", 48_000, 1,
            95_498, 19_679),
        (MenuVoices, @"sound\voice\falloutnv.esm\malegenericghoul\tempdoctors_doctormedical66yes_000377f8_1.xma",
            44_100, 1, 141_800, 24_930),
        (MenuVoices, @"sound\voice\falloutnv.esm\maleold01\tempvmsrsgloba_vmsrsglobalcomm_00122c41_1.xma", 44_100, 1,
            268_454, 26_322),
        (MenuVoices, @"sound\voice\falloutnv.esm\maleuniquerangerandy\vdialoguen_rangerandyusefu_0008f070_3.xma",
            44_100, 1, 413_400, 11_250)
    ];

    /// <summary>
    ///     Every XMA member is listed from the archive as a sound the player is offered, is read whole within the
    ///     player's limit and passes the check made before FFmpeg, with the format tag and channels measured outside
    ///     the app; the voice archive's lip files are listed and offered as no sound, and nothing else is listed.
    /// </summary>
    /// <param name="archive">The archive's file name in the build folder.</param>
    /// <param name="mono">The mono XMA members.</param>
    /// <param name="stereo">The stereo XMA members.</param>
    /// <param name="lips">The lip files.</param>
    /// <returns>A task that completes when every member was checked.</returns>
    [Theory]
    [InlineData(Sound, 4_182, 1_043, 0)]
    [InlineData(MenuVoices, 14_570, 0, 1_317)]
    public async Task EveryXmaIsOfferedAndReachesTheDecoder(string archive, int mono, int stereo, int lips)
    {
        var token = TestContext.Current.CancellationToken;
        await using var browse = Open(archive, token);
        var session = browse.Session;

        var layouts = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var lipCount = 0;
        var problems = new List<string>();
        foreach (var node in Files(session.Root))
        {
            token.ThrowIfCancellationRequested();
            if (!Path.GetFileName(node.Source).Equals(archive, StringComparison.OrdinalIgnoreCase))
            {
                problems.Add($"{node.VirtualPath}: listed from {node.Source}");
                continue;
            }

            var extension = Path.GetExtension(node.Name).ToLowerInvariant();
            if (extension == ".lip")
            {
                lipCount++;
                if (node.Kind == AssetNodeKind.Audio || AssetAudioSource.CanPlay(node))
                {
                    problems.Add($"{node.VirtualPath}: a lip file offered as a sound");
                }

                continue;
            }

            if (extension != ".xma")
            {
                problems.Add($"{node.VirtualPath}: an unexpected member");
                continue;
            }

            if (node.Kind != AssetNodeKind.Audio || !AssetAudioSource.CanPlay(node))
            {
                problems.Add($"{node.VirtualPath}: {node.Kind}, not offered to the player");
                continue;
            }

            var read = session.FileSystem.TryReadAllBytesBounded(node.VirtualPath, AssetAudioSource.XmaPreviewBudget);
            if (read is null || !string.Equals(read.Entry.Source, node.Source, StringComparison.Ordinal) ||
                !XmaWaveInput.TryRead(read.Data, out var input) ||
                !read.Data.AsSpan(input.FormatOffset, 4).SequenceEqual("fmt "u8))
            {
                problems.Add($"{node.VirtualPath}: refused before the decoder");
                continue;
            }

            var format = read.Data.AsSpan(input.FormatOffset + 8);
            var tag = BinaryPrimitives.ReadUInt16LittleEndian(format);
            var channels = BinaryPrimitives.ReadUInt16LittleEndian(format[2..]);
            var key = $"tag 0x{tag:x} {channels} ch";
            layouts[key] = layouts.GetValueOrDefault(key) + 1;
        }

        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems.Take(20)));
        var expected = new SortedDictionary<string, int>(StringComparer.Ordinal);
        if (mono > 0)
        {
            expected["tag 0x166 1 ch"] = mono;
        }

        if (stereo > 0)
        {
            expected["tag 0x166 2 ch"] = stereo;
        }

        Assert.Equal(expected, layouts);
        Assert.Equal(lips, lipCount);
    }

    /// <summary>
    ///     Each sampled sound decodes, through the preparation the Assets pane awaits, to the rate, channels and frames
    ///     FFmpeg gave outside the app, as canonical 16-bit PCM with the measured peak.
    /// </summary>
    /// <param name="archive">The archive's file name in the build folder.</param>
    /// <returns>A task that completes when every sample was checked.</returns>
    [Theory]
    [InlineData(Sound)]
    [InlineData(MenuVoices)]
    public async Task SampledSoundsDecodeToThePcmFfmpegGaveOutsideTheApp(string archive)
    {
        var token = TestContext.Current.CancellationToken;
        await using var browse = Open(archive, token);
        Assert.SkipUnless(FfmpegLocator.IsAvailable, "FFmpeg is required to decode retail XMA.");
        var session = browse.Session;
        var nodes = Files(session.Root).ToDictionary(node => node.VirtualPath.Replace('/', '\\'),
            StringComparer.OrdinalIgnoreCase);

        var samples = Samples.Where(sample => sample.Archive == archive).ToArray();
        Assert.Equal(archive == Sound ? 11 : 15, samples.Length);
        foreach (var (_, path, rate, channels, frames, peak) in samples)
        {
            Assert.True(nodes.TryGetValue(path, out var node), path);
            var audio = Assert.IsType<PlayableAudio>(await AssetAudioSource.LoadAsync(session, node, token));
            Assert.Equal((rate, channels, 16, frames),
                (audio.SampleRate, audio.Channels, audio.BitsPerSample, audio.FrameCount));

            var wave = RiffWaveFile.Parse(audio.Riff, node.Name);
            Assert.Equal((rate, channels, 16, frames * channels * 2),
                (wave.SampleRate, wave.Channels, wave.BitsPerSample, wave.DataLength));
            Assert.InRange(PcmPeak(audio.Riff.AsSpan(PlayableAudio.WavHeaderBytes)), peak - 2, peak + 2);
        }
    }

    /// <summary>A sound archive of the build opened as Explore opens a chosen archive, with the sniff.</summary>
    private static BethesdaBrowseSource Open(string archive, CancellationToken token)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var relative = $"Builds/{Build}/{archive}";
        var path = RealAssetPaths.SampleFile(relative);
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage(relative));
        return BethesdaBrowseSource.Open(ExploreSourcePlanner.Create(path, token), sniffContent: true, token);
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

    private static IEnumerable<AssetNode> Files(AssetNode node) =>
        node.Children.Count == 0 ? [node] : node.Children.SelectMany(Files);
}
