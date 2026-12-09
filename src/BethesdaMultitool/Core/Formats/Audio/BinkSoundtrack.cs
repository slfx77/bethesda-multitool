using System.Buffers.Binary;
using System.Diagnostics;
using BethesdaMultitool.Core.Formats.Bink;
using BethesdaMultitool.Core.Media;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Audio;

/// <summary>Exports the single 44.1 kHz DCT soundtrack stored in the April PSP BIKi movies.</summary>
internal static class BinkSoundtrack
{
    // ffprobe reports 1920 PCM frames per DCT block on all three original tracks.
    private const int FramesPerBlock = 1920;

    internal static bool SupportsLayout(BinkFile movie) =>
        movie.Magic == "BIKi" && movie.AudioTracks.Count == 1 &&
        movie.AudioTracks[0].SampleRate == 44100 && (movie.AudioTracks[0].Descriptor & 0x90000000) == 0x10000000;

    internal static async Task<byte[]> DecodeAsync(byte[] bytes, string name, CancellationToken token)
    {
        var movie = BinkFile.Parse(bytes, name);
        if (movie.AudioTracks.Count == 0)
            throw new NotSupportedException($"{name} has no Bink audio track.");

        if (!SupportsLayout(movie))
            throw new NotSupportedException("Bink audio export supports single-track BIKi movies with a 44,100 Hz DCT soundtrack.");

        var track = movie.AudioTracks[0];
        var bytesPerFrame = sizeof(short) * track.Channels;
        var blockSize = FramesPerBlock * bytesPerFrame;
        long declared = 0;
        uint previous = 0;
        for (var i = 0; i < movie.FrameCount; i++)
        {
            token.ThrowIfCancellationRequested();
            var start = movie.FrameStart(i);
            var available = movie.FrameEnd(i) - start;
            if (available < 4)
                throw new InvalidDataException("Truncated Bink audio packet length.");

            var packetSize = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(start));
            if (packetSize == 0)
                continue;
            if (packetSize < 4 || packetSize > available - 4)
                throw new InvalidDataException("Bink audio packet extends outside its movie frame.");

            // An intermediate partial block needs its own cut. Preserve padding only at the end of the stream.
            if (previous % blockSize != 0)
                throw new NotSupportedException("An intermediate Bink audio packet ends in a partial DCT block.");

            previous = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(start + 4));
            if (previous == 0 || previous % bytesPerFrame != 0 || previous > track.MaxDecodedBufferSize)
                throw new InvalidDataException("Invalid Bink audio packet PCM size.");
            declared += previous;
        }

        var padded = (declared + blockSize - 1) / blockSize * blockSize;
        if (declared == 0 || padded > Array.MaxLength - WavWriter.HeaderLength)
            throw new InvalidDataException("The Bink soundtrack has no supported PCM extent.");

        var ffmpeg = FfmpegLocator.FfmpegPath ?? throw new InvalidDataException(FfmpegRunner.MissingFfmpegMessage);
        var command = new ProcessStartInfo(ffmpeg)
        {
            Arguments = "-hide_banner -loglevel error -xerror -f bink -i pipe:0 -map 0:a:0 -c:a pcm_s16le -f s16le pipe:1"
        };
        var result = await FfmpegPipeRunner.RunAsync(command, bytes, token, maximumOutputBytes: (int)padded).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if (!result.Success || result.Output.Length != padded)
            throw new InvalidDataException($"Bink audio decode failed to reproduce the declared packet blocks. {result.Error}");

        return WavWriter.BuildPcm(result.Output.AsSpan(0, (int)declared), track.SampleRate, 16, track.Channels);
    }
}
