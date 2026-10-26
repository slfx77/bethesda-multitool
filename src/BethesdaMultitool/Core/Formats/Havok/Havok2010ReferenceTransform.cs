// SPDX-License-Identifier: MIT
// Serialized layouts reference serde-hkx, copyright (c) 2024 SARDONYX.
// See repository THIRD_PARTY_LICENSES for pinned source references and the MIT notice.

using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>All twelve Float32 reference-pose lanes, including independent XYZ scale and both fourth lanes.</summary>
/// <param name="Translation">Stored XYZ translation.</param>
/// <param name="TranslationW">Stored fourth translation lane.</param>
/// <param name="Rotation">Stored quaternion lanes, without normalization.</param>
/// <param name="Scale">Stored independent XYZ scale.</param>
/// <param name="ScaleW">Stored fourth scale lane.</param>
internal readonly record struct Havok2010ReferenceTransform(
    Vector3 Translation, float TranslationW, Quaternion Rotation, Vector3 Scale, float ScaleW);
