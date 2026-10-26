// SPDX-License-Identifier: MIT
// Serialized layouts reference serde-hkx, copyright (c) 2024 SARDONYX.
// See repository THIRD_PARTY_LICENSES for pinned source references and the MIT notice.

using System.Collections.Immutable;

namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>All five pointer arrays of an animation container, in serialized order.</summary>
/// <param name="Address">Address of the serialized object.</param>
/// <param name="Skeletons">Stored skeletons in source order.</param>
/// <param name="Animations">Declared animation object addresses.</param>
/// <param name="Bindings">Declared binding object addresses.</param>
/// <param name="Attachments">Declared attachment object addresses.</param>
/// <param name="Skins">Declared skin object addresses.</param>
internal sealed record Havok2010AnimationContainer(
    Havok2010Address Address,
    ImmutableArray<Havok2010Address?> Skeletons,
    ImmutableArray<Havok2010Address?> Animations,
    ImmutableArray<Havok2010Address?> Bindings,
    ImmutableArray<Havok2010Address?> Attachments,
    ImmutableArray<Havok2010Address?> Skins);
