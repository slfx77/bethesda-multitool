// SPDX-License-Identifier: 0BSD
using System.Collections.Immutable;

namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>One independently bounded compression block in original track order.</summary>
/// <param name="Transforms">Decoded local transform channel groups.</param>
/// <param name="Floats">Decoded scalar channels, carried in the X component.</param>
internal sealed record Havok2010SplineBlock(
    ImmutableArray<Havok2010SplineTransformChannels> Transforms,
    ImmutableArray<Havok2010SplineChannel> Floats);
