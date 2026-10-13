using BethesdaMultitool.Core.Formats.Bink;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Formats.Interplay;
using BethesdaMultitool.Core.Formats.Smacker;
using BethesdaMultitool.Core.Formats.Xngine.Flic;
using Slfx77.Multitool.Core.Media;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     Chooses the strict decoded-media adapter for a movie's bytes, making the same content decision the legacy clips
///     make, so the native route and its legacy fallback always agree on what the file is.
/// </summary>
/// <remarks>
///     <list type="bullet">
///         <item><c>.flc</c>, <c>.cel</c> and <c>.vid</c>: a FLIC when the magic says so, else a Daggerfall VID.</item>
///         <item><c>.smk</c>: Smacker.</item>
///         <item><c>.bik</c>: Bink.</item>
///         <item>
///             <c>.mve</c>: Bink when the Bink probe accepts the bytes (Van Buren's two movies are Bink under that name),
///             else Interplay MVE.
///         </item>
///     </list>
///     A strict decline is an <see cref="InvalidDataException" /> or <see cref="NotSupportedException" />; the caller
///     plays the same bytes through the legacy clip. Cancellation is never a decline.
/// </remarks>
internal static class ClassicDecodedMediaDecoders
{
    /// <summary>Opens the strict adapter for a movie, transferring the retained input only on success.</summary>
    /// <param name="encoded">The movie's whole file, read once by the caller.</param>
    /// <param name="name">The leaf name, whose extension selects the candidate formats.</param>
    /// <param name="occurrenceId">The caller's stable identity of this movie occurrence.</param>
    /// <param name="retainedInput">A source lease the adapter owns once it is constructed.</param>
    /// <param name="cancellationToken">Cancels preparation before ownership is transferred.</param>
    /// <returns>The adapter, aligned at its origin with nothing consumed.</returns>
    /// <exception cref="InvalidDataException">The bytes are not the format the name and content select.</exception>
    /// <exception cref="NotSupportedException">The movie is outside the adapter's strict profile or not a movie name.</exception>
    internal static IDecodedMediaDecoder Open(byte[] encoded, string name, string occurrenceId,
        IAsyncDisposable? retainedInput, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(encoded);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var extension = Path.GetExtension(name);
        if (Is(extension, ".flc") || Is(extension, ".cel") || Is(extension, ".vid"))
        {
            return FlicFile.IsFlic(encoded)
                ? new FlicDecodedMediaDecoder(encoded, name, occurrenceId, retainedInput: retainedInput,
                    cancellationToken: cancellationToken)
                : new DaggerfallVidDecodedMediaDecoder(encoded, name, occurrenceId, retainedInput: retainedInput,
                    cancellationToken: cancellationToken);
        }

        if (Is(extension, ".smk"))
        {
            return new SmackerDecodedMediaDecoder(encoded, name, occurrenceId, retainedInput: retainedInput,
                cancellationToken: cancellationToken);
        }

        if (Is(extension, ".bik") || (Is(extension, ".mve") && BinkFile.IsBink(encoded)))
        {
            return new BinkDecodedMediaDecoder(encoded, name, occurrenceId, retainedInput: retainedInput,
                cancellationToken: cancellationToken);
        }

        if (Is(extension, ".mve"))
        {
            return new InterplayMveDecodedMediaDecoder(encoded, name, occurrenceId, retainedInput: retainedInput,
                cancellationToken: cancellationToken);
        }

        throw new NotSupportedException($"'{name}' is not a movie this build plays.");
    }

    /// <summary>Compares an extension without case.</summary>
    private static bool Is(string extension, string expected) =>
        extension.Equals(expected, StringComparison.OrdinalIgnoreCase);
}
