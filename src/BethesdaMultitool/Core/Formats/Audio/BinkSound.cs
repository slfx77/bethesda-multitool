namespace BethesdaMultitool.Core.Formats.Audio;

/// <summary>What a Bink movie's sound track holds, read from its packets without decoding them.</summary>
/// <param name="Track">The track's position in the file.</param>
/// <param name="PcmBytes">The size of the decoded 16-bit samples the packets declare; 0 when not supported.</param>
/// <param name="UnsupportedReason">Why this build does not decode the track, or <see langword="null" />.</param>
internal sealed record BinkSound(int Track, long PcmBytes, string? UnsupportedReason = null);
