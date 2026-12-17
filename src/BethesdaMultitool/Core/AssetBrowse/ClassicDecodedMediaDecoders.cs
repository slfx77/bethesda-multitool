using BethesdaMultitool.Core.Formats.Avi;
using BethesdaMultitool.Core.Formats.Bink;
using BethesdaMultitool.Core.Formats.Bink2;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Formats.Interplay;
using BethesdaMultitool.Core.Formats.Mp4;
using BethesdaMultitool.Core.Formats.Mpeg2;
using BethesdaMultitool.Core.Formats.Smacker;
using BethesdaMultitool.Core.Formats.Xngine.Flic;
using BethesdaMultitool.Core.Media.Video;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     Chooses the strict decoded-media adapter for a movie's bytes: the one decoder the browser's player and the
///     gallery's poster use for every classic movie format.
/// </summary>
/// <remarks>
///     <list type="bullet">
///         <item>
///             <c>.flc</c>, <c>.cel</c> and <c>.vid</c>: a FLIC when the magic says so, else a Daggerfall VID. A FLIC
///             draws as the <see cref="FlicPlayback" /> the caller passes, the player of the game its source declares.
///         </item>
///         <item>
///             <c>.smk</c>: Smacker, shown as the <see cref="SmackerPlayback" /> the caller passes shows it, the player of
///             the install its source leads to (<see cref="Formats.Classic.SmackerPlaybackRouting" />).
///         </item>
///         <item><c>.bik</c>: Bink.</item>
///         <item><c>.bk2</c>: Bink 2 (Fallout 4, Fallout 76, Starfield, Oblivion Remastered).</item>
///         <item>
///             <c>.mve</c>: Bink when the Bink probe accepts the bytes (Van Buren's two movies are Bink under that name),
///             else Interplay MVE.
///         </item>
///         <item>
///             <c>.m2v</c> and <c>.smg</c>: an MPEG-2 video stream (Brotherhood of Steel's PlayStation 2 movies),
///             decoded by FFmpeg. A clump section without a name is one when its bytes say so.
///         </item>
///         <item>
///             <c>.avi</c>: an AVI file (the Daggerfall CDs' trailers), its pictures decoded by FFmpeg and its PCM
///             sound played as stored.
///         </item>
///         <item>
///             <c>.mp4</c>: an MP4 file (Oblivion Remastered's loading screen movie), its H.264 pictures and AAC sound
///             decoded by FFmpeg.
///         </item>
///     </list>
///     A strict decline is an <see cref="InvalidDataException" /> (the bytes are not the format) or a
///     <see cref="NotSupportedException" /> (the movie is outside the adapter's strict profile), and its message is the
///     reason the caller states. There is no second decoder to fall back to: the frame-timer clips that once played a
///     declined movie were retired because no retail movie needs them. Every retail movie these adapters decline, the
///     clips refused too: 2 of 81 distinct FLC/CEL files and none of 133 distinct Bink movies (measured 2026-10-12), and
///     none of the 17 Smacker, 17 VID and 27 Interplay MVE movies (measured 2026-10-11). Cancellation is never a decline.
/// </remarks>
internal static class ClassicDecodedMediaDecoders
{
    /// <summary>True for a name whose extension one of these adapters claims, compared without case.</summary>
    /// <param name="name">A leaf name; only its extension is read.</param>
    /// <returns>
    ///     True for <c>.flc</c>, <c>.cel</c>, <c>.vid</c>, <c>.smk</c>, <c>.bik</c>, <c>.bk2</c>, <c>.mve</c>,
    ///     <c>.m2v</c>, <c>.smg</c>, <c>.avi</c> and <c>.mp4</c>.
    /// </returns>
    internal static bool IsMovieName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var extension = Path.GetExtension(name);
        return Is(extension, ".flc") || Is(extension, ".cel") || Is(extension, ".vid") || Is(extension, ".smk") ||
               Is(extension, ".bik") || Is(extension, ".bk2") || Is(extension, ".mve") || IsMpeg2Extension(extension) ||
               Is(extension, ".avi") || Is(extension, ".mp4");
    }

    /// <summary>
    ///     True for a tree leaf one of these adapters claims: by its name, or because the tree listed a leaf without an
    ///     extension as a movie, which it does only after reading its first bytes.
    /// </summary>
    /// <param name="node">A leaf of the browse tree; nothing is read.</param>
    /// <returns>True for a movie leaf.</returns>
    internal static bool IsMovie(AssetNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return IsMovieName(node.Name) ||
               (node.Kind == AssetNodeKind.Video && Path.GetExtension(node.Name).Length == 0);
    }

    /// <summary>
    ///     True for a leaf without an extension whose bytes open a movie this route recognizes by content.
    /// </summary>
    /// <param name="name">The leaf name.</param>
    /// <param name="encoded">The leaf's bytes, or at least their head.</param>
    /// <returns>True for an MPEG-2 video stream under a name without an extension.</returns>
    internal static bool IsNamelessMovie(string name, ReadOnlySpan<byte> encoded)
    {
        ArgumentNullException.ThrowIfNull(name);
        return Path.GetExtension(name).Length == 0 && Mpeg2VideoFile.IsMpeg2Video(encoded);
    }

    /// <summary>
    ///     True for a name this route opens as Smacker, compared without case: the movies whose player a caller routes with
    ///     <see cref="Formats.Classic.SmackerPlaybackRouting" /> before opening them.
    /// </summary>
    /// <param name="name">A leaf name; only its extension is read.</param>
    /// <returns>True for <c>.smk</c>.</returns>
    internal static bool IsSmackerName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return Is(Path.GetExtension(name), ".smk");
    }

    /// <summary>
    ///     Opens the strict adapter for a movie, transferring the retained input only on success. A FLIC decodes as the
    ///     format reads it and a Smacker movie under RAD's header rule; a caller that knows the movie's source chooses the
    ///     players with the overloads that take them.
    /// </summary>
    /// <param name="encoded">The movie's whole file, read once by the caller.</param>
    /// <param name="name">The leaf name, whose extension selects the candidate formats.</param>
    /// <param name="occurrenceId">The caller's stable identity of this movie occurrence.</param>
    /// <param name="retainedInput">A source lease the adapter owns once it is constructed.</param>
    /// <param name="cancellationToken">Cancels preparation before ownership is transferred.</param>
    /// <returns>The adapter, aligned at its origin with nothing consumed.</returns>
    /// <exception cref="InvalidDataException">The bytes are not the format the name and content select.</exception>
    /// <exception cref="NotSupportedException">The movie is outside the adapter's strict profile or not a movie name.</exception>
    internal static IClassicMovieDecoder Open(byte[] encoded, string name, string occurrenceId,
        IAsyncDisposable? retainedInput, CancellationToken cancellationToken) =>
        Open(encoded, name, occurrenceId, FlicPlayback.Format, SmackerPlayback.Format, retainedInput, cancellationToken);

    /// <summary>
    ///     Opens the strict adapter for a movie, transferring the retained input only on success; a Smacker movie decodes
    ///     under RAD's header rule (<see cref="SmackerPlayback.Format" />).
    /// </summary>
    /// <param name="encoded">The movie's whole file, read once by the caller.</param>
    /// <param name="name">The leaf name, whose extension selects the candidate formats.</param>
    /// <param name="occurrenceId">The caller's stable identity of this movie occurrence.</param>
    /// <param name="flicPlayback">
    ///     Whose drawing a FLIC's frames reproduce, chosen from the movie's source by
    ///     <see cref="FlicPlaybackRouting" />; every other format ignores it.
    /// </param>
    /// <param name="retainedInput">A source lease the adapter owns once it is constructed.</param>
    /// <param name="cancellationToken">Cancels preparation before ownership is transferred.</param>
    /// <returns>The adapter, aligned at its origin with nothing consumed.</returns>
    /// <exception cref="InvalidDataException">The bytes are not the format the name and content select.</exception>
    /// <exception cref="NotSupportedException">The movie is outside the adapter's strict profile or not a movie name.</exception>
    internal static IClassicMovieDecoder Open(byte[] encoded, string name, string occurrenceId,
        FlicPlayback flicPlayback, IAsyncDisposable? retainedInput, CancellationToken cancellationToken) =>
        Open(encoded, name, occurrenceId, flicPlayback, SmackerPlayback.Format, retainedInput, cancellationToken);

    /// <summary>Opens the strict adapter for a movie, transferring the retained input only on success.</summary>
    /// <param name="encoded">The movie's whole file, read once by the caller.</param>
    /// <param name="name">The leaf name, whose extension selects the candidate formats.</param>
    /// <param name="occurrenceId">The caller's stable identity of this movie occurrence.</param>
    /// <param name="flicPlayback">
    ///     Whose drawing a FLIC's frames reproduce, chosen from the movie's source by
    ///     <see cref="FlicPlaybackRouting" />; every other format ignores it.
    /// </param>
    /// <param name="smackerPlayback">
    ///     Whose player shows a Smacker movie's rows, chosen from the movie's source by
    ///     <see cref="Formats.Classic.SmackerPlaybackRouting" />; every other format ignores it.
    /// </param>
    /// <param name="retainedInput">A source lease the adapter owns once it is constructed.</param>
    /// <param name="cancellationToken">Cancels preparation before ownership is transferred.</param>
    /// <returns>The adapter, aligned at its origin with nothing consumed.</returns>
    /// <exception cref="InvalidDataException">The bytes are not the format the name and content select.</exception>
    /// <exception cref="NotSupportedException">The movie is outside the adapter's strict profile or not a movie name.</exception>
    internal static IClassicMovieDecoder Open(byte[] encoded, string name, string occurrenceId,
        FlicPlayback flicPlayback, SmackerPlayback smackerPlayback, IAsyncDisposable? retainedInput,
        CancellationToken cancellationToken) =>
        Open(encoded, name, occurrenceId, flicPlayback, smackerPlayback, null, retainedInput, cancellationToken);

    /// <summary>Opens the strict adapter for a movie, transferring the retained input only on success.</summary>
    /// <param name="encoded">The movie's whole file, read once by the caller.</param>
    /// <param name="name">The leaf name, whose extension selects the candidate formats.</param>
    /// <param name="occurrenceId">The caller's stable identity of this movie occurrence.</param>
    /// <param name="flicPlayback">Whose drawing a FLIC's frames reproduce; every other format ignores it.</param>
    /// <param name="smackerPlayback">Whose player shows a Smacker movie's rows; every other format ignores it.</param>
    /// <param name="mpeg2Sound">
    ///     The sound that plays with an MPEG-2 video stream, found by <see cref="BosMovieSoundSource" />, or null;
    ///     every other format ignores it.
    /// </param>
    /// <param name="retainedInput">A source lease the adapter owns once it is constructed.</param>
    /// <param name="cancellationToken">Cancels preparation before ownership is transferred.</param>
    /// <returns>The adapter, aligned at its origin with nothing consumed.</returns>
    /// <exception cref="InvalidDataException">The bytes are not the format the name and content select.</exception>
    /// <exception cref="NotSupportedException">
    ///     The movie is outside the adapter's strict profile or not a movie name.
    /// </exception>
    internal static IClassicMovieDecoder Open(byte[] encoded, string name, string occurrenceId,
        FlicPlayback flicPlayback, SmackerPlayback smackerPlayback, Mpeg2MovieSound? mpeg2Sound,
        IAsyncDisposable? retainedInput, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(encoded);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(smackerPlayback);
        var extension = Path.GetExtension(name);
        if (Is(extension, ".flc") || Is(extension, ".cel") || Is(extension, ".vid"))
        {
            return FlicFile.IsFlic(encoded)
                ? new FlicDecodedMediaDecoder(encoded, name, occurrenceId, retainedInput: retainedInput,
                    playback: flicPlayback, cancellationToken: cancellationToken)
                : new DaggerfallVidDecodedMediaDecoder(encoded, name, occurrenceId, retainedInput: retainedInput,
                    cancellationToken: cancellationToken);
        }

        if (Is(extension, ".smk"))
        {
            return new SmackerDecodedMediaDecoder(encoded, name, occurrenceId, smackerPlayback,
                retainedInput: retainedInput, cancellationToken: cancellationToken);
        }

        if (Is(extension, ".bik") || (Is(extension, ".mve") && BinkFile.IsBink(encoded)))
        {
            return new BinkDecodedMediaDecoder(encoded, name, occurrenceId, retainedInput: retainedInput,
                cancellationToken: cancellationToken);
        }

        if (Is(extension, ".bk2"))
        {
            return new Bink2DecodedMediaDecoder(encoded, name, occurrenceId, retainedInput: retainedInput,
                cancellationToken: cancellationToken);
        }

        if (Is(extension, ".mve"))
        {
            return new InterplayMveDecodedMediaDecoder(encoded, name, occurrenceId, retainedInput: retainedInput,
                cancellationToken: cancellationToken);
        }

        if (Is(extension, ".avi"))
        {
            return new AviDecodedMediaDecoder(encoded, name, occurrenceId, retainedInput: retainedInput,
                cancellationToken: cancellationToken);
        }

        if (Is(extension, ".mp4"))
        {
            return new Mp4DecodedMediaDecoder(encoded, name, occurrenceId, retainedInput: retainedInput,
                cancellationToken: cancellationToken);
        }

        if (IsMpeg2Extension(extension) || IsNamelessMovie(name, encoded))
        {
            return new Mpeg2DecodedMediaDecoder(encoded, name, occurrenceId, sound: mpeg2Sound,
                retainedInput: retainedInput, cancellationToken: cancellationToken);
        }

        throw new NotSupportedException($"'{name}' is not a movie this build plays.");
    }

    /// <summary>Whether an extension names an MPEG-2 video stream.</summary>
    private static bool IsMpeg2Extension(string extension) => Is(extension, ".m2v") || Is(extension, ".smg");

    /// <summary>Compares an extension without case.</summary>
    private static bool Is(string extension, string expected) =>
        extension.Equals(expected, StringComparison.OrdinalIgnoreCase);
}
