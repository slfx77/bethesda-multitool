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

    private static GameFileEntry Entry(string file, string source, long size) =>
        new($"sound/voice/skyrim.esm/Male/{file}", size, source);
}
