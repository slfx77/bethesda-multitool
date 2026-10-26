// SPDX-License-Identifier: MIT
// Serialized layouts reference serde-hkx, copyright (c) 2024 SARDONYX.
// See repository THIRD_PARTY_LICENSES for pinned source references and the MIT notice.

namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>A section-relative serialized address; never a process pointer.</summary>
/// <param name="SectionIndex">Zero-based section table index.</param>
/// <param name="Offset">Byte offset within the section payload.</param>
internal readonly record struct Havok2010Address(int SectionIndex, int Offset);
