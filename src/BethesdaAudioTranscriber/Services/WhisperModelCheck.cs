using System.Security.Cryptography;
using BethesdaAudioTranscriber.Models;

namespace BethesdaAudioTranscriber.Services;

/// <summary>
///     Identifies a Whisper model file by its SHA-256 and size before it is loaded. A file that carries the name of a
///     model with a published identity must be that model: a file named ggml-base.en.bin whose size or SHA-256 differs
///     from whisper.cpp's published file is refused, and nothing is loaded in its place. Only base.en has a published
///     identity here; a file with any other name is identified by its own hash and loaded.
/// </summary>
public static class WhisperModelCheck
{
    /// <summary>
    ///     whisper.cpp's English base model as published in the Hugging Face repository ggerganov/whisper.cpp (size and
    ///     SHA-256 checked twice on 2026-12-09). The transcriber looks for this file name in its models folder when no
    ///     model file was chosen.
    /// </summary>
    public static readonly WhisperModelIdentity PublishedBaseEn = new(
        "ggml-base.en.bin",
        "a03779c86df3323075f5e796cb2ce5029f00ec8869eee3fdfb897afe36c6d002",
        147_964_211);

    /// <summary>
    ///     Identify an open, seekable model file, read from its start, against <see cref="PublishedBaseEn" />.
    /// </summary>
    /// <exception cref="InvalidDataException">The file is named ggml-base.en.bin but is not the published file.</exception>
    public static Task<WhisperModelIdentity> IdentifyAsync(
        Stream model,
        string fileName,
        CancellationToken cancellationToken)
    {
        return IdentifyAsync(model, fileName, PublishedBaseEn, cancellationToken);
    }

    /// <summary>
    ///     Identify an open, seekable model file, read from its start. A file named as <paramref name="published" />
    ///     (letter case ignored, as in Windows file names) must have its size and SHA-256: a different size is refused
    ///     before hashing, a different hash after it.
    /// </summary>
    /// <exception cref="InvalidDataException">The file carries the published name but not the published bytes.</exception>
    internal static async Task<WhisperModelIdentity> IdentifyAsync(
        Stream model,
        string fileName,
        WhisperModelIdentity published,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        ArgumentNullException.ThrowIfNull(published);

        var bytes = model.Length;
        var namedAsPublished = string.Equals(fileName, published.Name, StringComparison.OrdinalIgnoreCase);
        if (namedAsPublished && bytes != published.Bytes)
        {
            throw new InvalidDataException(
                $"{fileName} is not the published whisper.cpp model: it is {bytes:N0} bytes and the published file " +
                $"is {published.Bytes:N0} bytes. No model was loaded.");
        }

        var sha256 = Convert.ToHexStringLower(
            await SHA256.HashDataAsync(model, cancellationToken).ConfigureAwait(false));
        if (namedAsPublished && !string.Equals(sha256, published.Sha256, StringComparison.Ordinal))
        {
            throw new InvalidDataException(
                $"{fileName} is not the published whisper.cpp model: its SHA-256 is {sha256} and the published " +
                $"file's is {published.Sha256}. No model was loaded.");
        }

        return new WhisperModelIdentity(fileName, sha256, bytes);
    }

    /// <summary>
    ///     The message for a start without a chosen model file when ggml-base.en.bin is not in
    ///     <paramref name="modelDirectory" />: the file name, the folder, and the two ways to go on.
    /// </summary>
    public static string MissingModelMessage(string modelDirectory)
    {
        return $"Whisper model not found: {PublishedBaseEn.Name} is not in {modelDirectory}. Put the file there, " +
               "or choose a model file. The transcriber does not download models.";
    }

    /// <summary>The message for a chosen model file that is no longer where it was chosen.</summary>
    public static string MissingChosenModelMessage(string chosenPath)
    {
        return $"The chosen Whisper model file {chosenPath} was not found. Choose a model file again. " +
               "No other model was loaded.";
    }
}
