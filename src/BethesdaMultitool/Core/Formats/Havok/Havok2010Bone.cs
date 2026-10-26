// SPDX-License-Identifier: MIT
// Serialized layouts reference serde-hkx, copyright (c) 2024 SARDONYX.
// See repository THIRD_PARTY_LICENSES for pinned source references and the MIT notice.

namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>Stored bone name and translation-lock flag, without rig binding inference.</summary>
/// <param name="Name">Stored name; null and empty remain distinct.</param>
/// <param name="LockTranslation">Stored translation-lock flag.</param>
internal readonly record struct Havok2010Bone(string? Name, bool LockTranslation);
