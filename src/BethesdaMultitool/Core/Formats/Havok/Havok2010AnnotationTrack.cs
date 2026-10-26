// SPDX-License-Identifier: MIT
// Serialized layouts reference serde-hkx, copyright (c) 2024 SARDONYX.
// See repository THIRD_PARTY_LICENSES for pinned source references and the MIT notice.

using System.Collections.Immutable;

namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>One annotation track retaining its original name and ordered events.</summary>
/// <param name="Name">Stored name; null and empty remain distinct.</param>
/// <param name="Annotations">Ordered annotation data.</param>
internal sealed record Havok2010AnnotationTrack(string? Name, ImmutableArray<Havok2010Annotation> Annotations);
