using System.Globalization;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Audio.Wwise;

/// <summary>
///     Decodes a Wwise sound (<see cref="WwiseSound" />) to a canonical 16-bit PCM WAV. PCM needs nothing else. Vorbis
///     needs the game's program, which holds its codebooks (<see cref="WwiseCodebookLibrary" />), and the user's
///     FFmpeg, which decodes the rebuilt stream (<see cref="WwiseVorbisStream" />).
/// </summary>
internal static class WwiseAudio
{
    /// <summary>Decodes a file.</summary>
    /// <param name="bytes">The whole <c>.wem</c> file.</param>
    /// <param name="name">Its name, for messages.</param>
    /// <param name="sources">
    ///     Where it is from, the likelier first: its archive or folder. The program is looked for there and above.
    /// </param>
    /// <param name="token">Observed while reading and decoding.</param>
    /// <param name="maximumPcmBytes">Refuses a sound that decodes to more bytes than this.</param>
    /// <exception cref="InvalidDataException">
    ///     The file does not add up, or its codebooks or FFmpeg are missing.
    /// </exception>
    /// <exception cref="NotSupportedException">The sound decodes to more than that.</exception>
    internal static async Task<byte[]> DecodeAsync(byte[] bytes, string name, IReadOnlyList<string> sources,
        CancellationToken token, int? maximumPcmBytes = null)
    {
        ArgumentNullException.ThrowIfNull(sources);
        var sound = WwiseSound.Read(bytes, name);
        if (sound.PcmLength > (maximumPcmBytes ?? Array.MaxLength - WavWriter.HeaderLength))
        {
            throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                $"'{name}' decodes to {sound.PcmLength:N0} bytes, more than this can hold."));
        }

        if (!sound.IsVorbis)
        {
            return WavWriter.BuildPcm(sound.Data, sound.SampleRate, 16, sound.Channels);
        }

        var codebooks = sources.Select(source => WwiseCodebookLibrary.FindFor(source, token))
                            .FirstOrDefault(static library => library is not null)
                        ?? throw new InvalidDataException(
                            $"'{name}' is Wwise Vorbis, and the codebooks that decode it are in the game's " +
                            $"{WwiseCodebookLibrary.ProgramName}, which was not found in the folders above it.");
        var wave = await OggVorbisAudio.DecodeAsync(WwiseVorbisStream.ToOgg(sound, codebooks, token), token)
            .ConfigureAwait(false);
        return wave.Length - WavWriter.HeaderLength == sound.PcmLength
            ? wave
            : throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"FFmpeg gave {wave.Length - WavWriter.HeaderLength:N0} bytes of PCM where '{name}' states " +
                $"{sound.PcmLength:N0}."));
    }
}
