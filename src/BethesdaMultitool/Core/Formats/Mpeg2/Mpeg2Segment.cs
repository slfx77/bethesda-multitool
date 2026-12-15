namespace BethesdaMultitool.Core.Formats.Mpeg2;

/// <summary>
///     One self-contained run of an MPEG-2 video elementary stream: it opens with a sequence header and a closed group
///     of pictures, so a decoder can start at it.
/// </summary>
/// <param name="Offset">The byte offset of its sequence header.</param>
/// <param name="FirstFrame">The stream's frame index of its first picture.</param>
/// <param name="FrameCount">How many pictures it holds.</param>
internal readonly record struct Mpeg2Segment(int Offset, int FirstFrame, int FrameCount);
