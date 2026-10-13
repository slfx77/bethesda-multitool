using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Bink;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Formats.Interplay;
using BethesdaMultitool.Core.Formats.Smacker;
using BethesdaMultitool.Core.Formats.Xngine.Flic;
using BethesdaMultitool.Tests.Core.Formats.Bink;
using BethesdaMultitool.Tests.Core.Formats.Daggerfall;
using BethesdaMultitool.Tests.Core.Formats.Interplay;
using BethesdaMultitool.Tests.Core.Formats.Smacker;
using BethesdaMultitool.Tests.Core.Formats.Xngine.Flic;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Pins the native route's content decision, extension first and then the bytes, and the name test the browser and
///     the gallery admit movies by.
/// </summary>
public sealed class ClassicDecodedMediaDecodersTests
{
    private static readonly byte[] Lumas = [0x50];
    private static readonly byte[] Red = [63, 0, 0];

    /// <summary>Each name and content pair opens the one adapter that format plays through, with its display frames.</summary>
    /// <param name="name">The leaf name.</param>
    /// <param name="content">Which synthetic movie the bytes are.</param>
    /// <param name="expected">The adapter type the route must choose.</param>
    [Theory]
    [InlineData("KING.FLC", "flic", typeof(FlicDecodedMediaDecoder))]
    [InlineData("MAGE.CEL", "flic", typeof(FlicDecodedMediaDecoder))]
    [InlineData("ODD.VID", "flic", typeof(FlicDecodedMediaDecoder))]
    [InlineData("ANIM0000.VID", "vid", typeof(DaggerfallVidDecodedMediaDecoder))]
    [InlineData("ODD.FLC", "vid", typeof(DaggerfallVidDecodedMediaDecoder))]
    [InlineData("Intro.smk", "smacker", typeof(SmackerDecodedMediaDecoder))]
    [InlineData("death.bik", "bink", typeof(BinkDecodedMediaDecoder))]
    [InlineData("BISlogo.mve", "bink", typeof(BinkDecodedMediaDecoder))]
    [InlineData("INTRO.MVE", "mve", typeof(InterplayMveDecodedMediaDecoder))]
    public async Task NameAndContentChooseTheFormatsAdapter(string name, string content, Type expected)
    {
        await using var decoder = ClassicDecodedMediaDecoders.Open(Bytes(content), name, "synthetic:route", null,
            TestContext.Current.CancellationToken);

        Assert.IsType(expected, decoder);
        Assert.True(ClassicDecodedMediaDecoders.IsMovieName(name));
        var frames = 0;
        while (await decoder.ReadVideoAsync(TestContext.Current.CancellationToken) is not null)
        {
            frames++;
        }

        Assert.Equal(frames, decoder.FrameCount);
        Assert.True(frames > 0);
    }

    /// <summary>The six movie extensions, in any case, are the names the browser routes; nothing else is.</summary>
    /// <param name="name">A leaf name.</param>
    /// <param name="expected">Whether an adapter claims it.</param>
    [Theory]
    [InlineData("KING.FLC", true)]
    [InlineData("mage.cel", true)]
    [InlineData("Anim0000.Vid", true)]
    [InlineData("Intro.SMK", true)]
    [InlineData("death.bik", true)]
    [InlineData("IPLOGO.mve", true)]
    [InlineData("intro.bk2", false)]
    [InlineData("song.wav", false)]
    [InlineData("movie.flc.txt", false)]
    [InlineData("FLC", false)]
    public void MovieNamesAreTheSixExtensions(string name, bool expected)
    {
        Assert.Equal(expected, ClassicDecodedMediaDecoders.IsMovieName(name));
    }

    /// <summary>A name the movie formats do not claim declines, and content another format owns declines as invalid.</summary>
    [Fact]
    public void OtherNamesAndMismatchedContentDecline()
    {
        Assert.Throws<NotSupportedException>(() => ClassicDecodedMediaDecoders.Open(Bytes("bink"), "song.wav", "a", null,
            TestContext.Current.CancellationToken));
        Assert.Throws<InvalidDataException>(() => ClassicDecodedMediaDecoders.Open(Bytes("mve"), "movie.bik", "a", null,
            TestContext.Current.CancellationToken));
        Assert.Throws<InvalidDataException>(() => ClassicDecodedMediaDecoders.Open(Bytes("bink"), "movie.smk", "a", null,
            TestContext.Current.CancellationToken));
    }

    /// <summary>One synthetic movie of each kind.</summary>
    private static byte[] Bytes(string content) => content switch
    {
        "flic" => FlicMediaFixture.Create(),
        "vid" => DaggerfallVidFileTests.Movie(1, 2, 1, DaggerfallVidFileTests.FullFrame(0, 0x82, 200),
            DaggerfallVidFileTests.EndOfFile),
        "smacker" => SmackerMediaFixture.Create([new SmackerFixtureFrame(Red, null)], 0),
        "bink" => BinkMediaFixture.Create(Lumas),
        _ => InterplayMveMediaFixture.Standard()
    };
}
