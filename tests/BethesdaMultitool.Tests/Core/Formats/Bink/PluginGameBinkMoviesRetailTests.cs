// ORIGINAL CLEAN-ROOM TESTS for the ORIGINAL CLEAN-ROOM Bink decoder under src/BethesdaMultitool/Core/Formats/Bink/, on
// the movies the plugin games ship. NO FFmpeg- or libav-derived code, and no other third-party Bink implementation, was
// consulted. ffprobe was run only as a sealed black box, to count each movie's frames and audio streams and read its
// size and rate.

using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Bink;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Media;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Bink;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>) checks that the plugin games' Bink movies open through the seam Explore's
///     Assets view plays them with, and decode: every loose <c>.bik</c> of the corpus's Morrowind to Skyrim Special
///     Edition builds on PC, disc and console and of three New Vegas Xbox 360 prototypes (201 movies in 23 builds),
///     and the movies inside the Bloodmoon and Oblivion installer sets, which are Steam's files byte for byte (28 in
///     three sets). The corpus's other loose <c>.bik</c> files are Fallout Tactics' and Brotherhood of Steel Xbox's,
///     which <see cref="BinkRetailCorpusTests" /> reads, the movies the decoder was built against.
/// </summary>
/// <remarks>
///     The expectations are ffprobe's, measured on every file on December 14, 2026: the number of movies in a
///     build's video folders (no build holds a loose <c>.bik</c> anywhere else), the sum of their
///     <c>duration_ts</c>, the number of their audio streams, and the censuses of <c>width</c> x <c>height</c> and
///     <c>r_frame_rate</c>. All 201 are <c>BIKi</c>. Each movie is read through a session opened on its own folder
///     or installer set and opened by <see cref="ClassicDecodedMediaDecoders" />, which must choose the Bink
///     adapter; the adapter's first frame equals a separately driven <see cref="BinkVideoDecoder" />'s, and that
///     decoder's first <see cref="CheckedFrames" /> frames each end their chroma planes exactly on the frame end,
///     the check a single mis-read bit fails (<see cref="BinkRetailCorpusTests" />). The adapter must describe one
///     supported track per audio stream ffprobe counts and play the first (<see cref="BinkSoundtrackRetailTests" />
///     checks the samples).
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class PluginGameBinkMoviesRetailTests
{
    private const int CheckedFrames = 24;

    /// <summary>Every Bink movie of one build opens through the seam and decodes as ffprobe counts it.</summary>
    /// <param name="build">The corpus build under <c>Sample/Builds</c>.</param>
    /// <param name="folders">The build's video folders, separated by <c>|</c>.</param>
    /// <param name="movies">ffprobe's count of <c>.bik</c> files in them.</param>
    /// <param name="frames">The sum of ffprobe's <c>duration_ts</c> over those files.</param>
    /// <param name="audio">ffprobe's count of their audio streams.</param>
    /// <param name="sizes">ffprobe's census of <c>width</c> x <c>height</c>, keys in ordinal order.</param>
    /// <param name="rates">ffprobe's census of <c>r_frame_rate</c>, keys in ordinal order.</param>
    /// <returns>A task that completes when every movie of the build was checked.</returns>
    [Theory]
    [InlineData("Fallout - New Vegas (2010-7-21, X360 - Prototype)", "FalloutNV/Data/Video", 5, 14_778, 3,
        "1280x720=5", "10000000/333333=4;10000000/333667=1")]
    [InlineData("Fallout - New Vegas (2010-8-22, X360 - Final)", "Data/Video", 1, 8_692, 1,
        "1280x720=1", "10000000/333333=1")]
    [InlineData("Fallout - New Vegas (2010-8-22, X360 - Prototype)", "Diskuild_1.0.0.252/Data/Video", 1, 8_692, 1,
        "1280x720=1", "10000000/333333=1")]
    [InlineData("Fallout - New Vegas (2010-9-5, PS3 - Final)", "PS3_GAME/USRDIR/DATA/VIDEO", 1, 8_692, 1,
        "1280x720=1", "10000000/333333=1")]
    [InlineData("Fallout - New Vegas (2010-9-16, Steam Disc - Final)", "FalloutNV/Data/Video", 1, 8_692, 1,
        "1280x720=1", "10000000/333333=1")]
    [InlineData("Fallout - New Vegas (2011-2-15, X360 - Prototype)", "FalloutNV/Data/Video", 2, 9_373, 2,
        "1280x720=1;640x360=1", "10000000/333333=1;10000000/333667=1")]
    [InlineData("Fallout - New Vegas (2022-5-24, Steam - Final)", "Data/Video", 1, 8_692, 1,
        "1280x720=1", "10000000/333333=1")]
    [InlineData("Fallout 3 (2008-8-22, X360 - Final)", "Data/Video", 32, 20_994, 32,
        "1280x720=32", "2997/100=32")]
    [InlineData("Fallout 3 (2008-9-26, PC - Final)", "Game/Data/Video", 32, 20_994, 32,
        "1280x720=32", "2997/100=32")]
    [InlineData("Fallout 3 (2026-2-15, Steam - Final)", "Data/Video", 35, 23_398, 34,
        "1280x720=35", "2997/100=35")]
    [InlineData("The Elder Scrolls III - Morrowind (2002-4-26, PC - Final)", "Video", 6, 9_911, 4,
        "640x480=6", "30/1=1;3356/115=1;37800/1259=1;4051/135=1;481/16=1;58500/1949=1")]
    [InlineData("The Elder Scrolls III - Morrowind (2002-5-18, Xbox - Final)", "Data Files/Video", 8, 12_687, 4,
        "640x480=8", "30/1=2;30000/1001=1;3356/115=1;37800/1259=1;4051/135=1;481/16=1;58500/1949=1")]
    [InlineData("The Elder Scrolls III - Morrowind (2003-9-10, PC - Final)", "Video", 7, 10_796, 4,
        "640x480=7", "30/1=2;3356/115=1;37800/1259=1;4051/135=1;481/16=1;58500/1949=1")]
    [InlineData("The Elder Scrolls III - Morrowind - Game of the Year Edition (2003-10-21, Xbox - Final)",
        "Data Files/Video", 18, 19_587, 14, "512x384=10;640x480=8",
        "1000000/33333=2;30/1=10;30000/1001=1;3356/115=1;37800/1259=1;4051/135=1;481/16=1;58500/1949=1")]
    [InlineData("The Elder Scrolls III - Morrowind (2004-8-11, PC - Final)", "Video", 7, 10_796, 4,
        "640x480=7", "30/1=2;3356/115=1;37800/1259=1;4051/135=1;481/16=1;58500/1949=1")]
    [InlineData("The Elder Scrolls III - Morrowind (2026-6-15, Steam - Final)", "Data Files/Video", 17, 18_255, 14,
        "640x480=17", "30/1=12;3356/115=1;37800/1259=1;4051/135=1;481/16=1;58500/1949=1")]
    [InlineData("The Elder Scrolls IV - Oblivion (2006-2-13, X360 - Final)", "data/Video|Data2/Video", 10, 11_668, 5,
        "1280x720=10", "2997/100=10")]
    [InlineData("The Elder Scrolls IV - Oblivion (2022-6-18, Steam - Final)", "Data/Video", 9, 8_981, 4,
        "1280x720=9", "2997/100=9")]
    [InlineData("The Elder Scrolls Travels - Oblivion (2007-4-27, PSP - Prototype)",
        "PSP_GAME/USRDIR/DATA/MOVIES", 4, 848, 3, "480x272=4", "10000000/333333=4")]
    [InlineData("The Elder Scrolls V - Skyrim (2011-9-27, X360 - Final)", "extracted/Data/Video", 1, 166, 1,
        "1280x720=1", "24000/1001=1")]
    [InlineData("The Elder Scrolls V - Skyrim (2011-10-6, Steam Disc - Final)", "Game/Data/Video", 1, 166, 1,
        "1280x720=1", "24000/1001=1")]
    [InlineData("The Elder Scrolls V - Skyrim (2026-6-16, Steam - Final)", "Data/Video", 1, 166, 1,
        "1280x720=1", "24000/1001=1")]
    [InlineData("The Elder Scrolls V - Skyrim Special Edition (2026-8-31, Steam - Final)", "Data/Video", 1, 166, 2,
        "1920x1080=1", "24000/1001=1")]
    public async Task EveryBinkMovieOfABuildOpensThroughTheSeamAndDecodes(string build, string folders, int movies,
        int frames, int audio, string sizes, string rates)
    {
        ArgumentNullException.ThrowIfNull(folders);
        BucketBTestGuard.SkipUnlessEnabled();
        var token = TestContext.Current.CancellationToken;
        var directories = folders.Split('|')
            .Select(folder => RealAssetPaths.SampleDirectory(Path.Combine("Builds", build, folder)))
            .ToList();
        Assert.SkipWhen(directories.Any(directory => directory is null),
            RealAssetPaths.SkipMessage($"the video folders of {build}"));

        var census = new MovieCensus();
        foreach (var directory in directories)
        {
            using var session = AssetBrowseSession.OpenFolder(directory!);
            foreach (var path in BikFilesUnder(directory!))
            {
                var name = Path.GetFileName(path);
                var node = FindLeaf(session, name);
                var bytes = Assert.IsType<byte[]>(session.FileSystem.TryReadAllBytes(node.VirtualPath));
                await CheckMovieAsync(build, name, bytes, census, token);
            }
        }

        Assert.Equal(movies, census.Movies);
        Assert.Equal(frames, census.Frames);
        Assert.Equal(audio, census.AudioTracks);
        Assert.Equal(sizes, Format(census.Sizes));
        Assert.Equal(rates, Format(census.Rates));
    }

    /// <summary>
    ///     Every Bink movie inside an InstallShield set is the Steam release's file of the same name, byte for byte,
    ///     and opens through the seam and decodes when read from the set. The census is ffprobe's on Steam's files.
    /// </summary>
    /// <param name="disc">The corpus build holding the set.</param>
    /// <param name="set">The set's folder in the build; empty for the build's root.</param>
    /// <param name="steam">The Steam build whose files they are.</param>
    /// <param name="steamFolder">The Steam build's video folder.</param>
    /// <param name="movies">The number of <c>.bik</c> files in the set.</param>
    /// <param name="frames">The sum of ffprobe's <c>duration_ts</c> over Steam's files of those names.</param>
    /// <param name="audio">ffprobe's count of their audio streams.</param>
    /// <returns>A task that completes when every movie of the set was checked.</returns>
    [Theory]
    [InlineData("The Elder Scrolls III - Bloodmoon (2003-5-1, PC - Final)", "",
        "The Elder Scrolls III - Morrowind (2026-6-15, Steam - Final)", "Data Files/Video", 10, 7_459, 10)]
    [InlineData("The Elder Scrolls IV - Oblivion (2006-5-4, PC - Final)", "",
        "The Elder Scrolls IV - Oblivion (2022-6-18, Steam - Final)", "Data/Video", 9, 8_981, 4)]
    [InlineData("The Elder Scrolls IV - Oblivion - Game of the Year Edition (2007-8-21, PC - Final)", "Disc 1",
        "The Elder Scrolls IV - Oblivion (2022-6-18, Steam - Final)", "Data/Video", 9, 8_981, 4)]
    public async Task EveryBinkMovieOfAnInstallerSetIsTheSteamFileAndOpensThroughTheSeam(string disc, string set,
        string steam, string steamFolder, int movies, int frames, int audio)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var token = TestContext.Current.CancellationToken;
        var header = RealAssetPaths.SampleFile(Path.Combine("Builds", disc, set, "data1.hdr"));
        var steamVideo = RealAssetPaths.SampleDirectory(Path.Combine("Builds", steam, steamFolder));
        Assert.SkipWhen(header is null || steamVideo is null, RealAssetPaths.SkipMessage($"{disc} and {steam}"));

        using var session = AssetBrowseSession.OpenArchive(header!, cancellationToken: token);
        var census = new MovieCensus();
        var leaves = Descend(session.Root)
            .Where(node => node.Kind == AssetNodeKind.Video
                && node.Name.EndsWith(".bik", StringComparison.OrdinalIgnoreCase))
            .OrderBy(node => node.Name, StringComparer.OrdinalIgnoreCase);
        foreach (var node in leaves)
        {
            var bytes = Assert.IsType<byte[]>(session.FileSystem.TryReadAllBytes(node.VirtualPath));
            var shipped = await File.ReadAllBytesAsync(Path.Combine(steamVideo!, node.Name), token);
            Assert.True(bytes.AsSpan().SequenceEqual(shipped), $"{disc}: {node.Name} is not Steam's file.");
            await CheckMovieAsync(disc, node.Name, bytes, census, token);
        }

        Assert.Equal(movies, census.Movies);
        Assert.Equal(frames, census.Frames);
        Assert.Equal(audio, census.AudioTracks);
    }

    /// <summary>Opens one movie through the seam, checks it as the class summary states and counts it.</summary>
    private static async Task CheckMovieAsync(string build, string name, byte[] bytes, MovieCensus census,
        CancellationToken token)
    {
        var file = BinkFile.Parse(bytes, name);
        Assert.Equal("BIKi", file.Magic);
        Assert.True(file.IsDecodableVideo, $"{build}: {name} is not a decodable BIKi stream.");

        await using var decoder = ClassicDecodedMediaDecoders.Open(bytes, name, "retail:" + name, null, token);
        Assert.IsType<BinkDecodedMediaDecoder>(decoder);
        var video = Assert.IsType<DecodedVideoFormat>(decoder.Description.Tracks[0].Video);
        var rate = Assert.NotNull(video.NominalFrameRate);
        var audio = decoder.Description.Tracks.Skip(1).ToList();
        Assert.All(audio, track =>
        {
            Assert.Equal(DecodedMediaKind.Audio, track.Kind);
            Assert.True(track.IsSupported, $"{build}: {name}: {track.UnsupportedReason}");
        });
        Assert.Equal(audio.FirstOrDefault()?.Id, decoder.Selection.AudioTrackId);
        census.Movies++;
        census.Frames += decoder.FrameCount;
        census.AudioTracks += audio.Count;
        Tally(census.Sizes, $"{video.StoredWidth}x{video.StoredHeight}");
        Tally(census.Rates, $"{rate.Numerator}/{rate.Denominator}");

        var shown = Assert.IsType<VideoFrame>(await decoder.ReadVideoAsync(token));
        var reference = new BinkVideoDecoder(file);
        for (var frame = 0; frame < Math.Min(CheckedFrames, file.FrameCount); frame++)
        {
            var rgba = reference.DecodeFrameRgba(frame);

            // The chroma planes carry no length prefix: where they stop is the check a mis-read bit fails.
            Assert.Equal((name, frame, reference.LastFrameEnd), (name, frame, reference.LastChromaEnd));
            if (frame == 0)
            {
                Assert.True(shown.Image.Pixels.Span.SequenceEqual(rgba),
                    $"{build}: {name}'s first frame differs from the decoder's.");
            }
        }
    }

    private static void Tally(SortedDictionary<string, int> census, string key) =>
        census[key] = census.GetValueOrDefault(key) + 1;

    private static string Format(SortedDictionary<string, int> census) =>
        string.Join(';', census.Select(pair => $"{pair.Key}={pair.Value}"));

    /// <summary>
    ///     Every <c>.bik</c> under a root, the extension re-checked because the Windows wildcard also matches longer
    ///     extensions.
    /// </summary>
    private static List<string> BikFilesUnder(string root) =>
        [.. Directory.GetFiles(root, "*.bik", SearchOption.AllDirectories)
            .Where(path => path.EndsWith(".bik", StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.OrdinalIgnoreCase)];

    private static AssetNode FindLeaf(AssetBrowseSession session, string name)
    {
        var found = Descend(session.Root)
            .FirstOrDefault(node => string.Equals(node.Name, name, StringComparison.OrdinalIgnoreCase));
        Assert.NotNull(found);
        Assert.Equal(AssetNodeKind.Video, found.Kind);
        return found;
    }

    private static IEnumerable<AssetNode> Descend(AssetNode node)
    {
        yield return node;
        foreach (var child in node.Children)
        {
            foreach (var descendant in Descend(child))
            {
                yield return descendant;
            }
        }
    }

    /// <summary>What the movies of one build or set add up to.</summary>
    private sealed class MovieCensus
    {
        public int Movies { get; set; }

        public int Frames { get; set; }

        public int AudioTracks { get; set; }

        public SortedDictionary<string, int> Sizes { get; } = new(StringComparer.Ordinal);

        public SortedDictionary<string, int> Rates { get; } = new(StringComparer.Ordinal);
    }
}
