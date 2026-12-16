using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Audio;
using BethesdaMultitool.Core.Formats.Bink2;
using BethesdaMultitool.Core.Utils;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Media;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Bink2;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>) checks of the Bink 2 reader on all 78 movies of the four games that ship them:
///     every picture compared equals what the games' own library decodes, byte for byte, and the sound is within one
///     step of the library's (<see cref="Bink2RetailMovies" />).
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class Bink2MoviesRetailTests
{
    /// <summary>A movie up to this size is also opened as the player opens it, whole in memory.</summary>
    private const long PlayerLimit = 64 * 1024 * 1024;

    /// <summary>Every movie of a game parses as measured and decodes to the library's pictures.</summary>
    /// <param name="game">The group of movies.</param>
    /// <param name="movies">Movies in the game's folder.</param>
    [Theory]
    [InlineData("Fallout4", 14)]
    [InlineData("Fallout76", 4)]
    [InlineData("Starfield", 36)]
    [InlineData("Oblivion", 24)]
    public void EveryMovieDecodesToTheLibrarysPictures(string game, int movies)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var folder = MovieFolder(game);
        var expected = Bink2RetailMovies.Of(game);

        Assert.Equal(movies, expected.Count);
        Assert.Equal(expected.Select(movie => movie.Name + ".bk2").Order(StringComparer.OrdinalIgnoreCase),
            Directory.EnumerateFiles(folder, "*.bk2", SearchOption.AllDirectories)
                .Select(path => Path.GetRelativePath(folder, path).Replace('\\', '/'))
                .Order(StringComparer.OrdinalIgnoreCase));
        var failures = new List<string>();
        foreach (var movie in expected)
        {
            TestContext.Current.CancellationToken.ThrowIfCancellationRequested();
            using var stream = File.OpenRead(Path.Combine(folder, movie.Name + ".bk2"));
            var file = Bink2File.Parse(stream, movie.Name);
            var facts = new Bink2RetailMovies(game, movie.Name, file.Magic, file.Width, file.Height, file.FrameCount,
                string.Create(CultureInfo.InvariantCulture, $"{file.FrameRateDividend}/{file.FrameRateDivisor}"),
                Enumerable.Range(0, file.FrameCount).Count(file.IsKeyFrame),
                file.SoundTracks.Count == 0 ? "-" : string.Join(',', file.SoundTracks.Select(track => track.Id)),
                stream.Length, movie.First, movie.Count, Digest(file, movie.First, movie.Count));
            if (facts != movie)
            {
                failures.Add($"{movie}\n  read {facts}");
            }
        }

        Assert.Empty(failures);
    }

    /// <summary>
    ///     The player's adapter shows the picture a separately driven decoder gives, at the start and after a jump, and
    ///     plays the track with id 1, or the only one.
    /// </summary>
    /// <param name="game">The group of movies.</param>
    /// <param name="opened">Movies of at most 64 MiB, which this opens whole.</param>
    [Theory]
    [InlineData("Fallout4", 1)]
    [InlineData("Fallout76", 1)]
    [InlineData("Starfield", 34)]
    [InlineData("Oblivion", 22)]
    public async Task ThePlayersAdapterShowsTheSamePictures(string game, int opened)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var token = TestContext.Current.CancellationToken;
        var folder = MovieFolder(game);
        var movies = Bink2RetailMovies.Of(game).Where(movie => movie.Length <= PlayerLimit).ToList();
        Assert.Equal(opened, movies.Count);
        foreach (var movie in movies)
        {
            var bytes = await File.ReadAllBytesAsync(Path.Combine(folder, movie.Name + ".bk2"), token);
            await using var adapter = ClassicDecodedMediaDecoders.Open(bytes, movie.Name + ".bk2", "test", null, token);

            Assert.IsType<Bink2DecodedMediaDecoder>(adapter);
            Assert.Equal(movie.Frames, adapter.FrameCount);
            var audio = adapter.Description.Tracks.Where(track => track.Kind == DecodedMediaKind.Audio).ToList();
            Assert.Equal(movie.TrackIds,
                audio.Count == 0 ? "-" : string.Join(',', audio.Select(track => track.NativeId)));
            Assert.All(audio, track => Assert.True(track.IsSupported, track.UnsupportedReason));
            Assert.Equal(audio.Find(track => track.NativeId == "1")?.Id ?? audio.FirstOrDefault()?.Id,
                adapter.Selection.AudioTrackId);

            var file = Bink2File.Parse(bytes, movie.Name);
            foreach (var frame in new[] { 0, movie.First + 5 })
            {
                var start = TimeSpan.FromTicks(((frame * 2L) + 1) * TimeSpan.TicksPerSecond * file.FrameRateDivisor
                                               / (2 * file.FrameRateDividend));
                await adapter.SeekAsync(new DecodedMediaSeekRequest(start, adapter.Selection), token);
                var shown = Assert.IsType<VideoFrame>(await adapter.ReadVideoAsync(token));
                Assert.True(shown.Image.Pixels.Span.SequenceEqual(Pixels(file, frame)),
                    $"{movie.Name} picture {frame}");
            }
        }
    }

    /// <summary>
    ///     A track decodes to the size its packets declare and, at the loudest sample frame of each of 16 stretches of
    ///     its first part, to the library's values, at most one step away.
    /// </summary>
    /// <param name="game">The group the movie is in.</param>
    /// <param name="name">The movie.</param>
    /// <param name="id">The track's id.</param>
    /// <param name="bytes">The PCM the packets declare.</param>
    /// <param name="samples">The library's values: sample frame, left and right.</param>
    [Theory]
    [InlineData("Fallout4", "GameIntro_V3_B", 1, 2_098_096,
        "25742:-1236:-1246 54992:1557:1565 91381:1508:1488 110029:1712:1691 151369:-1541:-1546 177782:2732:2739 " +
        "199666:-2515:-2502 235402:-5336:-5284 262852:-894:-899 310820:-1120:-1119 341184:1439:1427 " +
        "373509:-1569:-1577 395951:-1538:-1549 450261:5857:5966 462450:-3177:-3877 492064:38:-29")]
    [InlineData("Fallout4", "LUCK", 1, 30_872_000,
        "43383:4949:4946 81616:-3978:-3919 201944:-2352:-2385 295937:-3335:-3304 385045:8300:8248 " +
        "400654:-7389:-7450 523243:6562:6650 589022:6256:6311 647838:6372:6330 718949:6815:6860 831941:6150:6317 " +
        "912022:5305:5282 992915:6923:6963 1015440:6507:6532 1099088:6753:6699 1208032:6764:6830")]
    [InlineData("Fallout76", "BGSLogo4k", 0, 2_016_000,
        "6358:-7256:-7320 41058:3482:3427 65334:-5489:-5458 98720:4331:4213 129814:3877:3988 181763:-6295:-6193 " +
        "211503:-4900:-4909 235404:-18461:-18239 256477:-3914:-3886 305673:-3081:-3126 341164:-6302:-6341 " +
        "373509:-6363:-6275 395952:-4756:-4674 439396:-13964:-14018 450264:20472:18927 477432:-2788:-3923")]
    [InlineData("Fallout76", "Intro", 1, 30_026_796,
        "61720:21:39 100730:-7284:-10392 130918:5516:7485 203816:8131:9146 264251:-7656:-5966 321336:4140:3515 " +
        "433108:2409:6817 469515:10283:10106 539622:-8929:-8249 565463:10286:9164 656399:9106:8924 " +
        "730420:-5199:-9513 751252:-7117:-9673 853506:6166:7507 917597:6501:5027 973405:3014:10500")]
    [InlineData("Starfield", "EndingVision", 2, 20_538_920,
        "20228:28012:26519 117982:20488:23707 268772:-20183:-19487 318190:19654:25648 377900:-18246:23469 " +
        "530138:-25510:-20732 563594:-25458:-18971 661986:-22672:-22396 747004:17512:18376 856583:12918:12101 " +
        "977143:21942:28182 1029797:-23436:-24767 1126467:21806:20340 1201557:22118:16291 1367095:23825:21674 " +
        "1387730:27024:13626")]
    public async Task ATrackDecodesToTheLibrarysSound(string game, string name, uint id, int bytes, string samples)
    {
        ArgumentNullException.ThrowIfNull(samples);
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipWhen(FfmpegLocator.FfmpegPath is null, "FFmpeg is not installed.");
        var token = TestContext.Current.CancellationToken;
        await using var stream = File.OpenRead(Path.Combine(MovieFolder(game), name + ".bk2"));
        var movie = Bink2File.Parse(stream, name);
        var track = movie.SoundTracks.Single(candidate => candidate.Id == id).Index;

        var sound = Bink2AudioDecoder.Inspect(movie, track, token);
        var pcm = await Bink2AudioDecoder.DecodePcmAsync(movie, sound, token);

        Assert.Equal(new Bink2Sound(track, bytes, false), sound);
        Assert.Equal(bytes, pcm.Length);
        foreach (var sample in samples.Split(' '))
        {
            var values = sample.Split(':').Select(text => int.Parse(text, CultureInfo.InvariantCulture)).ToArray();
            var offset = values[0] * 4;
            Assert.InRange(BitConverter.ToInt16(pcm, offset), values[1] - 1, values[1] + 1);
            Assert.InRange(BitConverter.ToInt16(pcm, offset + 2), values[2] - 1, values[2] + 1);
        }
    }

    /// <summary>
    ///     The four sound tracks of Oblivion Remastered are silent, as the library decodes them; FFmpeg, which does not
    ///     know their coding, is not asked.
    /// </summary>
    /// <param name="name">The movie.</param>
    /// <param name="bytes">The PCM the packets declare.</param>
    [Theory]
    [InlineData("Altar_Menu_BGS_Logo_16x9", 1_152_000)]
    [InlineData("Altar_Menu_Virtuos_Logo_16x9", 1_152_000)]
    [InlineData("Ignite_21_9_H264", 1_939_200)]
    [InlineData("Loop_21_9_H264", 1_920_000)]
    public void OblivionRemasteredsTracksAreSilent(string name, int bytes)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        using var stream = File.OpenRead(Path.Combine(MovieFolder("Oblivion"), name + ".bk2"));

        var sound = Bink2AudioDecoder.Inspect(Bink2File.Parse(stream, name), 0, TestContext.Current.CancellationToken);

        Assert.Equal(new Bink2Sound(0, bytes, true), sound);
    }

    /// <summary>
    ///     A picture with one byte changed, or cut short, decodes to something or fails as a damaged file does, and the
    ///     next whole key picture decodes as if nothing had happened.
    /// </summary>
    /// <param name="game">The group the movie is in.</param>
    /// <param name="name">A movie of the version letter.</param>
    /// <param name="version">The version letter.</param>
    [Theory]
    [InlineData("Fallout4", "GameIntro_V3_B", 'g')]
    [InlineData("Starfield", "ArtifactVision01", 'j')]
    [InlineData("Oblivion", "Altar_Menu_BGS_Logo_16x9", 'n')]
    public void ADamagedPictureFailsAsADamagedFile(string game, string name, char version)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        using var stream = File.OpenRead(Path.Combine(MovieFolder(game), name + ".bk2"));
        var movie = Bink2File.Parse(stream, name);
        Assert.Equal(version, movie.Version);
        var whole = Enumerable.Range(0, 4).Select(movie.ReadPicture).ToArray();
        var decoder = new Bink2PictureDecoder(movie.Format);
        Decode(whole[0], true);
        var expected = SHA256.HashData(decoder.Luma);
        var random = new Random(20261216);
        var failed = 0;
        for (var trial = 0; trial < 200; trial++)
        {
            var frame = trial % whole.Length;
            for (var before = 0; before < frame; before++)
            {
                Decode(whole[before], before == 0);
            }

            var damaged = (byte[])whole[frame].Clone();
            damaged[random.Next(damaged.Length)] ^= (byte)random.Next(1, 256);
            if (trial % 10 == 9)
            {
                damaged = damaged[..random.Next(damaged.Length)];
            }

            try
            {
                Decode(damaged, frame == 0);
            }
            catch (Exception failure) when (failure is InvalidDataException or NotSupportedException)
            {
                failed++;
            }

            Decode(whole[0], true);
            Assert.Equal(expected, SHA256.HashData(decoder.Luma));
        }

        Assert.InRange(failed, 1, 200);

        void Decode(byte[] picture, bool key) => decoder.Decode(picture, key, CancellationToken.None);
    }

    /// <summary>
    ///     The MP4 of a part, from 2 to 4 seconds, holds the pictures of that time, close to the movie's own, and the
    ///     sound of that time: it follows the movie's samples, and does not when compared 100 ms away.
    /// </summary>
    [Fact]
    public async Task AnExportedPartHoldsThePicturesAndSoundOfItsTime()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipWhen(FfmpegLocator.FfmpegPath is null, "FFmpeg is not installed.");
        var token = TestContext.Current.CancellationToken;
        await using var stream = File.OpenRead(Path.Combine(MovieFolder("Fallout76"), "BGSLogo4k.bk2"));
        var movie = Bink2File.Parse(stream, "BGSLogo4k");
        var folder = Directory.CreateTempSubdirectory("bmt-bink2-mp4-").FullName;
        try
        {
            var mp4 = Path.Combine(folder, "part.mp4");
            await Bink2MovieExport.WriteMp4Async(movie, 2, 4, folder, mp4, token);

            var pixels = await DecodeMp4Async(mp4, folder, "-map 0:v -fps_mode passthrough -f rawvideo -pix_fmt rgba",
                token);
            var size = movie.Width * movie.Height * 4;

            // The picture shown at 2 seconds is the first; the last is the one shown just before 4.
            var first = (int)(2 * movie.FramesPerSecond);
            var count = (int)Math.Ceiling(4 * movie.FramesPerSecond) - first;
            Assert.Equal(count * size, pixels.Length);
            foreach (var picture in new[] { 0, count - 1 })
            {
                var expected = Pixels(movie, first + picture);
                var difference = 0L;
                for (var i = 0; i < size; i++)
                {
                    difference += Math.Abs(expected[i] - pixels[(picture * size) + i]);
                }

                Assert.InRange(difference / (double)size, 0, 2);
            }

            var sound = await DecodeMp4Async(mp4, folder, "-map 0:a -c:a pcm_s16le -f s16le", token);
            var track = Bink2AudioDecoder.Inspect(movie, 0, token);
            var whole = await Bink2AudioDecoder.DecodePcmAsync(movie, track, token);
            var start = (int)Math.Round(first / movie.FramesPerSecond * 48000);
            Assert.InRange(Likeness(sound, whole, start), 0.98, 1);
            Assert.InRange(Likeness(sound, whole, start + 4800), -0.5, 0.5);
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    /// <summary>The digest of a run of pictures, decoded from the key frame at its start.</summary>
    private static string Digest(Bink2File file, int first, int count)
    {
        Assert.True(file.IsKeyFrame(first));
        var decoder = new Bink2PictureDecoder(file.Format);
        var digests = new StringBuilder();
        for (var frame = first; frame < first + count; frame++)
        {
            decoder.Decode(file.ReadPicture(frame), file.IsKeyFrame(frame), CancellationToken.None);
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            Append(hash, decoder.Luma, decoder.LumaStride, decoder.Width, decoder.Height);
            Append(hash, decoder.Cr, decoder.ChromaStride, decoder.ChromaWidth, decoder.ChromaHeight);
            Append(hash, decoder.Cb, decoder.ChromaStride, decoder.ChromaWidth, decoder.ChromaHeight);
            digests.Append(Short(hash.GetHashAndReset()));
        }

        return Short(SHA256.HashData(Encoding.ASCII.GetBytes(digests.ToString())));
    }

    private static void Append(IncrementalHash hash, ReadOnlySpan<byte> plane, int stride, int width, int height)
    {
        for (var row = 0; row < height; row++)
        {
            hash.AppendData(plane.Slice(row * stride, width));
        }
    }

    private static string Short(byte[] hash) => Convert.ToHexStringLower(hash.AsSpan(0, 8));

    private static async Task<byte[]> DecodeMp4Async(string mp4, string folder, string output,
        CancellationToken token)
    {
        var raw = Path.Combine(folder, "decoded.raw");
        using var process = Process.Start(new ProcessStartInfo(FfmpegLocator.FfmpegPath!,
            $"-nostdin -loglevel error -y -i \"{mp4}\" {output} \"{raw}\"")
        {
            UseShellExecute = false,
            CreateNoWindow = true
        })!;
        await process.WaitForExitAsync(token);
        Assert.Equal(0, process.ExitCode);
        return await File.ReadAllBytesAsync(raw, token);
    }

    /// <summary>The correlation of the left channel over 1.5 seconds: 1 for the same sound, 0 for unrelated.</summary>
    private static double Likeness(byte[] part, byte[] whole, int start)
    {
        double products = 0, ownSquares = 0, otherSquares = 0;
        for (var frame = 0; frame < 72000; frame++)
        {
            double own = BitConverter.ToInt16(part, frame * 4);
            double other = BitConverter.ToInt16(whole, (start + frame) * 4);
            products += own * other;
            ownSquares += own * own;
            otherSquares += other * other;
        }

        return products / Math.Sqrt(ownSquares * otherSquares);
    }

    /// <summary>One picture as pixels, from a decoder of its own.</summary>
    private static byte[] Pixels(Bink2File file, int target)
    {
        var decoder = new Bink2PictureDecoder(file.Format);
        for (var frame = file.FindKeyFrame(target); frame <= target; frame++)
        {
            decoder.Decode(file.ReadPicture(frame), file.IsKeyFrame(frame), CancellationToken.None);
        }

        var pixels = new byte[file.Width * file.Height * 4];
        Bink2ColorConverter.ToRgba(decoder, pixels);
        return pixels;
    }

    /// <summary>The folder a game keeps its movies in; the test skips where the game is not installed.</summary>
    private static string MovieFolder(string game)
    {
        var anchor = game switch
        {
            "Fallout4" => RealAssetPaths.Masters.Fallout4(),
            "Fallout76" => RealAssetPaths.Masters.SeventySix(),
            "Starfield" => RealAssetPaths.Masters.Starfield(),
            _ => RealAssetPaths.SteamGameFile("Oblivion Remastered",
                @"OblivionRemastered\Content\Movies\Modern\Intro_21_9.bk2")
        };
        Assert.SkipWhen(anchor is null, RealAssetPaths.SkipMessage($"the Bink 2 movies of {game}"));
        var folder = Path.GetDirectoryName(anchor)!;
        return game == "Oblivion" ? folder : Path.Combine(folder, "Video");
    }
}
