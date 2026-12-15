using BethesdaMultitool.Core.Formats.Audio;

namespace BethesdaMultitool.Core.Formats.Mpeg2;

/// <summary>
///     The sound that plays with an MPEG-2 video stream, which holds none of its own: signed 16-bit PCM whose first
///     sample belongs to the first picture.
/// </summary>
/// <param name="Name">The sound file, for the track's label and for messages.</param>
/// <param name="Pcm">Whole interleaved frames; empty when <paramref name="UnavailableReason" /> is set.</param>
/// <param name="SampleRate">Sample frames a second.</param>
/// <param name="Channels">One, or two with the left side first.</param>
/// <param name="StartSeconds">How far into the sound file the first picture falls.</param>
/// <param name="UnavailableReason">Why a sound the movie should have cannot play, else null.</param>
internal sealed record Mpeg2MovieSound(string Name, byte[] Pcm, int SampleRate, int Channels, double StartSeconds,
    string? UnavailableReason = null)
{
    private const int BytesPerSample = 2;

    /// <summary>A sound the movie should have and does not.</summary>
    /// <param name="name">The sound file.</param>
    /// <param name="reason">Why it cannot play.</param>
    internal static Mpeg2MovieSound Unavailable(string name, string reason) => new(name, [], 0, 0, 0, reason);

    /// <summary>The sample frames that pass while a movie shows all its pictures, to the nearest one.</summary>
    /// <param name="movie">The indexed stream.</param>
    /// <param name="sampleRate">Sample frames a second.</param>
    internal static long SampleFrames(Mpeg2VideoFile movie, int sampleRate)
    {
        ArgumentNullException.ThrowIfNull(movie);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sampleRate);
        var scaled = checked((long)movie.FrameCount * movie.FrameRateDenominator * sampleRate);
        return (scaled + movie.FrameRateNumerator / 2) / movie.FrameRateNumerator;
    }

    /// <summary>The PCM up to the end of the movie's last picture, or all of it when it ends first.</summary>
    /// <param name="movie">The movie it plays with.</param>
    internal byte[] PcmFor(Mpeg2VideoFile movie)
    {
        var length = SampleFrames(movie, SampleRate) * Channels * BytesPerSample;
        return length < Pcm.Length ? Pcm.AsSpan(0, (int)length).ToArray() : Pcm;
    }

    /// <summary>The same PCM as a WAV file.</summary>
    /// <param name="movie">The movie it plays with.</param>
    internal byte[] ToWave(Mpeg2VideoFile movie) =>
        WavWriter.BuildPcm(PcmFor(movie), SampleRate, 8 * BytesPerSample, Channels);
}
