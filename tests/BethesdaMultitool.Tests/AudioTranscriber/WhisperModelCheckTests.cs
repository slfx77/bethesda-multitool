using BethesdaAudioTranscriber.Models;
using BethesdaAudioTranscriber.Services;
using Xunit;

namespace BethesdaMultitool.Tests.AudioTranscriber;

/// <summary>
///     The published-model rule of <see cref="WhisperModelCheck" />: a file named ggml-base.en.bin must be
///     whisper.cpp's published file, and a file with any other name loads under its own hash. Tiny temporary files
///     stand in for models. The published file is 147,964,211 bytes, so the right-size cases compare against a
///     four-byte identity made for the test through the same method.
/// </summary>
public sealed class WhisperModelCheckTests : IDisposable
{
    private const string BaseEnName = "ggml-base.en.bin";

    // SHA-256 of the four ASCII bytes "ggml" and of "GGML", lowercase hex.
    private const string GgmlSha256 = "20dacd925aeceadc9a0aa77d7869bd4904efd399b3571b5c464d13191adadccb";
    private const string UpperGgmlSha256 = "427506b5dae0f68e655de4feb96ed043ec839b954c8028103ff974bc9a52415a";

    private static readonly byte[] Ggml = "ggml"u8.ToArray();

    private readonly string _directory = Directory.CreateTempSubdirectory("bmt-whisper-model-check-").FullName;

    public void Dispose()
    {
        Directory.Delete(_directory, true);
    }

    [Fact]
    public void PublishedBaseEn_IsTheIdentityPublishedForWhisperCppsEnglishBaseModel()
    {
        Assert.Equal(BaseEnName, WhisperModelCheck.PublishedBaseEn.Name);
        Assert.Equal(
            "a03779c86df3323075f5e796cb2ce5029f00ec8869eee3fdfb897afe36c6d002",
            WhisperModelCheck.PublishedBaseEn.Sha256);
        Assert.Equal(147_964_211L, WhisperModelCheck.PublishedBaseEn.Bytes);
    }

    [Fact]
    public async Task IdentifyAsync_ABaseEnFileOfAnotherSize_IsRefusedAsNotThePublishedModel()
    {
        var path = await WriteModelAsync(BaseEnName, Ggml);
        await using var model = File.OpenRead(path);

        var error = await Assert.ThrowsAsync<InvalidDataException>(() =>
            WhisperModelCheck.IdentifyAsync(model, BaseEnName, TestContext.Current.CancellationToken));

        Assert.StartsWith(BaseEnName + " is not the published whisper.cpp model: it is 4 bytes", error.Message,
            StringComparison.Ordinal);
        Assert.EndsWith("No model was loaded.", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task IdentifyAsync_TheBaseEnNameInOtherLetterCase_IsStillHeldToThePublishedModel()
    {
        const string fileName = "GGML-Base.EN.bin";
        var path = await WriteModelAsync(fileName, Ggml);
        await using var model = File.OpenRead(path);

        var error = await Assert.ThrowsAsync<InvalidDataException>(() =>
            WhisperModelCheck.IdentifyAsync(model, fileName, TestContext.Current.CancellationToken));

        Assert.StartsWith(fileName + " is not the published whisper.cpp model", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task IdentifyAsync_ABaseEnFileOfThePublishedSizeButAnotherHash_IsRefusedAfterHashing()
    {
        var published = new WhisperModelIdentity(BaseEnName, UpperGgmlSha256, 4);
        var path = await WriteModelAsync(BaseEnName, Ggml);
        await using var model = File.OpenRead(path);

        var error = await Assert.ThrowsAsync<InvalidDataException>(() =>
            WhisperModelCheck.IdentifyAsync(model, BaseEnName, published, TestContext.Current.CancellationToken));

        Assert.Equal(
            BaseEnName + " is not the published whisper.cpp model: its SHA-256 is " + GgmlSha256 +
            " and the published file's is " + UpperGgmlSha256 + ". No model was loaded.",
            error.Message);
    }

    [Fact]
    public async Task IdentifyAsync_ABaseEnFileOfThePublishedSizeAndHash_IsIdentified()
    {
        var published = new WhisperModelIdentity(BaseEnName, GgmlSha256, 4);
        var path = await WriteModelAsync(BaseEnName, Ggml);
        await using var model = File.OpenRead(path);

        var identity = await WhisperModelCheck.IdentifyAsync(
            model, BaseEnName, published, TestContext.Current.CancellationToken);

        Assert.Equal(new WhisperModelIdentity(BaseEnName, GgmlSha256, 4), identity);
    }

    [Fact]
    public async Task IdentifyAsync_AFileWithAnotherName_LoadsUnderItsOwnHash()
    {
        const string fileName = "ggml-large-v3.bin";
        var path = await WriteModelAsync(fileName, Ggml);
        await using var model = File.OpenRead(path);

        var identity = await WhisperModelCheck.IdentifyAsync(model, fileName, TestContext.Current.CancellationToken);

        Assert.Equal(new WhisperModelIdentity(fileName, GgmlSha256, 4), identity);
    }

    [Fact]
    public void MissingModelMessage_NamesTheFileTheFolderAndBothWaysOn()
    {
        const string folder = @"C:\Users\tester\AppData\Local\BethesdaAudioTranscriber\models";

        var message = WhisperModelCheck.MissingModelMessage(folder);

        Assert.Equal(
            "Whisper model not found: ggml-base.en.bin is not in " + folder + ". Put the file there, or choose a " +
            "model file. The transcriber does not download models.",
            message);
    }

    private async Task<string> WriteModelAsync(string fileName, byte[] content)
    {
        var path = Path.Combine(_directory, fileName);
        await File.WriteAllBytesAsync(path, content, TestContext.Current.CancellationToken);
        return path;
    }
}
