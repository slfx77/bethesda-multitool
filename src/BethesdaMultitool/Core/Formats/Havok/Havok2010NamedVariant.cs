// SPDX-License-Identifier: MIT
// Serialized layouts reference serde-hkx, copyright (c) 2024 SARDONYX.
// See repository THIRD_PARTY_LICENSES for pinned source references and the MIT notice.

namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>A root variant retaining null names and its declared object reference.</summary>
/// <param name="Name">Stored name; null and empty remain distinct.</param>
/// <param name="ClassName">Declared class name; null remains null for a variant.</param>
/// <param name="Object">Declared object address, or null.</param>
internal sealed record Havok2010NamedVariant(string? Name, string? ClassName, Havok2010Address? Object);
