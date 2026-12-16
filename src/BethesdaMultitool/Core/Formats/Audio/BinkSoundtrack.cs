using System.Buffers.Binary;
using System.Diagnostics;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Bink;
using BethesdaMultitool.Core.Media;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Audio;

/// <summary>Decodes the sound tracks of Bink movies through FFmpeg.</summary>
/// <remarks>
///     The games' movies use two codings, which FFmpeg calls <c>binkaudio_dct</c> and the older
///     <c>binkaudio_rdft</c>. Compared with the sound the games' own library gives for the same packets (measured on
///     December 16, 2026 on movies of both codings), no sample is more than one step of 65,536 away.
/// </remarks>
internal static class BinkSoundtrack
{
    /// <summary>
    ///     The track a movie plays with. One movie has two, the logo of Skyrim Special Edition, and they are equal.
    /// </summary>
    internal const int PlayedTrack = 0;

    private const uint NewerCoding = 0x10000000;
    private const uint OlderCoding = 0x80000000;

    /// <summary>Walks a track's packets: how much sound they declare, and whether this build decodes it.</summary>
    /// <param name="movie">The parsed movie.</param>
    /// <param name="track">The track's position in the file.</param>
    /// <param name="cancellationToken">Cancels between packets.</param>
    /// <exception cref="InvalidDataException">A packet runs past its frame.</exception>
    internal static BinkSound Inspect(BinkFile movie, int track, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(movie);
        var header = movie.AudioTracks[track];
        var blockSize = BlockSize(movie, track);
        if (blockSize == 0)
        {
            return new BinkSound(track, 0, string.Create(CultureInfo.InvariantCulture,
                $"This build does not decode this Bink sound: {header.SampleRate} Hz, word 0x{header.Descriptor:X8}."));
        }

        var declared = 0L;
        var previous = 0u;
        for (var frame = 0; frame < movie.FrameCount; frame++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var packet = Packet(movie, frame, track);
            if (packet.IsEmpty)
            {
                continue;
            }

            // FFmpeg gives whole blocks, so a partial one is cut off at the end of the sound and nowhere else.
            if (packet.Length < sizeof(uint) || previous % blockSize != 0)
            {
                return Damaged(frame);
            }

            previous = BinaryPrimitives.ReadUInt32LittleEndian(packet);
            if (previous == 0 || previous % FrameBytes(header) != 0 || previous > header.MaxDecodedBufferSize)
            {
                return Damaged(frame);
            }

            declared += previous;
        }

        return declared > Array.MaxLength - WavWriter.HeaderLength - blockSize
            ? new BinkSound(track, 0, "The track is longer than this build decodes.")
            : new BinkSound(track, declared);

        BinkSound Damaged(int frame) => new(track, 0, string.Create(CultureInfo.InvariantCulture,
            $"The sound packet of frame {frame} does not state a valid size."));
    }

    /// <summary>Decodes a whole track to interleaved 16-bit PCM of exactly the size its packets declare.</summary>
    /// <param name="movie">The parsed movie.</param>
    /// <param name="sound">The track as <see cref="Inspect" /> described it.</param>
    /// <param name="cancellationToken">Cancels FFmpeg.</param>
    /// <exception cref="NotSupportedException">The track is one this build does not decode.</exception>
    /// <exception cref="InvalidDataException">FFmpeg is missing, or did not give the declared sound.</exception>
    internal static async Task<byte[]> DecodePcmAsync(BinkFile movie, BinkSound sound,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(movie);
        ArgumentNullException.ThrowIfNull(sound);
        if (sound.UnsupportedReason is { } reason)
        {
            throw new NotSupportedException(reason);
        }

        if (sound.PcmBytes == 0)
        {
            return [];
        }

        var ffmpeg = FfmpegLocator.FfmpegPath ?? throw new InvalidDataException(FfmpegRunner.MissingFfmpegMessage);
        var command = new ProcessStartInfo(ffmpeg)
        {
            Arguments = string.Create(CultureInfo.InvariantCulture,
                $"-hide_banner -loglevel error -xerror -f bink -i pipe:0 -map 0:a:{sound.Track} ")
                + "-c:a pcm_s16le -f s16le pipe:1"
        };
        var blockSize = BlockSize(movie, sound.Track);
        var whole = (int)((sound.PcmBytes + blockSize - 1) / blockSize * blockSize);
        var result = await FfmpegPipeRunner.RunAsync(command, movie.Bytes, cancellationToken, maximumOutputBytes: whole)
            .ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        if (!result.Success || result.Output.Length != whole)
        {
            throw new InvalidDataException(
                $"{movie.Name}: FFmpeg did not decode sound track {sound.Track} as declared. {result.Error}");
        }

        return whole == sound.PcmBytes ? result.Output : result.Output.AsSpan(0, (int)sound.PcmBytes).ToArray();
    }

    /// <summary>Decodes the played track of a movie to a WAV file.</summary>
    /// <param name="bytes">The whole movie.</param>
    /// <param name="name">The movie's name, for messages.</param>
    /// <param name="cancellationToken">Cancels the walk and FFmpeg.</param>
    /// <exception cref="NotSupportedException">The movie has no sound this build decodes.</exception>
    /// <exception cref="InvalidDataException">The movie is damaged, or FFmpeg did not decode it.</exception>
    internal static async Task<byte[]> DecodeAsync(byte[] bytes, string name, CancellationToken cancellationToken)
    {
        var movie = BinkFile.Parse(bytes, name);
        if (movie.AudioTracks.Count == 0)
        {
            throw new NotSupportedException($"{name} has no Bink audio track.");
        }

        var pcm = await DecodePcmAsync(movie, Inspect(movie, PlayedTrack, cancellationToken), cancellationToken)
            .ConfigureAwait(false);
        var header = movie.AudioTracks[PlayedTrack];
        return WavWriter.BuildPcm(pcm, header.SampleRate, 16, header.Channels);
    }

    /// <summary>True when the track's coding and sample rate are ones the games use.</summary>
    /// <param name="movie">The parsed movie.</param>
    /// <param name="track">The track's position in the file.</param>
    internal static bool IsSupported(BinkFile movie, int track) => BlockSize(movie, track) != 0;

    /// <summary>The PCM bytes of one block: 1,920 samples a channel, 960 at 22,050 Hz; 0 for other sound.</summary>
    private static int BlockSize(BinkFile movie, int track)
    {
        var header = movie.AudioTracks[track];
        var samples = header.SampleRate switch
        {
            22050 => 960,
            44100 or 48000 => 1920,
            _ => 0
        };
        return movie.Magic == "BIKi" && (header.Descriptor & (NewerCoding | OlderCoding)) != 0
            ? samples * FrameBytes(header)
            : 0;
    }

    /// <summary>The samples are 16-bit, also in the PSP movies whose track word leaves bit 30 clear.</summary>
    private static int FrameBytes(BinkAudioTrack header) => sizeof(short) * header.Channels;

    /// <summary>One track's packet in a frame, without its length word.</summary>
    private static ReadOnlySpan<byte> Packet(BinkFile movie, int frame, int track)
    {
        var rest = movie.Bytes.AsSpan(movie.FrameStart(frame)..movie.FrameEnd(frame));
        for (var index = 0; ; index++)
        {
            var length = rest.Length < sizeof(uint) ? uint.MaxValue : BinaryPrimitives.ReadUInt32LittleEndian(rest);
            if (length + (long)sizeof(uint) > rest.Length)
            {
                throw new InvalidDataException($"{movie.Name}: the sound packet of frame {frame} runs past the frame.");
            }

            rest = rest[sizeof(uint)..];
            if (index == track)
            {
                return rest[..(int)length];
            }

            rest = rest[(int)length..];
        }
    }
}
