// SPDX-License-Identifier: MIT
// Serialized layouts reference serde-hkx, copyright (c) 2024 SARDONYX.
// See repository THIRD_PARTY_LICENSES for pinned source references and the MIT notice.

namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>A declared local-frame object and the full signed Int32 bone index.</summary>
/// <param name="LocalFrame">Declared local-frame object address, or null.</param>
/// <param name="BoneIndex">Stored signed Int32 bone index.</param>
internal readonly record struct Havok2010LocalFrame(Havok2010Address? LocalFrame, int BoneIndex);
