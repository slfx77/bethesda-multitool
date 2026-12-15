using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Formats.Mpeg2;
using BethesdaMultitool.Tests.Core.Formats.Mpeg2;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     Which sound plays with a PS2 Brotherhood of Steel movie and from where. The opening piece is the hand-built
///     stream of 5 pictures at 30000/1001 a second, so it lasts 5 x 1,001 x 48,000 / 30,000 = 8,008 samples; the sound
///     is a zero block and 400 blocks of one value a side, 11,228 samples.
/// </summary>
public sealed class BosMovieSoundTests
{
    private const int PieceSamples = 8008;
    private const int SoundSamples = 11228;
    private const string Sound = "opening_movie_ch1.va1";

    /// <summary>
    ///     A movie and its piece share the program's sound; a name the program gives none, another extension and a
    ///     nameless section have none.
    /// </summary>
    [Fact]
    public void SoundOf_FollowsTheProgramsPairs()
    {
        Assert.Equal(Sound, BosMovieSound.SoundOf("fointro.smg"));
        Assert.Equal(Sound, BosMovieSound.SoundOf("FOINTRO.M2V"));
        Assert.Equal("iplogo.va1", BosMovieSound.SoundOf("ip.smg"));
        Assert.Equal("chapter1_intro.va1", BosMovieSound.SoundOf("chap1_nadia.smg"));
        Assert.All(["bostrailer.smg", "mainmenu.smg", "empty.m2v", "fointro.bin", "fointro", "#4A0E867B"],
            static name => Assert.Null(BosMovieSound.SoundOf(name)));
    }

    /// <summary>
    ///     The piece opens the sound, zero block included; the movie starts where the piece ends, to the sample.
    /// </summary>
    [Fact]
    public void TryLoad_StartsAMovieWhereItsPieceEnds()
    {
        var token = TestContext.Current.CancellationToken;

        var piece = Assert.IsType<Mpeg2MovieSound>(BosMovieSound.TryLoad("fointro.m2v", Disc, token));
        var movie = Assert.IsType<Mpeg2MovieSound>(BosMovieSound.TryLoad("fointro.smg", Disc, token));

        Assert.Equal((Sound, 48000, 2, 0.0, null),
            (piece.Name, piece.SampleRate, piece.Channels, piece.StartSeconds, piece.UnavailableReason));
        Assert.Equal((Sound, 48000, 2, null),
            (movie.Name, movie.SampleRate, movie.Channels, movie.UnavailableReason));
        Assert.Equal(PieceSamples / 48000.0, movie.StartSeconds);
        Assert.Equal((SoundSamples * 4, (SoundSamples - PieceSamples) * 4), (piece.Pcm.Length, movie.Pcm.Length));
        Assert.Equal((0, 0), Sample(piece.Pcm, 27));
        Assert.Equal((8192, -4096), Sample(piece.Pcm, 28));
        Assert.Equal((8192, -4096), Sample(movie.Pcm, 0));
    }

    /// <summary>
    ///     What is missing is said: the piece a movie's start depends on, the sound itself, or a file that is neither.
    ///     A movie the program gives no sound is not a miss.
    /// </summary>
    [Fact]
    public void TryLoad_SaysWhyASoundCannotPlay()
    {
        var token = TestContext.Current.CancellationToken;

        Assert.Contains("fointro.m2v", Reason("fointro.smg", static name => name == Sound ? Disc(name) : null),
            StringComparison.Ordinal);
        Assert.Contains("fointro.m2v",
            Reason("fointro.smg", static name => name == Sound ? Disc(name) : new byte[64]), StringComparison.Ordinal);
        Assert.Contains("not with it", Reason("fointro.m2v", static _ => null), StringComparison.Ordinal);
        Assert.Contains("no sound stream", Reason("fointro.m2v", static _ => new byte[4096]),
            StringComparison.Ordinal);
        Assert.Null(BosMovieSound.TryLoad("mainmenu.smg", Disc, token));

        string Reason(string movie, Func<string, byte[]?> disc)
        {
            var sound = Assert.IsType<Mpeg2MovieSound>(BosMovieSound.TryLoad(movie, disc, token));
            Assert.Empty(sound.Pcm);
            return Assert.IsType<string>(sound.UnavailableReason);
        }
    }

    /// <summary>
    ///     A movie shorter than its sound takes the sound up to its last picture; a longer one takes it all.
    /// </summary>
    [Fact]
    public void PcmFor_StopsWithThePicture()
    {
        var movie = Mpeg2VideoFile.Parse(Mpeg2MediaFixture.Standard(), "two.smg",
            TestContext.Current.CancellationToken);
        var pcm = new byte[(PieceSamples + 1) * 4];
        pcm[PieceSamples * 4 - 1] = 1;
        pcm[^1] = 2;

        var longer = new Mpeg2MovieSound(Sound, pcm, 48000, 2, 0).PcmFor(movie);
        var shorter = new Mpeg2MovieSound(Sound, pcm[..40], 48000, 2, 0).PcmFor(movie);

        Assert.Equal((PieceSamples * 4, (byte)1), (longer.Length, longer[^1]));
        Assert.Equal(40, shorter.Length);
    }

    /// <summary>The disc's two files: the piece, and a stereo sound of 2 x 4,096 left and -4,096 right.</summary>
    private static byte[]? Disc(string name)
    {
        return name switch
        {
            "fointro.m2v" => Mpeg2MediaFixture.Standard(),
            Sound => BosPs2SoundFixture.Stereo(400, 2, 15),
            _ => null
        };
    }

    private static (short Left, short Right) Sample(byte[] pcm, int frame) =>
        (BinaryPrimitives.ReadInt16LittleEndian(pcm.AsSpan(frame * 4)),
            BinaryPrimitives.ReadInt16LittleEndian(pcm.AsSpan(frame * 4 + 2)));
}
