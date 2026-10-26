// SPDX-License-Identifier: MIT
// Serialized layouts reference serde-hkx, copyright (c) 2024 SARDONYX.
// See repository THIRD_PARTY_LICENSES for pinned source references and the MIT notice.

namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>A validated serialized pointer slot and its target; bytes are never rebased.</summary>
/// <param name="Source">Address of the serialized pointer slot.</param>
/// <param name="Target">Declared pointer target.</param>
internal readonly record struct Havok2010PointerFixup(Havok2010Address Source, Havok2010Address Target);
