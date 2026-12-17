using System.Security.Cryptography;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Audio;
using BethesdaMultitool.Core.Utils;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Browsing;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>) checks that the Xbox 360 Oblivion's 28 loose music tracks, XMA under
///     <c>data\Music</c>, play in Explore &gt; Assets and decode through <c>audio decode</c>, each to the samples
///     FFmpeg decodes from the file by path outside the app.
/// </summary>
/// <remarks>
///     Measured December 17, 2026 by <c>TestOutput/matrix-plan-20261116/OB-X360-MUSIC/oracle/music.py</c> (its output
///     beside it): FFmpeg 9.1 reads every track as <c>xma1</c> at 44,100 Hz in stereo and decodes it to 16-bit PCM with
///     no error; the expectations are each track's frames and the SHA-256 of its PCM. The 28 tracks under
///     <c>Data2\Music</c> are the same bytes.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class OblivionXbox360MusicRetailTests
{
    private const string Build = "Builds/The Elder Scrolls IV - Oblivion (2006-2-13, X360 - Final)";

    /// <summary>Each track: its path under <c>data</c>, channels, frames and the SHA-256 of FFmpeg's PCM.</summary>
    private static readonly Track[] Tracks =
    [
        new("Music/Battle/battle_01.xma", 2, 5_649_716,
            "41279930d1dc8f2997145fd6f0adac442805dfa22786c21cd348c19692e99c90"),
        new("Music/Battle/battle_02.xma", 2, 2_949_729,
            "ac9ab4f8ee26f60364628169ec07e890d7104b52b8a900593b2f75a7c5ba18fe"),
        new("Music/Battle/battle_03.xma", 2, 2_721_978,
            "68e74336f44e9a3adddcc2fd3697d49228cc4c1e5b463c6ed4e0312149e5703a"),
        new("Music/Battle/battle_04.xma", 2, 3_342_138,
            "e32352acfdad0e2bd19fb0f4722d7137b6adbb9dfc06c041e6db5f158ae288c3"),
        new("Music/Battle/battle_05.xma", 2, 3_281_467,
            "ba8dd81651b9c450bbb26915bc4d5f6b85f6fff41b96a47b13b8d57db806009e"),
        new("Music/Battle/battle_06.xma", 2, 3_572_803,
            "ad9c184e34f6a6b37ab4c5d4393d44bff171c42b16407b2d087ba6ebcd9aead0"),
        new("Music/Battle/battle_07.xma", 2, 3_063_834,
            "4a9f553026f6c40fe1b5981ac13c12c05089a775001eb1343ca79ed600cca32c"),
        new("Music/Battle/battle_08.xma", 2, 3_013_807,
            "d0de6127c9718d33cec380d9a7b99e4b3f9339b8217cfdf15526d9e649dd4625"),
        new("Music/Dungeon/Dungeon_01_v2.xma", 2, 4_506_287,
            "2fae8c92233405a12dab42d57b2554494ed2e74541748d929ede5a75140698e6"),
        new("Music/Dungeon/Dungeon_02.xma", 2, 6_702_500,
            "7afea2aee42cee2dd8b9d2ca700192259695f1a7a1a03b8428468f1d306e0a98"),
        new("Music/Dungeon/dungeon_03.xma", 2, 2_855_146,
            "e3f5632367c6d1831643a0d0e39da5e748f4d8d18eb54660824d0ddd90e24961"),
        new("Music/Dungeon/dungeon_04.xma", 2, 3_114_259,
            "76662eab9343d6b768937906376e73a98a8a6a5a52e6e6a5b755353280bb5295"),
        new("Music/Dungeon/dungeon_05.xma", 2, 2_900_260,
            "cfce76b20d425d041a1198d1d2d960af7614390645573fc47ea841538ef9bc52"),
        new("Music/Explore/atmosphere_01.xma", 2, 6_545_449,
            "24afb0377a179cd64c9323c071797318109ebd8aefa7937b127c18a41964b3d5"),
        new("Music/Explore/atmosphere_03.xma", 2, 11_437_600,
            "ba34edb21e113e9834d8221dd087ba3ccc4118c71651b4ceafa46983679c9ab7"),
        new("Music/Explore/atmosphere_04.xma", 2, 12_415_722,
            "44a9fb5240ec08e886a8f15260413f9f9615f26dc704c858ffea8f1b56b026fb"),
        new("Music/Explore/atmosphere_06.xma", 2, 8_168_047,
            "1bcc1ffb68d2023dff8ef29e152c5a32f163c41707212f8b35c181b148366a3d"),
        new("Music/Explore/atmosphere_07.xma", 2, 9_261_681,
            "bb1e288df1550076a2783f986c2618b7c407cfc1d1259db643dd3ec7e5bd0c34"),
        new("Music/Explore/atmosphere_08.xma", 2, 10_785_170,
            "3da13eaea25a149af423d0e46d309786b01e7543b1a4022d9c322c159d8e5624"),
        new("Music/Explore/atmosphere_09.xma", 2, 11_072_022,
            "2432523cf8fe1fa57d3836f10725ae9fa41c35fdb952de0a4674b01bc18dffe8"),
        new("Music/Public/town_01.xma", 2, 7_560_028,
            "b7270f63805835e1dc131295b8cb835fa61668f02c406faaee586e14938464de"),
        new("Music/Public/town_02.xma", 2, 6_415_857,
            "69455431c561390c2ce7c75403c31e8c6b72fd05cd1e10c6df3177b27597bc7b"),
        new("Music/Public/town_03.xma", 2, 7_779_933,
            "41cab2348ed75ceaa9984e68c44cba751007ed14b9a328fa1f71ff90768ffc44"),
        new("Music/Public/town_04.xma", 2, 5_518_821,
            "9da7ae8a50aeb6e7c737753b0a6a6d06810a3036769e0af93cbd98b0be65b3d3"),
        new("Music/Public/town_05.xma", 2, 5_765_868,
            "30a7d8a443d076320526e0685bb4e55fdd2fb5243872e5ae72d61cf3013e24c7"),
        new("Music/Special/death.xma", 2, 594_989,
            "5fe6bfeeecd4e27343740b63f06fc7c47e0ab1ffb70f642a293e6a3117ca4b77"),
        new("Music/Special/success.xma", 2, 779_708,
            "ee016c3f7a1862139a21cb2cc712511c067436b3d5c382b250416f2e50379be7"),
        new("Music/Special/tes4title.xma", 2, 4_892_131,
            "e8240a481c62323b2e9e692b828fcae474025a29cba8147f295d6a291a1bb0a4")
    ];

    /// <summary>
    ///     Explore opens the build folder as it opens any build, lists the 28 tracks as sound, and hands each to the
    ///     player as the PCM FFmpeg decodes from it.
    /// </summary>
    [Fact]
    public async Task EveryTrackPlaysInAssetsAsFfmpegDecodesIt()
    {
        var folder = RequireBuild();
        var token = TestContext.Current.CancellationToken;
        var plan = ExploreSourcePlanner.Create(folder, token);
        await using var browser = new BrowserSession();
#pragma warning disable CA2000 // ownership passes to the browser on publication, which disposes it
        var source = BethesdaBrowseSource.Open(plan, sniffContent: true, token);
        await browser.ReplaceAsync(source, token);
#pragma warning restore CA2000
        var session = source.Session;
        var music = Files(session.Root)
            .Where(static node => Path.GetExtension(node.Name).Equals(".xma", StringComparison.OrdinalIgnoreCase) &&
                                  Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(
                                      node.VirtualPath.Replace('\\', '/')))) is { } top &&
                                  top.Equals("Music", StringComparison.OrdinalIgnoreCase))
            .ToList();
        Assert.Equal(Tracks.Select(static track => track.Path.ToUpperInvariant()).Order(StringComparer.Ordinal),
            music.Select(static node => Tail(node.VirtualPath)).Order(StringComparer.Ordinal));

        foreach (var track in Tracks)
        {
            var node = Assert.Single(music,
                node => Tail(node.VirtualPath).Equals(track.Path, StringComparison.OrdinalIgnoreCase));
            Assert.True(node.Kind == AssetNodeKind.Audio && AssetAudioSource.CanPlay(node), track.Path);
            var audio = Assert.IsType<PlayableAudio>(await AssetAudioSource.LoadAsync(session, node, token));
            Assert.Equal((track.Path, 44_100, track.Channels, 16, track.Frames),
                (track.Path, audio.SampleRate, audio.Channels, audio.BitsPerSample, audio.FrameCount));
            Assert.Equal((track.Path, track.PcmSha256), (track.Path, PcmSha256(audio.Riff, node.Name)));
        }
    }

    /// <summary><c>audio decode</c> writes each track as a 16-bit PCM WAV of the samples FFmpeg decodes.</summary>
    [Fact]
    public async Task AudioDecodeWritesEveryTrackAsFfmpegDecodesIt()
    {
        var folder = RequireBuild();
        var token = TestContext.Current.CancellationToken;
        using var output = new CliExeRunner.TempDirectory();
        foreach (var track in Tracks)
        {
            var target = Path.Combine(output.Path, Path.GetDirectoryName(track.Path)!);
            var run = await CliExeRunner.RunAsync(["audio", "decode", Path.Combine(folder, "data", track.Path), "-o",
                target], token);
            Assert.True(run.ExitCode == 0, track.Path + ": " + run.Describe());
            var name = Path.ChangeExtension(Path.GetFileName(track.Path), ".wav");
            var wave = await File.ReadAllBytesAsync(Path.Combine(target, name), token);
            var parsed = RiffWaveFile.Parse(wave, name);
            Assert.Equal((track.Path, 44_100, track.Channels, 16, track.Frames),
                (track.Path, parsed.SampleRate, parsed.Channels, parsed.BitsPerSample, parsed.FrameCount));
            Assert.Equal((track.Path, track.PcmSha256), (track.Path, PcmSha256(wave, name)));
        }
    }

    private static string RequireBuild()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var folder = RealAssetPaths.SampleDirectory(Build);
        Assert.SkipWhen(folder is null, RealAssetPaths.SkipMessage(Build));
        Assert.SkipUnless(FfmpegLocator.IsAvailable, "FFmpeg is required to decode retail XMA.");
        return folder!;
    }

    private static string PcmSha256(byte[] riff, string name)
    {
        var wave = RiffWaveFile.Parse(riff, name);
        return Convert.ToHexStringLower(SHA256.HashData(riff.AsSpan(wave.DataOffset, wave.DataLength)));
    }

    /// <summary>A node's last three path segments, upper case: <c>MUSIC/BATTLE/BATTLE_01.XMA</c>.</summary>
    private static string Tail(string virtualPath) =>
        string.Join('/', virtualPath.Replace('\\', '/').Split('/')[^3..]).ToUpperInvariant();

    private static IEnumerable<AssetNode> Files(AssetNode node) =>
        node.Children.Count == 0 ? [node] : node.Children.SelectMany(Files);

    /// <summary>One track as the outside read gives it.</summary>
    private sealed record Track(string Path, int Channels, int Frames, string PcmSha256);
}
