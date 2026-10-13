namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>One audio block of a Daggerfall <c>.VID</c>, located against the video frames around it.</summary>
/// <param name="FrameIndex">The video frames before the block in the stream; the block precedes frame <c>FrameIndex</c>.</param>
/// <param name="AudioOffset">Where the block's samples start in <see cref="DaggerfallVidFile.Audio" />.</param>
/// <param name="Length">The block's 11,025 Hz unsigned 8-bit mono samples.</param>
/// <param name="StartsSegment">True for an audio-start block (type 124), which begins playback again after a gap.</param>
internal readonly record struct DaggerfallVidAudioBlock(int FrameIndex, int AudioOffset, int Length, bool StartsSegment);
