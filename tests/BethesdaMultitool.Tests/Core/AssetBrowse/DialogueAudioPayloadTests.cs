using System.Security.Cryptography;
using BethesdaMultitool.Core.Media.Audio.Dialogue;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Core.Media.Audio.Fuz;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>Exercises the actual voice preparation adapter with literal container boundaries and source identities.</summary>
public sealed class DialogueAudioPayloadTests
{
    /// <summary>A RIFF decoy in the LIP cannot become audio, and preparation cannot rewrite the exportable source.</summary>
    [Fact]
    public void FuzUsesDeclaredAudioAndRetainsOriginalContainerAndOpaqueLip()
    {
        var bytes = FuzFixture.Compose(1, 16, FuzFixture.DecoyLip(), FuzFixture.MinimalAudio());
        var original = (byte[])bytes.Clone();
        // A compressed BSA entry's stored size need not equal the expanded container size.
        var selected = Entry("topic_00001234_1.FUZ", "voices.bsa", 19);
        var payload = DialogueAudioPayload.Create(selected, new GameFileReadResult(selected, bytes),
            TestContext.Current.CancellationToken);

        Assert.Equal(FuzFixture.MinimalAudio(), payload.Audio.ToArray());
        var container = Assert.IsType<BethesdaMultitool.Core.Media.Audio.Fuz.FuzDocument>(payload.Container);
        Assert.Equal(FuzFixture.DecoyLip(), container.Lip.ToArray());
        Assert.Equal(28, container.AudioOffset);
        Assert.Equal("XWMA", container.AudioFormType);
        Assert.Equal(Convert.ToHexString(SHA256.HashData(original)), container.SourceHash);
        Assert.Equal(original, bytes);
    }

    /// <summary>An empty embedded LIP still carries audio; it does not acquire a fabricated companion or timeline.</summary>
    [Fact]
    public void EmptyEmbeddedLipStillPreparesTheOriginalRiff()
    {
        var bytes = FuzFixture.Compose(1, 0, [], FuzFixture.MinimalAudio());
        var selected = Entry("topic_00001234_1.fuz", "voices.bsa", bytes.Length);
        var payload = DialogueAudioPayload.Create(selected, new GameFileReadResult(selected, bytes),
            TestContext.Current.CancellationToken);

        Assert.NotNull(payload.Container);
        Assert.False(payload.Container.HasLip);
        Assert.Empty(payload.Container.Lip.ToArray());
        Assert.Equal(12, payload.Container.AudioOffset);
        Assert.Equal(FuzFixture.MinimalAudio(), payload.Audio.ToArray());
    }

    /// <summary>Container errors cannot be hidden by passing the entire FUZ or an arbitrary RIFF to a codec.</summary>
    [Theory]
    [InlineData("version")]
    [InlineData("lip-length")]
    [InlineData("trailing")]
    public void MalformedFuzNeverProducesAPlaybackPayload(string fault)
    {
        byte[] bytes = fault switch
        {
            "version" => FuzFixture.Compose(2, 4, [1, 0, 0, 0], FuzFixture.MinimalAudio()),
            "lip-length" => FuzFixture.Compose(1, 3, [1, 0, 0, 0], FuzFixture.MinimalAudio()),
            _ => [.. FuzFixture.Minimal(), 42]
        };
        var selected = Entry("topic_00001234_1.fuz", "voices.bsa", bytes.Length);
        var read = new GameFileReadResult(selected, bytes);
        var token = TestContext.Current.CancellationToken;

        if (fault == "version")
        {
            Assert.Throws<NotSupportedException>(() => DialogueAudioPayload.Create(selected, read, token));
        }
        else
        {
            Assert.Throws<InvalidDataException>(() => DialogueAudioPayload.Create(selected, read, token));
        }
    }

    /// <summary>A changed source, response path or stored size is rejected even when its replacement is valid FUZ.</summary>
    [Theory]
    [InlineData("source")]
    [InlineData("response")]
    [InlineData("size")]
    public void ReplacedCatalogIdentityCannotSupplyTheSelectedResponse(string changed)
    {
        var selected = Entry("topic_00001234_1.fuz", "original.bsa", 36);
        var actual = changed switch
        {
            "source" => selected with { Source = "replacement.bsa" },
            "response" => selected with { Path = "sound/voice/skyrim.esm/Male/topic_00001234_2.fuz" },
            _ => selected with { Size = 35 }
        };
        var read = new GameFileReadResult(actual, FuzFixture.Minimal());

        Assert.False(DialogueAudioPayload.MatchesSource(selected, read));
        Assert.Throws<InvalidDataException>(() => DialogueAudioPayload.Create(selected, read,
            TestContext.Current.CancellationToken));
    }

    /// <summary>Ordinary audio remains unchanged, path comparison retains VFS casing rules, and cancellation wins first.</summary>
    [Fact]
    public void PassThroughAndCanceledSelectionPreserveTheExistingBoundaries()
    {
        byte[] bytes = [0x4F, 0x67, 0x67, 0x53, 42];
        var selected = Entry("topic_00001234_1.ogg", "voices.bsa", bytes.Length);
        var read = new GameFileReadResult(selected with { Path = selected.Path.Replace('/', '\\').ToUpperInvariant() }, bytes);
        var payload = DialogueAudioPayload.Create(selected, read, TestContext.Current.CancellationToken);
        Assert.Null(payload.Container);
        Assert.Equal(bytes, payload.Audio.ToArray());
        Assert.Equal(64L * 1024 * 1024, DialogueAudioPayload.ReadLimit(selected.Path));
        Assert.Equal(16L * 1024 * 1024, DialogueAudioPayload.ReadLimit("selected.fuz"));

        // A retired request must not parse even this malformed container or consume replacement provenance.
        var replaced = new GameFileReadResult(selected with { Source = "next.bsa" }, []);
        var canceled = new CancellationToken(true);
        var failure = Assert.Throws<OperationCanceledException>(() => DialogueAudioPayload.Create(
            selected with { Path = "selected.fuz" }, replaced, canceled));
        Assert.Equal(canceled, failure.CancellationToken);
    }

    /// <summary>The exact prepared container supplies both audio and decoded source weights, even after caller bytes change.</summary>
    [Fact]
    public void EmbeddedTimelineComesFromTheSamePreparedFuz()
    {
        // The independently verified flags-0x0D literal: one row, start -4, Aah=1, HeadYaw=-0.125.
        byte[] lip = [1, 0, 0, 0, 160, 0, 0, 0, 13, 0, 0, 0,
            1, 0, 3, 0, 252, 255, 255, 255, 16, 0, 5, 0, 128, 63, 0, 127, 0, 190];
        var bytes = FuzFixture.Compose(1, (uint)lip.Length, lip, FuzFixture.MinimalAudio());
        var selected = Entry("topic_00001234_1.fuz", "original.bsa", bytes.Length);
        var payload = DialogueAudioPayload.Create(selected, new GameFileReadResult(selected, bytes),
            TestContext.Current.CancellationToken);
        Array.Clear(bytes);
        var decoded = payload.ReadEmbeddedLip(TestContext.Current.CancellationToken);
        Assert.Null(decoded.Error);
        var timeline = Assert.IsType<BethesdaMultitool.Core.Media.Audio.Lip.LipTimeline>(decoded.Timeline);
        Assert.Equal(13u, timeline.Flags);
        Assert.Equal(-4, timeline.StartingFrame);
        Assert.Equal(1, timeline.FrameCount);
        Assert.Equal(1f, timeline.GetValue(0, 0));
        Assert.Equal(-0.125f, timeline.GetValue(0, 32));
        Assert.Equal(lip, payload.Container!.Lip.ToArray());
        Assert.Equal(FuzFixture.MinimalAudio(), payload.Audio.ToArray());
    }

    /// <summary>An absent or unsupported embedded grid never invalidates the independently prepared original audio.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MissingOrUnsupportedGridPreservesAudioWithoutInventingWeights(bool malformed)
    {
        byte[] lip = malformed ? [1, 0, 0, 0] : [];
        var bytes = FuzFixture.Compose(1, (uint)lip.Length, lip, FuzFixture.MinimalAudio());
        var selected = Entry("topic_00001234_1.fuz", "original.bsa", bytes.Length);
        var payload = DialogueAudioPayload.Create(selected, new GameFileReadResult(selected, bytes),
            TestContext.Current.CancellationToken);
        var decoded = payload.ReadEmbeddedLip(TestContext.Current.CancellationToken);

        Assert.Null(decoded.Timeline);
        Assert.Equal(malformed, !string.IsNullOrWhiteSpace(decoded.Error));
        Assert.Equal(FuzFixture.MinimalAudio(), payload.Audio.ToArray());
        Assert.Equal(lip, payload.Container!.Lip.ToArray());
    }

    /// <summary>Cancellation keeps its exact identity instead of becoming a codec or unsupported-grid result.</summary>
    [Fact]
    public void EmbeddedTimelineCancellationIsNotNormalized()
    {
        var bytes = FuzFixture.Minimal();
        var selected = Entry("topic_00001234_1.fuz", "original.bsa", bytes.Length);
        var payload = DialogueAudioPayload.Create(selected, new GameFileReadResult(selected, bytes),
            TestContext.Current.CancellationToken);
        var canceled = new CancellationToken(true);
        var error = Assert.Throws<OperationCanceledException>(() => payload.ReadEmbeddedLip(canceled));
        Assert.Equal(canceled, error.CancellationToken);
        Assert.Equal(FuzFixture.MinimalAudio(), payload.Audio.ToArray());
    }

    /// <summary>
    ///     Every voice but an Xbox 360 .xma plays as its own bytes, undecoded; an .xma that is no XMA RIFF is refused
    ///     before any decoder is asked (no FFmpeg is needed for either).
    /// </summary>
    [Fact]
    public async Task OnlyAnXmaVoiceIsDecodedForTheSpeakerBox()
    {
        var token = TestContext.Current.CancellationToken;
        byte[] ogg = [0x4F, 0x67, 0x67, 0x53, 42];
        var selected = Entry("topic_00001234_1.ogg", "voices.bsa", ogg.Length);
        var payload = DialogueAudioPayload.Create(selected, new GameFileReadResult(selected, ogg), token);
        var (bytes, converted) = await payload.PlayableAsync(selected.Path, token);
        Assert.False(converted);
        Assert.Equal(ogg, bytes.ToArray());

        var fuz = FuzFixture.Compose(1, 0, [], FuzFixture.MinimalAudio());
        var voice = Entry("topic_00001234_1.fuz", "voices.bsa", fuz.Length);
        var container = DialogueAudioPayload.Create(voice, new GameFileReadResult(voice, fuz), token);
        var played = await container.PlayableAsync(voice.Path, token);
        Assert.False(played.ConvertedPcm);
        Assert.Equal(FuzFixture.MinimalAudio(), played.Bytes.ToArray());

        byte[] notXma = [.. "RIFF"u8, 4, 0, 0, 0, .. "WAVE"u8];
        var xma = Entry("topic_00001234_1.xma", "voices.bsa", notXma.Length);
        var refused = DialogueAudioPayload.Create(xma, new GameFileReadResult(xma, notXma), token);
        await Assert.ThrowsAsync<InvalidDataException>(() => refused.PlayableAsync(xma.Path.ToUpperInvariant(), token));
    }

    private static GameFileEntry Entry(string file, string source, long size) =>
        new($"sound/voice/skyrim.esm/Male/{file}", size, source);
}
