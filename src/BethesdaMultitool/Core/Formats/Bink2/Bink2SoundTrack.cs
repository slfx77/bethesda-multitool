// ORIGINAL CLEAN-ROOM IMPLEMENTATION.
//
// Written from docs/formats/bink2.md, section 1.
// The specification is our own reading of the decoder library the games ship (bink2w64.dll of
// Fallout 76). No FFmpeg, libav or other third-party Bink code was consulted.

namespace BethesdaMultitool.Core.Formats.Bink2;

/// <summary>One sound track of a Bink 2 movie, as its three header words describe it.</summary>
/// <param name="Index">Position of the track in the file, from 0.</param>
/// <param name="Id">The track's id word.</param>
/// <param name="Descriptor">The raw descriptor word.</param>
/// <param name="LargestDecodedSize">The largest decoded size of one packet, in bytes.</param>
internal readonly record struct Bink2SoundTrack(int Index, uint Id, uint Descriptor, uint LargestDecodedSize)
{
    private const uint StereoFlag = 1u << 29;
    private const uint TransformCodingFlag = 1u << 28;

    /// <summary>Samples per second.</summary>
    internal int SampleRate => (int)(Descriptor & 0xFFFF);

    /// <summary>Number of channels: 2 when the stereo bit is set, else 1.</summary>
    internal int Channels => (Descriptor & StereoFlag) != 0 ? 2 : 1;

    /// <summary>True when the descriptor selects the transform coding.</summary>
    internal bool UsesTransformCoding => (Descriptor & TransformCodingFlag) != 0;
}
