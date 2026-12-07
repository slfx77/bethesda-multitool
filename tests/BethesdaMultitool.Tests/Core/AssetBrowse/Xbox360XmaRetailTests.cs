using System.Buffers.Binary;
using System.IO.Compression;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Audio;
using BethesdaMultitool.Core.Utils;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>Opens four retail sound archives through the Assets browser and decodes the selected effect.</summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class Xbox360XmaRetailTests
{
    private const string Radiation = "sound/fx/ui/pipboy/radiation/a/ui_pipboy_radiation_a_01.xma";

    [Theory]
    [InlineData("Builds/The Elder Scrolls IV - Oblivion (2006-2-13, X360 - Final)/data/Sounds/Oblivion - Sounds.bsa",
        "sound/fx/ui/lock/pickscrape/ui_lock_pickscrape_01.xma", 44_100, 7_978, 18_625)]
    [InlineData("Builds/Fallout 3 (2008-8-22, X360 - Final)/Data/Fallout - Sound.bsa",
        Radiation, 22_050, 44_107, 10_155)]
    [InlineData("Builds/Fallout - New Vegas (2010-8-22, X360 - Final)/Data/Fallout - Sound.bsa",
        Radiation, 22_050, 44_107, 10_395)]
    [InlineData("Builds/The Elder Scrolls V - Skyrim (2011-9-27, X360 - Final)/extracted/Data/Skyrim - Sounds.bsa",
        "sound/fx/npc/wolf/attack/a/npc_wolf_attack_a_01.xma", 44_100, 13_034, 12_242)]
    public async Task SelectedRetailEffectDecodesToMeasuredPcm(string archivePath, string memberPath,
        int sampleRate, int frames, int peak)
    {
        ArgumentNullException.ThrowIfNull(memberPath);
        BucketBTestGuard.SkipUnlessEnabled();
        var archive = RealAssetPaths.SampleFile(archivePath);
        Assert.SkipWhen(archive is null, RealAssetPaths.SkipMessage(archivePath));
        Assert.SkipUnless(FfmpegLocator.IsAvailable, "FFmpeg is required to decode retail XMA.");
        var token = TestContext.Current.CancellationToken;
        using var session = AssetBrowseSession.OpenArchive(archive, sniffContent: true, cancellationToken: token);
        var node = session.Root;
        foreach (var segment in memberPath.Split('/'))
        {
            node = Assert.Single(node.Children, child => child.Name.Equals(segment, StringComparison.OrdinalIgnoreCase));
        }

        Assert.Equal(memberPath, node.VirtualPath.Replace('\\', '/'), ignoreCase: true);
        Assert.Equal(AssetNodeKind.Audio, node.Kind);
        Assert.True(AssetAudioSource.CanPlay(node));
        var result = await AssetAudioSource.LoadAsync(session, node, token);
        var audio = Assert.IsType<PlayableAudio>(result);
        Assert.Equal(sampleRate, audio.SampleRate);
        Assert.Equal(1, audio.Channels);
        Assert.Equal(16, audio.BitsPerSample);
        Assert.Equal(frames, audio.FrameCount);

        var wave = RiffWaveFile.Parse(audio.Riff, node.Name);
        Assert.Equal(sampleRate, wave.SampleRate);
        Assert.Equal(1, wave.Channels);
        Assert.Equal(16, wave.BitsPerSample);
        Assert.Equal(frames * 2, wave.DataLength);
        Assert.InRange(PcmPeak(audio.Riff.AsSpan(PlayableAudio.WavHeaderBytes)), peak - 2, peak + 2);
    }

    [Fact]
    public async Task DecodeCommandWritesFallout3StereoMusicWithFormatAfterData()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        const string relative = "Builds/Fallout 3 (2008-8-22, X360 - Final)/Data/Music/Battle/Finale/Battle_03.xma";
        var source = RealAssetPaths.SampleFile(relative);
        Assert.SkipWhen(source is null, RealAssetPaths.SkipMessage(relative));
        Assert.SkipUnless(FfmpegLocator.IsAvailable, "FFmpeg is required to decode retail XMA.");
        using var output = new CliExeRunner.TempDirectory();
        var token = TestContext.Current.CancellationToken;
        var run = await CliExeRunner.RunAsync(["audio", "decode", source, "-o", output.Path], token);
        Assert.True(run.ExitCode == 0, run.Describe());
        var bytes = await File.ReadAllBytesAsync(Path.Combine(output.Path, "Battle_03.wav"), token);
        var wave = RiffWaveFile.Parse(bytes, "Battle_03.wav");
        Assert.Equal((44_100, 16, 2, 528_816), (wave.SampleRate, wave.BitsPerSample, wave.Channels, wave.DataLength));
    }

    [Fact]
    public async Task ArchiveBatchKeepsXmaMembersWithTheSameFileName()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        const string relative = "Builds/Fallout 3 (2008-8-22, X360 - Final)/Data/Music/Battle/Finale/Battle_03.xma";
        var source = RealAssetPaths.SampleFile(relative);
        Assert.SkipWhen(source is null, RealAssetPaths.SkipMessage(relative));
        Assert.SkipUnless(FfmpegLocator.IsAvailable, "FFmpeg is required to decode retail XMA.");
        using var temporary = new CliExeRunner.TempDirectory();
        var archive = Path.Combine(temporary.Path, "voices.zip");
        var token = TestContext.Current.CancellationToken;
        await using (var zip = await ZipFile.OpenAsync(archive, ZipArchiveMode.Create, token))
        {
            await zip.CreateEntryFromFileAsync(source, "first/line.xma", CompressionLevel.NoCompression, token);
            await zip.CreateEntryFromFileAsync(source, "second/line.xma", CompressionLevel.NoCompression, token);
        }
        var output = Path.Combine(temporary.Path, "decoded");
        var run = await CliExeRunner.RunAsync(["audio", "decode", archive, "--all", "-o", output], token);
        Assert.True(run.ExitCode == 0, run.Describe());
        var first = await File.ReadAllBytesAsync(Path.Combine(output, "first", "line.wav"), token);
        var second = await File.ReadAllBytesAsync(Path.Combine(output, "second", "line.wav"), token);
        Assert.Equal(528_816, RiffWaveFile.Parse(first, "line.wav").DataLength);
        Assert.Equal(first, second);
        Assert.False(File.Exists(Path.Combine(output, "line.wav")));
    }

    private static int PcmPeak(ReadOnlySpan<byte> samples)
    {
        var peak = 0;
        for (var offset = 0; offset < samples.Length; offset += 2)
        {
            peak = Math.Max(peak, Math.Abs((int)BinaryPrimitives.ReadInt16LittleEndian(samples[offset..])));
        }
        return peak;
    }
}
