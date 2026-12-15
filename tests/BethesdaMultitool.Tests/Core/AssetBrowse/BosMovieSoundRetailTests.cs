using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Formats.Mpeg2;
using BethesdaMultitool.Core.Media.Video;
using BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the sounds of the PlayStation 2 disc's movies: MOVIES.CLP opened as
///     Explore opens it, with SFX.CLP beside it. The pairs are read from the disc's own program; the starts, lengths
///     and WAV hashes come from a Python reader and decoder written apart from the app (BOS-PS2-MOVIE-SOUND
///     oracle/moviepins.py, December 15, 2026).
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class BosMovieSoundRetailTests
{
    /// <summary>The program's movie table: its place in <c>SLUS_205.39</c>, its records and their four names.</summary>
    private const int TableOffset = 0xDED48;

    private const int TableRecords = 17;
    private const int NameLength = 64;

    /// <summary>
    ///     Each piece and movie with a sound: the sound, the sample of it that falls on the first picture, and the
    ///     samples a side that play before the sound or the picture ends.
    /// </summary>
    private static readonly (string Movie, string Sound, int Start, int Samples)[] Movies =
    [
        ("chap1_cain.m2v", "chapter1_intro.va1", 0, 97_698),
        ("chap1_cain.smg", "chapter1_intro.va1", 97_698, 2_785_658),
        ("chap1_cyrus.m2v", "chapter1_intro.va1", 0, 97_698),
        ("chap1_cyrus.smg", "chapter1_intro.va1", 97_698, 2_785_658),
        ("chap1_nadia.m2v", "chapter1_intro.va1", 0, 97_698),
        ("chap1_nadia.smg", "chapter1_intro.va1", 97_698, 2_785_658),
        ("chap2.m2v", "chapter2_intro.va1", 0, 97_698),
        ("chap2.smg", "chapter2_intro.va1", 97_698, 2_581_370),
        ("chap3.m2v", "chapter3_intro.va1", 0, 97_698),
        ("chap3.smg", "chapter3_intro.va1", 97_698, 2_722_938),
        ("characters.m2v", "characters_mov.va1", 0, 97_600),
        ("characters.smg", "characters_mov.va1", 97_600, 2_470_364),
        ("environment.m2v", "environment_mov.va1", 0, 97_600),
        ("environment.smg", "environment_mov.va1", 97_600, 1_680_092),
        ("fointro.m2v", "opening_movie_ch1.va1", 0, 96_096),
        ("fointro.smg", "opening_movie_ch1.va1", 96_096, 4_572_568),
        ("fotrailer.m2v", "fallout_trailer_final.va1", 0, 145_746),
        ("fotrailer.smg", "fallout_trailer_final.va1", 145_746, 2_940_134),
        ("ip.m2v", "iplogo.va1", 0, 96_096),
        ("ip.smg", "iplogo.va1", 96_096, 532_924),
        ("mutant.m2v", "mutant_transform_mix.va1", 0, 96_096),
        ("mutant.smg", "mutant_transform_mix.va1", 96_096, 1_966_692),
        ("nuke.m2v", "nuke_expl_movie_pl2.va1", 0, 96_096),
        ("nuke.smg", "nuke_expl_movie_pl2.va1", 96_096, 2_951_749),
        ("pinup.m2v", "pin_up_art_mov.va1", 0, 97_600),
        ("pinup.smg", "pin_up_art_mov.va1", 97_600, 3_199_708),
        ("postcredit.m2v", "end_credit_mov.va1", 0, 97_698),
        ("postcredit.smg", "end_credit_mov.va1", 97_698, 382_586),
        ("skin.m2v", "skinlabvideo.va1", 0, 96_096),
        ("skin.smg", "skinlabvideo.va1", 96_096, 8_955_324),
        ("weapons.m2v", "weapons_mov.va1", 0, 92_800),
        ("weapons.smg", "weapons_mov.va1", 92_800, 1_971_612)
    ];

    /// <summary>The SHA-256 of four of those parts as WAV files.</summary>
    private static readonly Dictionary<string, string> Hashes = new(StringComparer.Ordinal)
    {
        ["ip.m2v"] = "f1ef7b70201d10e7754e64287a90d4a1f6a1f79028bdaadeb1c68025b373b07f",
        ["ip.smg"] = "4d663fc30388a01a9cdc7367f2f95ef0ee0461f5fafd808e8ceaa861cb1631fb",
        ["mutant.smg"] = "904e52fb9f2d3d77e3b3cd0f06f1a04113ef75e24feb928fb59c1a47fc79ca43",
        ["nuke.smg"] = "aa3362ea0e8ff596d7bdd6ccedbdc208fa8cf1d2e0505e1daf5028f790aad5da"
    };

    /// <summary>
    ///     Every record of the program's table names the sound this build plays with its piece and its movie. One of
    ///     the 17 names none: the second of the opening movie's three.
    /// </summary>
    [Fact]
    public async Task ThePairsAreTheProgramsOwn()
    {
        var path = Path.Combine(Path.GetDirectoryName(BosMeshRetailCorpus.RequirePs2Data())!, "SLUS_205.39");
        Assert.SkipUnless(File.Exists(path), RealAssetPaths.SkipMessage("the PS2 disc's SLUS_205.39"));
        var program = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        var paired = new HashSet<string>(StringComparer.Ordinal) { "ip.m2v", "ip.smg" };
        var silent = new List<string>();

        for (var record = 0; record < TableRecords; record++)
        {
            var (piece, movie, sound) = (Name(record, 0), Name(record, 1), Name(record, 3));
            if (sound.Length == 0)
            {
                silent.Add(movie);
                continue;
            }

            Assert.Equal(sound, BosMovieSound.SoundOf(piece));
            Assert.Equal(sound, BosMovieSound.SoundOf(movie));
            paired.UnionWith([piece, movie]);
        }

        Assert.Equal(["fointro.smg"], silent);
        Assert.Equal(Movies.Select(static movie => movie.Movie), paired.Order(StringComparer.Ordinal));

        string Name(int record, int field)
        {
            var bytes = program.AsSpan(TableOffset + (record * 4 + field) * NameLength, NameLength);
            return Encoding.ASCII.GetString(bytes[..bytes.IndexOf((byte)0)]);
        }
    }

    /// <summary>
    ///     Of the disc's 59 movies, 32 play with a sound, from the counted sample for the counted length, and four of
    ///     them byte for byte as decoded outside the app; the other 27 have none and report no miss.
    /// </summary>
    [Fact]
    public void EveryMoviePlaysItsPartOfTheSound()
    {
        var token = TestContext.Current.CancellationToken;
        var path = Path.Combine(BosMeshRetailCorpus.RequirePs2Data(), "MOVIES.CLP");
        Assert.SkipUnless(File.Exists(path), RealAssetPaths.SkipMessage("the PS2 disc's MOVIES.CLP"));
        using var session = AssetBrowseSession.OpenArchive(path, sniffContent: true, cancellationToken: token);
        var limit = new ClassicVideoDecodeLimits().MaximumEncodedBytes;
        var measured = new List<(string Movie, string Sound, int Start, int Samples)>();
        var hashes = new Dictionary<string, string>(StringComparer.Ordinal);
        var silent = 0;

        foreach (var leaf in session.Root.Children.Where(static leaf => leaf.Kind == AssetNodeKind.Video)
                     .OrderBy(static leaf => leaf.Name, StringComparer.Ordinal))
        {
            if (BosMovieSoundSource.TryLoad(session.FileSystem, leaf.VirtualPath, token) is not { } sound)
            {
                silent++;
                continue;
            }

            Assert.Null(sound.UnavailableReason);
            Assert.Equal((leaf.Name, 48000, 2), (leaf.Name, sound.SampleRate, sound.Channels));
            var bytes = session.FileSystem.TryReadAllBytesBounded(leaf.VirtualPath, limit)?.Data;
            var movie = Mpeg2VideoFile.Parse(Assert.IsType<byte[]>(bytes), leaf.Name, token);
            measured.Add((leaf.Name, sound.Name, (int)Math.Round(sound.StartSeconds * sound.SampleRate),
                sound.PcmFor(movie).Length / 4));
            if (Hashes.ContainsKey(leaf.Name))
            {
                hashes[leaf.Name] = Convert.ToHexStringLower(SHA256.HashData(sound.ToWave(movie)));
            }
        }

        Assert.Equal(27, silent);
        Assert.Equal(Movies, measured);
        Assert.Equal(Hashes, hashes);
    }
}
