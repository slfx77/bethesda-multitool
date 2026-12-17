using BethesdaMultitool.Core.Media.Video;

namespace BethesdaMultitool.Core.Formats.Mpeg2;

/// <summary>
///     Starts FFmpeg on an MPEG-2 video elementary stream from memory: one planar 4:2:0 picture at a time in display
///     order, which <see cref="Mpeg2ColorConverter" /> turns into RGBA.
/// </summary>
/// <remarks>
///     The process and its pipes are <see cref="FfmpegPictureReader" />'s, through which AVI files are read too.
/// </remarks>
internal static class Mpeg2FrameReader
{
    /// <summary>Starts decoding at a segment.</summary>
    /// <param name="ffmpegPath">The FFmpeg program.</param>
    /// <param name="stream">The stream from a segment's sequence header on.</param>
    /// <param name="firstFrame">The frame index of that segment's first picture.</param>
    /// <returns>The reader, before its first picture.</returns>
    /// <exception cref="IOException">The process cannot be started.</exception>
    internal static FfmpegPictureReader Start(string ffmpegPath, ReadOnlyMemory<byte> stream, int firstFrame) =>
        FfmpegPictureReader.Start(ffmpegPath, "mpegvideo", "yuv420p", [stream], firstFrame, "frame");
}
