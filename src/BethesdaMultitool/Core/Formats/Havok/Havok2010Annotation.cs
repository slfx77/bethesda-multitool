// SPDX-License-Identifier: MIT
// Serialized layouts reference serde-hkx, copyright (c) 2024 SARDONYX.
// See repository THIRD_PARTY_LICENSES for pinned source references and the MIT notice.

namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>One stored event time and nullable text, without looping or event interpretation.</summary>
/// <param name="Time">Unmodified stored time.</param>
/// <param name="Text">Stored event text, or null.</param>
internal readonly record struct Havok2010Annotation(float Time, string? Text);
