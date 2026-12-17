// SPDX-License-Identifier: 0BSD
using System.Collections.Immutable;

namespace BethesdaMultitool.Core.Formats.Havok.Cloth;

/// <summary>
///     One cloth of a Fallout 4 or Fallout 76 model's BSClothExtraData (hclClothData), as its Animate state moves it: the
///     state a cloth takes when it is not simulated. That state skins the cloth's mesh to the body, copies or gathers it
///     into the buffer the simulation would write, and sets each cloth bone from a triangle of that buffer.
/// </summary>
/// <param name="Name">The cloth's name.</param>
/// <param name="Buffers">Each buffer's vertex count, by buffer index.</param>
/// <param name="Operators">The Animate state's operators in order; empty when <paramref name="Unsupported" /> is set.</param>
/// <param name="Unsupported">Why the cloth has no Animate state that runs without simulation, or null.</param>
internal sealed record HavokCloth(
    string? Name,
    ImmutableArray<int> Buffers,
    ImmutableArray<HavokClothOperator> Operators,
    string? Unsupported);
