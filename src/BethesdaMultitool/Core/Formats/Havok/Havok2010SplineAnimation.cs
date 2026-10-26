// SPDX-License-Identifier: MIT
// Serialized layouts reference serde-hkx, copyright (c) 2024 SARDONYX.
// See repository THIRD_PARTY_LICENSES for pinned source references and the MIT notice.

using System.Collections.Immutable;

namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>Exact spline storage, including transform and float streams; no decompression or offset reinterpretation.</summary>
/// <param name="Address">Address of the serialized object.</param>
/// <param name="AnimationType">Raw animation type value.</param>
/// <param name="Duration">Unmodified stored duration.</param>
/// <param name="TransformTrackCount">Stored transform track count.</param>
/// <param name="FloatTrackCount">Stored float track count.</param>
/// <param name="ExtractedMotion">Declared motion object address, or null.</param>
/// <param name="AnnotationTracks">Ordered annotation tracks.</param>
/// <param name="FrameCount">Stored frame count.</param>
/// <param name="BlockCount">Stored block count.</param>
/// <param name="MaxFramesPerBlock">Stored maximum frames per block.</param>
/// <param name="MaskAndQuantizationSize">Stored mask and quantization size.</param>
/// <param name="BlockDuration">Stored block duration.</param>
/// <param name="BlockInverseDuration">Stored inverse block duration.</param>
/// <param name="FrameDuration">Stored frame duration.</param>
/// <param name="BlockOffsets">Unmodified block offset array.</param>
/// <param name="FloatBlockOffsets">Unmodified float-block offset array.</param>
/// <param name="TransformOffsets">Unmodified transform offset array.</param>
/// <param name="FloatOffsets">Unmodified float offset array.</param>
/// <param name="Data">Complete compressed transform and float bytes.</param>
/// <param name="Endian">Raw stored endian field.</param>
internal sealed record Havok2010SplineAnimation(
    Havok2010Address Address,
    int AnimationType,
    float Duration,
    int TransformTrackCount,
    int FloatTrackCount,
    Havok2010Address? ExtractedMotion,
    ImmutableArray<Havok2010AnnotationTrack> AnnotationTracks,
    int FrameCount,
    int BlockCount,
    int MaxFramesPerBlock,
    int MaskAndQuantizationSize,
    float BlockDuration,
    float BlockInverseDuration,
    float FrameDuration,
    ImmutableArray<uint> BlockOffsets,
    ImmutableArray<uint> FloatBlockOffsets,
    ImmutableArray<uint> TransformOffsets,
    ImmutableArray<uint> FloatOffsets,
    ImmutableArray<byte> Data,
    int Endian);
