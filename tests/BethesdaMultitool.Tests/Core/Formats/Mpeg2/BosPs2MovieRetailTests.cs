using System.Security.Cryptography;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Mpeg2;
using BethesdaMultitool.Core.Media.Video;
using BethesdaMultitool.Core.Utils;
using BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Mpeg2;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the PlayStation 2 disc's movies: MOVIES.CLP opened as Explore opens it.
///     The expected frames, sequences and rates were counted outside the app from the streams' start codes
///     (BOS-PS2-MOVIES oracle/expected_table.py: picture codes, end codes and the first header's rate code).
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class BosPs2MovieRetailTests
{
    /// <summary>
    ///     Each movie: its listed name, its pictures, its sequences, and whether it runs at 30000/1001 rather than 30.
    /// </summary>
    private static readonly (string Name, int Frames, int Sequences, bool Ntsc)[] Movies =
    [
        ("#4A0E867B", 61, 1, false),
        ("bostrailer.m2v", 61, 1, true),
        ("bostrailer.smg", 3005, 50, true),
        ("chap1_cain.m2v", 61, 1, true),
        ("chap1_cain.smg", 1769, 29, true),
        ("chap1_cyrus.m2v", 61, 1, true),
        ("chap1_cyrus.smg", 1769, 29, true),
        ("chap1_nadia.m2v", 61, 1, true),
        ("chap1_nadia.smg", 1769, 29, true),
        ("chap2.m2v", 61, 1, true),
        ("chap2.smg", 1638, 27, true),
        ("chap3.m2v", 61, 1, true),
        ("chap3.smg", 1730, 29, true),
        ("character_3.m2v", 61, 1, true),
        ("character_4.m2v", 61, 1, true),
        ("character_5.m2v", 61, 1, true),
        ("character_6.m2v", 61, 1, true),
        ("characters.m2v", 61, 1, false),
        ("characters.smg", 1568, 26, false),
        ("charsel.m2v", 60, 1, true),
        ("charselnew.m2v", 61, 1, true),
        ("empty.m2v", 10, 1, true),
        ("environment.m2v", 61, 1, false),
        ("environment.smg", 1068, 18, false),
        ("fointro.m2v", 60, 1, true),
        ("fointro.smg", 2855, 48, true),
        ("fotrailer.m2v", 91, 1, true),
        ("fotrailer.smg", 1842, 21, true),
        ("interplay.m2v", 460, 1, true),
        ("intro.m2v", 61, 1, true),
        ("intro.smg", 3005, 50, true),
        ("ip.m2v", 60, 1, true),
        ("ip.smg", 401, 7, true),
        ("main_menu.m2v", 61, 1, true),
        ("mainmenu.m2v", 91, 1, true),
        ("mainmenu.smg", 1729, 19, true),
        ("mutant.m2v", 60, 1, true),
        ("mutant.smg", 1294, 22, true),
        ("nuke.m2v", 60, 1, true),
        ("nuke.smg", 1843, 31, true),
        ("option.m2v", 61, 1, true),
        ("pinup.m2v", 61, 1, false),
        ("pinup.smg", 2029, 34, false),
        ("postcredit.m2v", 61, 1, true),
        ("postcredit.smg", 244, 4, true),
        ("skin.m2v", 60, 1, true),
        ("skin.smg", 5592, 94, true),
        ("transition_from_character_3.m2v", 55, 1, true),
        ("transition_from_character_4.m2v", 55, 1, true),
        ("transition_from_character_5.m2v", 55, 1, true),
        ("transition_from_character_6.m2v", 55, 1, true),
        ("transition_from_option.m2v", 49, 1, true),
        ("transition_to_character_3.m2v", 73, 1, true),
        ("transition_to_character_4.m2v", 73, 1, true),
        ("transition_to_character_5.m2v", 73, 1, true),
        ("transition_to_character_6.m2v", 73, 1, true),
        ("transition_to_option.m2v", 49, 1, true),
        ("weapons.m2v", 58, 1, false),
        ("weapons.smg", 1251, 21, false)
    ];

    /// <summary>
    ///     The tree lists exactly the 59 movies, the one no name is known for included, and each is the 4:3 picture,
    ///     the rate and the frames and sequences counted by hand: 39,240 frames in 628 sequences.
    /// </summary>
    [Fact]
    public void EveryMovieIsListedWithItsCountedFrames()
    {
        var token = TestContext.Current.CancellationToken;
        using var session = OpenMovies(token);

        var listed = session.Root.Children.Where(static leaf => leaf.Kind == AssetNodeKind.Video)
            .OrderBy(static leaf => leaf.Name, StringComparer.Ordinal).ToList();

        Assert.Equal(104, session.Root.Children.Count);
        Assert.Equal(Movies.Select(static movie => movie.Name), listed.Select(static leaf => leaf.Name));
        Assert.All(listed, static leaf => Assert.True(AssetVideoPosterSource.CanRender(leaf), leaf.Name));
        foreach (var (leaf, expected) in listed.Zip(Movies))
        {
            var movie = Mpeg2VideoFile.Parse(Read(session, leaf), leaf.Name, token);

            Assert.Equal((leaf.Name, 640, 448, 2), (movie.Name, movie.Width, movie.Height, movie.AspectCode));
            Assert.Equal((expected.Frames, expected.Sequences), (movie.FrameCount, movie.Segments.Count));
            Assert.Equal(expected.Ntsc ? (30000, 1001) : (30, 1),
                (movie.FrameRateNumerator, movie.FrameRateDenominator));
            Assert.Equal((640, 480), Mpeg2DecodedMediaDecoder.DisplaySize(movie));
        }

        Assert.Equal(39240, Movies.Sum(static movie => movie.Frames));
        Assert.Equal(628, Movies.Sum(static movie => movie.Sequences));
    }

    /// <summary>
    ///     Every movie plays to its last counted frame, and a decoder started at a later sequence draws the same
    ///     picture the decoder that came from the start drew: the second sequence, the last one, and a frame inside it.
    /// </summary>
    [Fact]
    public async Task EveryFrameDecodesAndASeekDrawsTheSamePicture()
    {
        var token = TestContext.Current.CancellationToken;
        using var session = OpenMovies(token);
        Assert.SkipUnless(FfmpegLocator.IsAvailable, "FFmpeg is required to decode MPEG-2 video.");
        var leaves = session.Root.Children.ToDictionary(static leaf => leaf.Name, StringComparer.Ordinal);
        var distinct = 0;
        foreach (var expected in Movies)
        {
            var bytes = Read(session, leaves[expected.Name]);
            var movie = Mpeg2VideoFile.Parse(bytes, expected.Name, token);
            var second = movie.Segments[movie.Segments.Count > 1 ? 1 : 0];
            int[] probes = [second.FirstFrame, movie.Segments[^1].FirstFrame, movie.FrameCount - 1];
            var pictures = new Dictionary<int, string>();
            await using (var decoder = ClassicDecodedMediaDecoders.Open(bytes, expected.Name,
                             "retail:" + expected.Name, null, token))
            {
                var frames = 0;
                while (await decoder.ReadVideoAsync(token) is { } frame)
                {
                    if (probes.Contains(frames))
                    {
                        pictures[frames] = Digest(frame.Image.Pixels);
                    }

                    frames++;
                }

                Assert.Equal((expected.Name, expected.Frames), (expected.Name, frames));
            }

            using var sought = new Mpeg2VideoDecoder(movie);
            foreach (var probe in probes.Reverse())
            {
                Assert.Equal((expected.Name, probe, pictures[probe]),
                    (expected.Name, probe, Digest(sought.DecodeFrameRgba(probe, token))));
            }

            distinct += pictures.Values.Distinct().Count();
        }

        // Guards the comparison above: equal pictures everywhere would also pass it.
        Assert.True(distinct > Movies.Length * 3 / 2, $"Only {distinct} distinct probe pictures.");
    }

    /// <summary>Opens MOVIES.CLP as Explore opens an archive, or skips.</summary>
    private static AssetBrowseSession OpenMovies(CancellationToken token)
    {
        var path = Path.Combine(BosMeshRetailCorpus.RequirePs2Data(), "MOVIES.CLP");
        Assert.SkipUnless(File.Exists(path), RealAssetPaths.SkipMessage("the PS2 disc's MOVIES.CLP"));
        return AssetBrowseSession.OpenArchive(path, sniffContent: true, cancellationToken: token);
    }

    private static byte[] Read(AssetBrowseSession session, AssetNode leaf)
    {
        var limit = new ClassicVideoDecodeLimits().MaximumEncodedBytes;
        return session.FileSystem.TryReadAllBytesBounded(leaf.VirtualPath, limit)?.Data ??
               throw new InvalidDataException(leaf.VirtualPath);
    }

    private static string Digest(ReadOnlyMemory<byte> picture) => Convert.ToHexString(SHA256.HashData(picture.Span));
}
