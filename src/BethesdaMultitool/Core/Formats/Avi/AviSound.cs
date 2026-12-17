namespace BethesdaMultitool.Core.Formats.Avi;

/// <summary>An AVI file's sound stream.</summary>
/// <param name="FormatTag">The wave format tag (1 is PCM).</param>
/// <param name="Channels">The channel count.</param>
/// <param name="SampleRate">Sample frames per second.</param>
/// <param name="BlockAlign">Bytes a sample frame.</param>
/// <param name="BitsPerSample">Bits a sample.</param>
/// <param name="Start">The stream header's start, in its own units.</param>
/// <param name="ByteCount">The data chunks' bytes together.</param>
/// <param name="Chunks">The data chunks' offsets (of their headers) and lengths, in file order.</param>
internal sealed record AviSound(int FormatTag, int Channels, int SampleRate, int BlockAlign, int BitsPerSample,
    uint Start, long ByteCount, IReadOnlyList<(int Start, int Length)> Chunks)
{
    /// <summary>Why the sound cannot play, or null when it is PCM this build plays.</summary>
    internal string? UnavailableReason => this switch
    {
        { FormatTag: not 1 } => $"its sound is not PCM (format tag 0x{FormatTag:X4}).",
        { BitsPerSample: not (8 or 16) } => $"its sound has {BitsPerSample}-bit samples.",
        { Channels: not (1 or 2) } => $"its sound has {Channels} channels.",
        { SampleRate: <= 0 } => "its sound states no sample rate.",
        _ when BlockAlign != Channels * BitsPerSample / 8 => $"its sound states {BlockAlign} bytes a sample frame.",
        { Start: not 0 } => $"its sound starts {Start} units late, which is not read.",
        _ when ByteCount % BlockAlign != 0 => "its sound ends inside a sample frame.",
        _ => null
    };

    /// <summary>The sound's length, in seconds, for a sound that can play.</summary>
    internal double DurationSeconds =>
        SampleRate > 0 && BlockAlign > 0 ? (double)ByteCount / BlockAlign / SampleRate : 0;
}
