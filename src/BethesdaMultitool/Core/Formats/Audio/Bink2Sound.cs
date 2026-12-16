namespace BethesdaMultitool.Core.Formats.Audio;

/// <summary>What one sound track of a Bink 2 movie holds, measured over its packets before decoding.</summary>
/// <param name="Track">The track's position in the file, from 0.</param>
/// <param name="PcmBytes">The 16-bit PCM its packets declare; zero for an unsupported track.</param>
/// <param name="IsSilent">True when every packet repeats the one block that decodes to silence.</param>
/// <param name="UnsupportedReason">Why this build does not decode the track, or null.</param>
internal sealed record Bink2Sound(int Track, long PcmBytes, bool IsSilent, string? UnsupportedReason = null);
