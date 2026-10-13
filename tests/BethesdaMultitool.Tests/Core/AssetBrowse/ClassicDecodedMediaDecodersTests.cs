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

/// <summary>Pins the native route's content decision to the legacy clips': extension first, then the bytes.</summary>
public sealed class ClassicDecodedMediaDecodersTests
{
    private static readonly byte[] Lumas = [0x50];
    private static readonly byte[] Red = [63, 0, 0];

    /// <summary>Each name and content pair opens the adapter the legacy clip would open the same bytes with.</summary>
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
    public async Task NameAndContentChooseTheLegacyClipsFormat(string name, string content, Type expected)
    {
        await using var decoder = ClassicDecodedMediaDecoders.Open(Bytes(content), name, "synthetic:route", null,
            TestContext.Current.CancellationToken);

        Assert.IsType(expected, decoder);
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
