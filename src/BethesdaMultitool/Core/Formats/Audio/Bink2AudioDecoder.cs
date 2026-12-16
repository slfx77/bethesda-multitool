using System.Buffers.Binary;
using System.Diagnostics;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Bink2;
using BethesdaMultitool.Core.Media;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Audio;

/// <summary>
///     Reads the sound tracks of Bink 2 movies: 48,000 Hz stereo in the transform coding, which FFmpeg decodes.
/// </summary>
/// <remarks>
///     <para>
///         FFmpeg is handed an audio-only movie with the one wanted track, so a movie of several hundred megabytes
///         costs a few. Compared with the sound the games' own library gives for the same packets (measured on
///         December 16, 2026 on tracks of Fallout 76 and Starfield), no sample is more than one step of 65,536 away.
///     </para>
///     <para>
///         A header flag that all <c>KB2n</c> movies set (Oblivion Remastered) has the library read their sound with
///         another decoder; FFmpeg turns such packets into loud noise. The four of 24 that have a track repeat one
///         block throughout, and the library gives silence for it. Such a track is silence here, and any other
///         sound under that flag is refused.
///     </para>
/// </remarks>
internal static class Bink2AudioDecoder
{
    /// <summary>The track id Fallout 4 asks for when it starts a movie by itself.</summary>
    private const uint DefaultTrackId = 1;

    /// <summary>The header flag of the other sound coding; the library tests it, not the version letter.</summary>
    private const uint OtherCodingFlag = 0x40000;

    private const int SampleRate = 48000;
    private const int FramesPerBlock = 1920;
    private const int BytesPerFrame = 4;
    private const int BlockSize = FramesPerBlock * BytesPerFrame;
    private const int HeaderSize = 44;
    private const int TrackEntrySize = 12;
    private const int WordSize = 4;

    /// <summary>The block that fills every sound packet of Oblivion Remastered's movies: 1,920 silent frames.</summary>
    private static ReadOnlySpan<byte> SilentBlock =>
    [
        0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xF0, 0xE2, 0x58, 0x24, 0x10, 0x47, 0x83, 0xB1, 0x50, 0x24,
        0x10, 0x06, 0x42, 0x20, 0x10, 0x08, 0x0C, 0x10, 0x0A, 0xC6, 0xC4, 0xD4, 0xFD, 0xF0, 0xE1, 0xC3, 0x07,
        0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x5E, 0x1C, 0x8B, 0x04, 0xE2, 0x68, 0x30, 0x16, 0x8A, 0x04,
        0xC2, 0x40, 0x08, 0x04, 0x02, 0x81, 0x01, 0x42, 0xC1, 0x98, 0x98, 0xBA, 0x1F, 0x3E, 0x7C, 0xF8, 0x00
    ];

    /// <summary>The track a movie plays with: the one with id 1, else its first; -1 without sound.</summary>
    /// <param name="movie">The parsed movie.</param>
    internal static int DefaultTrack(Bink2File movie)
    {
        ArgumentNullException.ThrowIfNull(movie);
        for (var track = 0; track < movie.SoundTracks.Count; track++)
        {
            if (movie.SoundTracks[track].Id == DefaultTrackId)
            {
                return track;
            }
        }

        return movie.SoundTracks.Count == 0 ? -1 : 0;
    }

    /// <summary>Walks a track's packets: how much sound they declare, and whether this build decodes it.</summary>
    /// <param name="movie">The parsed movie.</param>
    /// <param name="track">The track's position in the file.</param>
    /// <param name="cancellationToken">Cancels between packets.</param>
    /// <exception cref="InvalidDataException">A packet does not fit in its frame or declares a wrong size.</exception>
    internal static Bink2Sound Inspect(Bink2File movie, int track, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(movie);
        var header = movie.SoundTracks[track];
        if (!header.UsesTransformCoding || header.Channels != 2 || header.SampleRate != SampleRate)
        {
            return new Bink2Sound(track, 0, false, string.Create(CultureInfo.InvariantCulture,
                $"Only 48,000 Hz stereo Bink 2 sound is decoded; this track's word is 0x{header.Descriptor:X8}."));
        }

        var otherCoding = (movie.Flags & OtherCodingFlag) != 0;
        var silent = otherCoding;
        var declared = 0L;
        var previous = 0u;
        var packet = Array.Empty<byte>();
        for (var frame = 0; frame < movie.FrameCount; frame++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var range = movie.GetSoundRange(frame, track);
            if (range.Length == 0)
            {
                continue;
            }

            if (range.Length < WordSize || previous % BlockSize != 0)
            {
                throw new InvalidDataException(
                    $"{movie.Name}: sound packet {frame} of track {track} is cut short, or follows a partial block.");
            }

            // Only a packet of the other coding is compared with silence, so only it is read whole.
            var wanted = silent ? range.Length : WordSize;
            if (packet.Length < wanted)
            {
                packet = new byte[wanted];
            }

            movie.Read(range with { Length = wanted }, packet);
            previous = BinaryPrimitives.ReadUInt32LittleEndian(packet);
            if (previous == 0 || previous % BytesPerFrame != 0 || previous > header.LargestDecodedSize)
            {
                throw new InvalidDataException(
                    $"{movie.Name}: sound packet {frame} of track {track} declares {previous} bytes.");
            }

            declared += previous;
            silent = silent && IsSilence(packet.AsSpan(WordSize, wanted - WordSize), previous);
        }

        if (declared > Array.MaxLength - BlockSize)
        {
            return new Bink2Sound(track, 0, false, "The track is longer than this build decodes.");
        }

        return otherCoding && !silent
            ? new Bink2Sound(track, 0, false, "This build does not decode this movie's kind of Bink 2 sound.")
            : new Bink2Sound(track, declared, silent);
    }

    /// <summary>Decodes a whole track to interleaved 16-bit PCM of exactly the size its packets declare.</summary>
    /// <param name="movie">The parsed movie; it must stay readable until this returns.</param>
    /// <param name="sound">The track as <see cref="Inspect" /> described it.</param>
    /// <param name="cancellationToken">Cancels the reads and FFmpeg.</param>
    /// <exception cref="NotSupportedException">The track is one this build does not decode.</exception>
    /// <exception cref="InvalidDataException">FFmpeg is missing, or did not give the declared sound.</exception>
    internal static async Task<byte[]> DecodePcmAsync(Bink2File movie, Bink2Sound sound,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(movie);
        ArgumentNullException.ThrowIfNull(sound);
        if (sound.UnsupportedReason is { } reason)
        {
            throw new NotSupportedException(reason);
        }

        if (sound.IsSilent || sound.PcmBytes == 0)
        {
            return new byte[sound.PcmBytes];
        }

        var ffmpeg = FfmpegLocator.FfmpegPath ?? throw new InvalidDataException(FfmpegRunner.MissingFfmpegMessage);
        var command = new ProcessStartInfo(ffmpeg)
        {
            Arguments = "-hide_banner -loglevel error -xerror -f bink -i pipe:0 -map 0:a:0 "
                        + "-c:a pcm_s16le -f s16le pipe:1"
        };

        // The last block may be partial: FFmpeg gives it whole, and the declared size says where the sound ends.
        var whole = (int)((sound.PcmBytes + BlockSize - 1) / BlockSize * BlockSize);
        var result = await FfmpegPipeRunner.RunAsync(command, BuildSoundMovie(movie, sound.Track, cancellationToken),
            cancellationToken, maximumOutputBytes: whole).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        if (!result.Success || result.Output.Length != whole)
        {
            throw new InvalidDataException(
                $"{movie.Name}: FFmpeg did not decode sound track {sound.Track} as declared. {result.Error}");
        }

        return whole == sound.PcmBytes ? result.Output : result.Output.AsSpan(0, (int)sound.PcmBytes).ToArray();
    }

    /// <summary>
    ///     Writes a movie that holds one sound track and no pictures, under the tag FFmpeg's reader knows: the header,
    ///     the track's three words, the frame table, and per frame the packet and zero bytes for the picture.
    /// </summary>
    /// <param name="movie">The movie the track is taken from.</param>
    /// <param name="track">The track's position in the file.</param>
    /// <param name="cancellationToken">Cancels between packets.</param>
    internal static byte[] BuildSoundMovie(Bink2File movie, int track, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(movie);
        var packets = new Bink2ByteRange[movie.FrameCount];
        var tableOffset = HeaderSize + TrackEntrySize;
        var length = tableOffset + WordSize * (movie.FrameCount + 1L);
        var largest = 0;
        for (var frame = 0; frame < packets.Length; frame++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            packets[frame] = movie.GetSoundRange(frame, track);
            var size = SoundFrameSize(packets[frame]);
            largest = Math.Max(largest, size);
            length += size;
        }

        if (length > Array.MaxLength)
        {
            throw new InvalidDataException($"{movie.Name}: sound track {track} is too large to decode.");
        }

        var bytes = new byte[(int)length];
        "KB2g"u8.CopyTo(bytes);
        var header = movie.SoundTracks[track];
        WriteWords(bytes, WordSize, (uint)length - 8, (uint)packets.Length, (uint)largest, (uint)packets.Length,
            (uint)movie.Width, (uint)movie.Height, movie.FrameRateDividend, movie.FrameRateDivisor, 0, 1,
            header.LargestDecodedSize, header.Descriptor, header.Id);
        var position = tableOffset + WordSize * (packets.Length + 1);
        for (var frame = 0; frame < packets.Length; frame++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            // Bit 0 marks a key frame, as the first frame must be.
            WriteWords(bytes, tableOffset + WordSize * frame, (uint)position | (frame == 0 ? 1u : 0u));
            WriteWords(bytes, position, (uint)packets[frame].Length);
            movie.Read(packets[frame], bytes.AsSpan(position + WordSize));
            position += SoundFrameSize(packets[frame]);
        }

        WriteWords(bytes, tableOffset + WordSize * packets.Length, (uint)position);
        return bytes;
    }

    /// <summary>
    ///     A frame of the sound movie: the packet's size, the packet and zero bytes for the picture, one more after an
    ///     odd packet, as bit 0 of a frame's offset is the key frame mark.
    /// </summary>
    private static int SoundFrameSize(Bink2ByteRange packet) => packet.Length + 2 * WordSize + (packet.Length & 1);

    /// <summary>True when a packet is the silent block, once for every block of the sound it declares.</summary>
    private static bool IsSilence(ReadOnlySpan<byte> data, uint declared)
    {
        var silence = SilentBlock;
        if (data.Length != (declared + BlockSize - 1) / BlockSize * silence.Length)
        {
            return false;
        }

        for (var offset = 0; offset < data.Length; offset += silence.Length)
        {
            if (!data.Slice(offset, silence.Length).SequenceEqual(silence))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Writes little-endian words one after another.</summary>
    private static void WriteWords(Span<byte> destination, int offset, params ReadOnlySpan<uint> words)
    {
        foreach (var word in words)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(destination[offset..], word);
            offset += WordSize;
        }
    }
}
