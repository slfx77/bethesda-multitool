using System.Runtime.InteropServices;
using BethesdaMultitool.Core.Formats.Mpeg2;

namespace BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     The sound of a PlayStation 2 Fallout: Brotherhood of Steel movie. An MPEG-2 video stream holds no sound; the
///     program starts a <c>.va1</c> stream beside it.
///     <para>
///         <b>Which sound.</b> The program (<c>SLUS_205.39</c>) keeps a table of 17 records at 0x1DDD48, each an
///         opening piece (<c>.m2v</c>), its movie (<c>.smg</c>), a piece table and a sound, and plays one at 0x160248;
///         <c>iplogo.va1</c> plays with the publisher's logo at 0x16D944, outside the table. One record shows
///         <c>fointro</c> without a sound; the others, and the new game's own call at 0x15FC2C, play
///         <c>opening_movie_ch1.va1</c>. The program mentions no other <c>.smg</c>, so <c>bostrailer.smg</c>,
///         <c>intro.smg</c> and <c>mainmenu.smg</c> stay silent here, and so do the pieces without a <c>.smg</c>.
///     </para>
///     <para>
///         <b>From where.</b> The program asks for the sound first (<c>startStream</c>, 0x1978C0) and for the piece in
///         the next call (<c>playMovie</c>, 0x178EA8), and the <c>.smg</c> continues the piece. So the sound starts
///         with the piece, and a <c>.smg</c> opened by itself starts as far into the sound as the piece lasts, 1.93 to
///         3.04 seconds. The stream stops when the picture ends (0x16043C). Both calls only queue a disc read; how far
///         the console parts the two is not known.
///     </para>
/// </summary>
internal static class BosMovieSound
{
    private const string OpeningPieceExtension = ".m2v";
    private const string MovieExtension = ".smg";

    private static readonly Dictionary<string, string> SoundOfMovie = new(StringComparer.OrdinalIgnoreCase)
    {
        ["chap1_cain"] = "chapter1_intro.va1",
        ["chap1_cyrus"] = "chapter1_intro.va1",
        ["chap1_nadia"] = "chapter1_intro.va1",
        ["chap2"] = "chapter2_intro.va1",
        ["chap3"] = "chapter3_intro.va1",
        ["characters"] = "characters_mov.va1",
        ["environment"] = "environment_mov.va1",
        ["fointro"] = "opening_movie_ch1.va1",
        ["fotrailer"] = "fallout_trailer_final.va1",
        ["ip"] = "iplogo.va1",
        ["mutant"] = "mutant_transform_mix.va1",
        ["nuke"] = "nuke_expl_movie_pl2.va1",
        ["pinup"] = "pin_up_art_mov.va1",
        ["postcredit"] = "end_credit_mov.va1",
        ["skin"] = "skinlabvideo.va1",
        ["weapons"] = "weapons_mov.va1"
    };

    /// <summary>The sound stream the program plays with a movie, or null when it names none.</summary>
    /// <param name="movieName">The movie's listed name, compared without case.</param>
    public static string? SoundOf(string movieName)
    {
        ArgumentNullException.ThrowIfNull(movieName);
        return IsPiece(movieName) || Is(movieName, MovieExtension)
            ? SoundOfMovie.GetValueOrDefault(Path.GetFileNameWithoutExtension(movieName))
            : null;
    }

    /// <summary>Reads a movie's sound and places it against the movie's first picture.</summary>
    /// <param name="movieName">The movie's listed name.</param>
    /// <param name="readFile">Reads a file of the disc by name, or returns null when there is none.</param>
    /// <param name="cancellationToken">Observed while reading and decoding.</param>
    /// <returns>
    ///     The sound, one with its reason when the disc's files are not at hand or not what they should be, or null
    ///     for a movie without one.
    /// </returns>
    public static Mpeg2MovieSound? TryLoad(string movieName, Func<string, byte[]?> readFile,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(readFile);
        if (SoundOf(movieName) is not { } soundName)
        {
            return null;
        }

        Mpeg2VideoFile? piece = null;
        if (!IsPiece(movieName))
        {
            var pieceName = Path.ChangeExtension(movieName, OpeningPieceExtension);
            piece = ReadPiece(pieceName, readFile, cancellationToken);
            if (piece is null)
            {
                return Mpeg2MovieSound.Unavailable(soundName,
                    $"{soundName} starts with {pieceName}, whose length is not known here.");
            }
        }

        if (readFile(soundName) is not { } stored)
        {
            return Mpeg2MovieSound.Unavailable(soundName, $"The movie's sound, {soundName}, is not with it.");
        }

        if (BosClumpSound.TryRead(stored, soundName) is not { } sound)
        {
            return Mpeg2MovieSound.Unavailable(soundName, $"{soundName} is no sound stream this build reads.");
        }

        var before = piece is null ? 0 : Mpeg2MovieSound.SampleFrames(piece, sound.SampleRate);
        var samples = sound.Decode(cancellationToken);
        var first = (int)Math.Min(before * sound.Channels, samples.Length);
        return new Mpeg2MovieSound(soundName, MemoryMarshal.AsBytes(samples.AsSpan(first)).ToArray(),
            sound.SampleRate, sound.Channels, (double)before / sound.SampleRate);
    }

    private static bool IsPiece(string movieName) => Is(movieName, OpeningPieceExtension);

    private static bool Is(string name, string extension) =>
        Path.GetExtension(name.AsSpan()).Equals(extension, StringComparison.OrdinalIgnoreCase);

    private static Mpeg2VideoFile? ReadPiece(string name, Func<string, byte[]?> readFile,
        CancellationToken cancellationToken)
    {
        if (readFile(name) is not { } bytes)
        {
            return null;
        }

        try
        {
            return Mpeg2VideoFile.Parse(bytes, name, cancellationToken);
        }
        catch (Exception decline) when (decline is InvalidDataException or NotSupportedException)
        {
            return null;
        }
    }
}
