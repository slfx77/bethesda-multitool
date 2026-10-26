// SPDX-License-Identifier: MIT
// Serialized layouts reference serde-hkx, copyright (c) 2024 SARDONYX.
// See repository THIRD_PARTY_LICENSES for pinned source references and the MIT notice.

namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>Identity and layout signature declared by one virtual object fixup.</summary>
/// <param name="Address">Address of the serialized object.</param>
/// <param name="ClassName">Declared class name; null remains null for a variant.</param>
/// <param name="Signature">Original class layout signature.</param>
internal sealed record Havok2010Object(Havok2010Address Address, string ClassName, uint Signature);
